using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PascalABCCompiler.SyntaxTree;
using PascalABCCompiler.TreeRealization;

namespace PascalABCCompiler.PCU
{
    internal enum PcuDeclarationKind : byte
    {
        Type = 1,
        Function = 2,
        Procedure = 3,
        Variable = 4,
        Constant = 5,
        Event = 6
    }

    // Ключ не зависит от позиции объявления, порядка записи и имён параметров.
    internal sealed class PcuSymbolKey : IDisposable
    {
        private readonly bool caseSensitive;
        private readonly SHA256 hash = SHA256.Create();

        internal PcuSymbolKey(bool caseSensitive)
        {
            this.caseSensitive = caseSensitive;
        }

        internal static bool IsNamedPascalType(common_type_node type)
        {
            if (type.semantic_node_type != semantic_node_type.common_type_node || type.comprehensive_namespace == null ||
                type.original_template != null || type.is_generic_type_instance ||
                type.is_generic_parameter)
                return false;

            string name = type.name;
            if (string.IsNullOrEmpty(name) || !(char.IsLetter(name[0]) || name[0] == '_'))
                return false;

            int identifierLength = name.Length;
            if (type.is_generic_type_definition)
            {
                if (!type.is_class || type.IsInterface || type.IsDelegate || type.generic_params == null || type.generic_params.Count == 0)
                    return false;

                // В оглавлении имя обычного generic-класса записано с арностью: TBox`1.
                string suffix = StringConstants.generic_params_infix + type.generic_params.Count.ToString(CultureInfo.InvariantCulture);
                if (!name.EndsWith(suffix, StringComparison.Ordinal))
                    return false;
                identifierLength -= suffix.Length;
            }

            for (int i = 1; i < identifierLength; i++)
                if (!(char.IsLetterOrDigit(name[i]) || name[i] == '_'))
                    return false;
            return true;
        }

        internal NameRef CreateNameRef(string name, int index, PcuDeclarationKind kind, definition_node node)
        {
            using (var data = new MemoryStream())
            using (var writer = new BinaryWriter(data, Encoding.UTF8, true))
            {
                writer.Write((byte)kind);
                writer.Write(caseSensitive ? name : name.ToUpperInvariant());
                if (node is common_namespace_function_node function)
                {
                    // Обычная функция и расширение могут иметь одинаковые параметры.
                    WriteType(writer, function.ConnectedToType);
                    WriteSignature(writer, function);
                    WriteGenericConstraints(writer, function);
                }
                else if (node is namespace_variable variable)
                    WriteType(writer, variable.type);
                else if (node is namespace_constant_definition constant)
                    WriteType(writer, constant.type);
                else if (node is template_class template)
                    writer.Write((template.type_dec?.type_name as template_type_name)?.template_args?.idents.Count ?? 0);
                else if (kind == PcuDeclarationKind.Type)
                    writer.Write((node as common_type_node)?.generic_params?.Count ?? 0);

                writer.Flush();
                return new NameRef(name, index) { DeclarationKind = kind, DeclarationHash = ComputeHash(data) };
            }
        }

        internal ulong GetMethodHash(common_method_node method)
        {
            using (var data = new MemoryStream())
            using (var writer = new BinaryWriter(data, Encoding.UTF8, true))
            {
                writer.Write(caseSensitive ? method.name : method.name.ToUpperInvariant());
                writer.Write(method.is_constructor);
                writer.Write(method.polymorphic_state == SemanticTree.polymorphic_state.ps_static);
                WriteSignature(writer, method);
                WriteGenericConstraints(writer, method);
                writer.Flush();
                return ComputeHash(data);
            }
        }

        internal ulong GetDataMemberHash(definition_node member)
        {
            using (var data = new MemoryStream())
            using (var writer = new BinaryWriter(data, Encoding.UTF8, true))
            {
                void WriteName(string name, bool isStatic)
                {
                    writer.Write(caseSensitive ? name : name.ToUpperInvariant());
                    writer.Write(isStatic);
                }

                switch (member)
                {
                    case class_field field:
                        WriteName(field.name, field.polymorphic_state == SemanticTree.polymorphic_state.ps_static);
                        WriteType(writer, field.type);
                        break;
                    case common_property_node property:
                        WriteName(property.name, property.polymorphic_state == SemanticTree.polymorphic_state.ps_static);
                        WriteType(writer, property.property_type);
                        WriteParameters(writer, property.parameters);
                        writer.Write(property.get_function != null);
                        writer.Write(property.set_function != null);
                        break;
                    case common_event ev:
                        WriteName(ev.name, ev.is_static);
                        WriteType(writer, ev.delegate_type);
                        break;
                    default:
                        throw new ArgumentException("Expected a field, property or event", nameof(member));
                }
                writer.Flush();
                return ComputeHash(data);
            }
        }

        private ulong ComputeHash(MemoryStream data)
        {
            var bytes = hash.ComputeHash(data.GetBuffer(), 0, (int)data.Length);
            // Первые восемь байт SHA-256 в фиксированном порядке, независимо от архитектуры.
            ulong value = 0;
            for (int i = 0; i < sizeof(ulong); i++)
                value |= (ulong)bytes[i] << (8 * i);
            return value;
        }

        private static void WriteSignature(BinaryWriter writer, function_node function)
        {
            writer.Write(function.generic_parameters_count);
            WriteParameters(writer, function.parameters);
            WriteType(writer, function.return_value_type);
        }

        private static void WriteParameters(BinaryWriter writer, parameter_list parameters)
        {
            writer.Write(parameters.Count);
            foreach (parameter parameter in parameters)
            {
                writer.Write((byte)parameter.parameter_type);
                writer.Write(parameter.is_const);
                writer.Write(parameter.is_params);
                WriteType(writer, parameter.type);
            }
        }

        private static void WriteGenericConstraints(BinaryWriter writer, common_function_node function)
        {
            // Число параметров уже записано в сигнатуре. Ограничения идут по позиции параметра.
            if (function.generic_params == null)
                return;

            foreach (common_type_node parameter in function.generic_params)
            {
                writer.Write(parameter.is_class);
                writer.Write(parameter.is_value);
                writer.Write(parameter.has_explicit_default_constructor);
                WriteType(writer, parameter.base_type);

                // Сравниваем сериализованные ключи типов, а не имена из исходника.
                var interfaceKeys = new SortedSet<string>(StringComparer.Ordinal);
                foreach (type_node constraint in parameter.ImplementingInterfacesOrEmpty)
                {
                    using (var data = new MemoryStream())
                    using (var key = new BinaryWriter(data, Encoding.UTF8, true))
                    {
                        WriteType(key, constraint);
                        key.Flush();
                        interfaceKeys.Add(Convert.ToBase64String(data.GetBuffer(), 0, (int)data.Length));
                    }
                }
                writer.Write(interfaceKeys.Count);
                foreach (var key in interfaceKeys)
                    writer.Write(key);
            }
        }

        private static void WriteType(BinaryWriter writer, type_node type)
        {
            if (type == null)
                writer.Write((byte)0);
            else if (type is compiled_type_node compiled)
            {
                writer.Write((byte)1);
                WriteClrType(writer, compiled.compiled_type);
            }
            else if (type.is_generic_parameter)
            {
                writer.Write((byte)2);
                writer.Write(type.generic_function_container != null);
                writer.Write(type.generic_param_index);
            }
            else if (type.is_generic_type_instance && type.original_generic != null && type.instance_params != null)
            {
                writer.Write((byte)3);
                WriteType(writer, type.original_generic);
                writer.Write(type.instance_params.Count);
                foreach (var argument in type.instance_params)
                    WriteType(writer, argument);
            }
            else if (type is ref_type_node pointer)
            {
                writer.Write((byte)4);
                WriteType(writer, pointer.pointed_type);
            }
            else if (type.type_special_kind == SemanticTree.type_special_kind.array_kind &&
                type.get_internal_interface(internal_interface_kind.unsized_array_interface) is array_internal_interface array)
            {
                writer.Write((byte)5);
                writer.Write(array.rank);
                WriteType(writer, array.element_type);
            }
            else if (type is short_string_type_node shortString)
            {
                writer.Write((byte)6);
                writer.Write(shortString.Length);
            }
            else if (type.IsDelegate && type.name?.StartsWith(StringConstants.delegate_type_name_template, StringComparison.Ordinal) == true &&
                type.get_internal_interface(internal_interface_kind.delegate_interface) is delegate_internal_interface anonymousDelegate)
            {
                // Номер сгенерированного делегата зависит от порядка обхода, его сигнатура — нет.
                writer.Write((byte)8);
                WriteSignature(writer, anonymousDelegate.invoke_method);
            }
            else
            {
                writer.Write((byte)7);
                writer.Write(type.BaseFullName ?? type.full_name ?? "");
            }
        }

        private static void WriteClrType(BinaryWriter writer, Type type)
        {
            if (type.IsGenericParameter)
            {
                writer.Write((byte)0);
                writer.Write(type.DeclaringMethod != null);
                writer.Write(type.GenericParameterPosition);
            }
            else if (type.HasElementType)
            {
                writer.Write((byte)1);
                writer.Write(type.IsArray ? type.GetArrayRank() : type.IsByRef ? -1 : -2);
                WriteClrType(writer, type.GetElementType());
            }
            else
            {
                writer.Write((byte)2);
                var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
                writer.Write(definition.Assembly.GetName().Name);
                writer.Write(definition.FullName ?? definition.Name);
                var arguments = type.IsGenericType && !type.IsGenericTypeDefinition ? type.GetGenericArguments() : Type.EmptyTypes;
                writer.Write(arguments.Length);
                foreach (var argument in arguments)
                    WriteClrType(writer, argument);
            }
        }

        public void Dispose() => hash.Dispose();
    }
}
