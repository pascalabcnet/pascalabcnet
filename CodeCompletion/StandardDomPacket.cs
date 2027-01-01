using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using PascalABCCompiler.Contracts.CodeCompletion;
using PascalABCCompiler.TreeRealization;

namespace CodeCompletion
{
    // Для экземпляров CodeCompletion одной сборки, в том числе при повторном запуске.
    // Записываем граф объявлений, а не компилятор, синтаксическое дерево или посетителя.
    internal static class StandardDomPacket
    {
        // Пакет принадлежит текущему прогреву. В другой контекст передаётся только массив байтов.
        internal static volatile byte[] Current;
        internal static byte[] Incoming;
        internal static bool Restored { get; set; }

        internal static void Capture(DomConverter document)
        {
            Current = null;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var units = document.visitor.entry_scope.used_units
                    .OfType<InterfaceUnitScope>()
                    .Where(s => PascalABCCompiler.StringConstants.pascalDefaultStandardModules
                        .Contains(s.si.name, StringComparer.OrdinalIgnoreCase)).ToArray();
                if (units.Length != 2) return;
                using (var buffer = new MemoryStream())
                using (var writer = new Writer(buffer, units.Select(u => u.file_name).ToArray()))
                {
                    writer.Write(CodeCompletionController.currentLanguageISO ?? "");
                    foreach (var unit in units)
                    {
                        var module = CodeCompletionController.comp_modules[unit.file_name] as DomConverter;
                        if (module == null || !module.is_compiled || module.visitor.entry_scope != unit ||
                            module.AnalysisSourceText == null) return;
                        writer.Write(unit.si.name);
                        writer.Write(module.AnalysisSourceText);
                        writer.Write(module.visitor.add_doc_from_text);
                    }
                    foreach (var unit in units) writer.Node(unit);
                    Current = buffer.ToArray();
                }
                SemanticHoverDiagnostics.Write(document.visitor.doc_name, "stage-dom-pack", Current.Length + " bytes", timer.ElapsedMilliseconds);
            }
            catch (Exception error)
            {
                SemanticHoverDiagnostics.Write(document.visitor.doc_name, "dom-pack-error", error.ToString(), timer.ElapsedMilliseconds);
            }
        }

        internal static bool Restore(string file, string unitPath, CodeCompletionController controller)
        {
            var data = Incoming;
            if (data == null) return false;
            if (Restored) return false;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                using (var reader = new Reader(new MemoryStream(data, false)))
                {
                    if (reader.ReadString() != (CodeCompletionController.currentLanguageISO ?? "")) return false;
                    var paths = new string[2];
                    var sources = new string[2];
                    var docs = new bool[2];
                    for (int i = 0; i < paths.Length; i++)
                    {
                        var name = reader.ReadString();
                        if (!PascalABCCompiler.StringConstants.pascalDefaultStandardModules.Contains(name, StringComparer.OrdinalIgnoreCase))
                            return false;
                        paths[i] = DomSyntaxTreeVisitor.FindStandardUnitPath(name, Languages.Facade.LanguageProvider.Instance.MainLanguage, file);
                        if (paths[i] == null || paths.Take(i).Contains(paths[i], StringComparer.OrdinalIgnoreCase)) return false;
                        sources[i] = reader.ReadString();
                        docs[i] = reader.ReadBoolean();
                        if (CodeCompletionController.comp_modules.ContainsKey(paths[i]) ||
                            CodeCompletionController.comp.GetSourceFileText(paths[i]) != sources[i]) return false;
                    }
                    if (!paths.Contains(unitPath, StringComparer.OrdinalIgnoreCase)) return false;
                    reader.SourcePaths = paths;
                    var modules = new DomConverter[2];
                    for (int i = 0; i < modules.Length; i++)
                    {
                        var scope = (InterfaceUnitScope)reader.Node();
                        var module = new DomConverter(controller) { AnalysisSourceText = sources[i], is_compiled = true };
                        module.visitor.RestoreStandardUnit(scope, docs[i]);
                        modules[i] = module;
                    }
                    for (int i = 0; i < modules.Length; i++)
                        CodeCompletionController.comp_modules[paths[i]] = modules[i];
                }
                Restored = true;
                SemanticHoverDiagnostics.Write(file, "stage-dom-restore", data.Length + " bytes", timer.ElapsedMilliseconds);
                return true;
            }
            catch (Exception error)
            {
                SemanticHoverDiagnostics.Write(file, "dom-restore-error", error.ToString(), timer.ElapsedMilliseconds);
                return false;
            }
        }

        private sealed class Identity : IEqualityComparer<object>
        {
            public new bool Equals(object x, object y) => ReferenceEquals(x, y);
            public int GetHashCode(object value) => RuntimeHelpers.GetHashCode(value);
        }

        private enum Kind : byte
        {
            Text, Number, Flag, Enum, Scalar, Scope, Fields, List, Array, Table, Map,
            Assembly, Type, TypeParameter, Member, Parameter, SourcePath
        }

        private static readonly Dictionary<Type, FieldInfo[]> fields = new Dictionary<Type, FieldInfo[]>();
        private static FieldInfo[] Fields(Type type)
        {
            if (fields.TryGetValue(type, out var result)) return result;
            if (!(typeof(SymScope).IsAssignableFrom(type) && type.Assembly == typeof(SymScope).Assembly) &&
                type != typeof(SymInfo) && type != typeof(location) && type != typeof(Position))
                throw new NotSupportedException(type.FullName);
            var list = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
                list.AddRange(t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.DeclaredOnly).OrderBy(f => f.MetadataToken));
            return fields[type] = list.ToArray();
        }

        private sealed class Writer : BinaryWriter
        {
            private readonly Dictionary<object, int> ids = new Dictionary<object, int>(new Identity());
            private readonly Dictionary<Type, int> types = new Dictionary<Type, int>();

            private readonly string[] sourcePaths;
            internal Writer(Stream stream, string[] paths) : base(stream) { sourcePaths = paths; }

            private void WriteType(Type type)
            {
                if (types.TryGetValue(type, out var id)) { Write(id); return; }
                Write(types[type] = types.Count);
                Write(type.AssemblyQualifiedName ?? throw new NotSupportedException(type.ToString()));
            }

            internal void Node(object value)
            {
                if (value == null) { Write(-1); return; }
                if (ids.TryGetValue(value, out var id)) { Write(id); return; }
                Write(ids[value] = ids.Count);
                var type = value.GetType();
                if (value is string text)
                {
                    // Имена файлов встречаются и в областях видимости, и в координатах объявлений.
                    int source = Array.IndexOf(sourcePaths, text);
                    if (source >= 0) { Write((byte)Kind.SourcePath); Write(source); }
                    else { Write((byte)Kind.Text); Write(text); }
                }
                else if (value is int n) { Write((byte)Kind.Number); Write(n); }
                else if (value is bool flag) { Write((byte)Kind.Flag); Write(flag); }
                else if (type.IsEnum) { Write((byte)Kind.Enum); WriteType(type); Write(Convert.ToInt32(value)); }
                else if (value is Type clr)
                {
                    if (clr.IsGenericParameter)
                    {
                        Write((byte)Kind.TypeParameter);
                        Node((object)clr.DeclaringMethod ?? clr.DeclaringType);
                        Write(clr.GenericParameterPosition);
                    }
                    else
                    {
                        Write((byte)Kind.Type);
                        if (clr.AssemblyQualifiedName != null) { Write((byte)0); WriteType(clr); }
                        else if (clr.IsGenericType)
                        {
                            Write((byte)1);
                            WriteType(clr.GetGenericTypeDefinition());
                            var args = clr.GetGenericArguments();
                            Write(args.Length);
                            foreach (var arg in args) Node(arg);
                        }
                        else if (clr.IsArray)
                        {
                            Write((byte)2); Node(clr.GetElementType()); Write(clr.GetArrayRank());
                        }
                        else throw new NotSupportedException(clr.ToString());
                    }
                }
                else if (value is Assembly assembly) { Write((byte)Kind.Assembly); Write(assembly.FullName); }
                else if (value is MemberInfo member)
                {
                    Write((byte)Kind.Member);
                    Node(member.DeclaringType);
                    Write(member.MetadataToken);
                }
                else if (value is ParameterInfo parameter)
                {
                    Write((byte)Kind.Parameter); Node(parameter.Member); Write(parameter.Position);
                }
                else if (value is IDictionary map)
                {
                    Write((byte)(map is Hashtable ? Kind.Table : Kind.Map));
                    if (!(map is Hashtable)) WriteType(type);
                    Write(map.Count);
                    foreach (DictionaryEntry pair in map) { Node(pair.Key); Node(pair.Value); }
                }
                else if (value is IList list)
                {
                    Write((byte)(type.IsArray ? Kind.Array : Kind.List));
                    WriteType(type);
                    Write(list.Count);
                    foreach (var item in list) Node(item);
                }
                else if (type.IsPrimitive || value is decimal)
                {
                    Write((byte)Kind.Scalar); WriteType(type);
                    if (value is double real) Write(real);
                    else if (value is float single) Write(single);
                    else Write(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
                }
                else
                {
                    Write((byte)(value is SymScope ? Kind.Scope : Kind.Fields));
                    WriteType(type);
                    foreach (var field in Fields(type)) Node(field.GetValue(value));
                }
            }
        }

        private sealed class Reader : BinaryReader
        {
            private readonly List<object> nodes = new List<object>();
            private readonly List<Type> types = new List<Type>();
            internal Reader(Stream stream) : base(stream) { }
            internal string[] SourcePaths;

            private static Assembly ResolveAssembly(AssemblyName name)
            {
                var simple = name.Name;
                if (simple == "mscorlib" || simple == "netstandard" || simple == "System" ||
                    simple == "Microsoft.Win32.Primitives" || simple == "Microsoft.Win32.Registry" ||
                    simple.StartsWith("System.", StringComparison.Ordinal))
                    return Assembly.Load(name);
                foreach (var assembly in new[] { typeof(SymScope).Assembly, typeof(SymInfo).Assembly,
                    typeof(location).Assembly, typeof(PascalABCCompiler.SyntaxTree.parametr_kind).Assembly })
                    if (assembly.FullName == name.FullName) return assembly;
                throw new InvalidDataException(simple);
            }

            private Type ReadType()
            {
                int id = ReadInt32();
                if (id == types.Count) types.Add(Type.GetType(ReadString(), ResolveAssembly, null, true));
                return types[id];
            }

            internal object Node()
            {
                int id = ReadInt32();
                if (id < 0) return null;
                if (id < nodes.Count) return nodes[id];
                if (id != nodes.Count) throw new InvalidDataException();
                nodes.Add(null);
                var kind = (Kind)ReadByte();
                object value;
                switch (kind)
                {
                    case Kind.Text: value = ReadString(); break;
                    case Kind.SourcePath: value = SourcePaths[ReadInt32()]; break;
                    case Kind.Number: value = ReadInt32(); break;
                    case Kind.Flag: value = ReadBoolean(); break;
                    case Kind.Enum: value = Enum.ToObject(ReadType(), ReadInt32()); break;
                    case Kind.Scalar:
                        var scalarType = ReadType();
                        if (scalarType == typeof(double)) value = ReadDouble();
                        else if (scalarType == typeof(float)) value = ReadSingle();
                        else value = Convert.ChangeType(ReadString(), scalarType, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                    case Kind.Assembly: value = ResolveAssembly(new AssemblyName(ReadString())); break;
                    case Kind.Type:
                        var form = ReadByte();
                        if (form == 0) value = ReadType();
                        else if (form == 1)
                        {
                            var definition = ReadType();
                            var args = new Type[ReadInt32()];
                            for (int i = 0; i < args.Length; i++) args[i] = (Type)Node();
                            value = definition.MakeGenericType(args);
                        }
                        else
                        {
                            var element = (Type)Node();
                            var rank = ReadInt32();
                            value = rank == 1 ? element.MakeArrayType() : element.MakeArrayType(rank);
                        }
                        break;
                    case Kind.TypeParameter:
                        var owner = Node();
                        value = (owner is Type t ? t.GetGenericArguments() : ((MethodInfo)owner).GetGenericArguments())[ReadInt32()];
                        break;
                    case Kind.Member:
                        var declaring = (Type)Node();
                        var token = ReadInt32();
                        value = declaring.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static |
                            BindingFlags.Instance | BindingFlags.DeclaredOnly).First(m => m.MetadataToken == token);
                        break;
                    case Kind.Parameter:
                        var method = (MethodBase)Node();
                        var position = ReadInt32();
                        value = position < 0 ? ((MethodInfo)method).ReturnParameter : method.GetParameters()[position];
                        break;
                    case Kind.Table:
                    case Kind.Map:
                        var mapType = kind == Kind.Table ? null : ReadType();
                        if (mapType != null && (!mapType.IsGenericType || mapType.GetGenericTypeDefinition() != typeof(Dictionary<,>)))
                            throw new InvalidDataException();
                        var map = kind == Kind.Table ? new Hashtable(StringComparer.CurrentCultureIgnoreCase) :
                            (IDictionary)Activator.CreateInstance(mapType);
                        nodes[id] = map;
                        for (int i = ReadInt32(); i > 0; i--) map.Add(Node(), Node());
                        return map;
                    case Kind.List:
                    case Kind.Array:
                        var listType = ReadType();
                        int count = ReadInt32();
                        if (count < 0 || count > 1000000 || (kind == Kind.Array ? !listType.IsArray :
                            !listType.IsGenericType || listType.GetGenericTypeDefinition() != typeof(List<>)))
                            throw new InvalidDataException();
                        var list = kind == Kind.Array ? Array.CreateInstance(listType.GetElementType(), count) :
                            (IList)Activator.CreateInstance(listType, count);
                        nodes[id] = list;
                        for (int i = 0; i < count; i++)
                            if (kind == Kind.Array) list[i] = Node(); else list.Add(Node());
                        return list;
                    case Kind.Scope:
                    case Kind.Fields:
                        var type = ReadType();
                        var members = Fields(type);
#if PABCNET_MODERN
                        nodes[id] = RuntimeHelpers.GetUninitializedObject(type);
#else
                        nodes[id] = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
#endif
                        foreach (var field in members) field.SetValue(nodes[id], Node());
                        return nodes[id];
                    default: throw new InvalidDataException();
                }
                return nodes[id] = value;
            }
        }
    }
}
