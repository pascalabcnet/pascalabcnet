// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using PascalABCCompiler.SyntaxTree;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using PascalABCCompiler.Contracts.CodeCompletion;
using PascalABCCompiler.Contracts.Parsers;
using PascalABCCompiler.Contracts.Languages;

namespace PascalABCCompiler.Parsers
{
    public abstract class BaseLanguageIntellisenseSupport : ILanguageIntellisenseSupport
    {
        public abstract string BodyStartBracket { get; }

        public abstract string BodyEndBracket { get; }

        public abstract string ParameterDelimiter { get; }

        public abstract string DelimiterInIndexer { get; }

        public abstract string ResultVariableName { get; }

        public abstract string GenericTypesStartBracket { get; }
        public abstract string GenericTypesEndBracket { get; }

        public abstract string ReturnTypeDelimiter { get; }

        public abstract string ProcedureName { get; }
        public abstract string FunctionName { get; }

        public abstract bool ApplySyntaxTreeConvertersForIntellisense { get; }

        public abstract bool IncludeDotNetEntities { get; }

        public abstract bool AddStandardUnitNamesToUserScope { get; }

        public abstract bool AddStandardNetNamespacesToUserScope { get; }

        public abstract bool UsesFunctionsOverlappingSourceContext { get; }

        protected abstract string IntTypeName { get; }

        protected ILanguageInformation languageInformation;

        public BaseLanguageIntellisenseSupport(ILanguageInformation languageInformation)
        {
            this.languageInformation = languageInformation;
        }

        public virtual bool IsParams(string paramDescription)
        {
            return paramDescription.TrimStart().StartsWith("params");
        }
        
        public abstract LexicalContent GetLexicalContent(string text, int offset);

        public virtual void RenameOrExcludeSpecialNames(SymInfo[] symInfos) { }

        // перенести сюда реализацию  EVA
        public abstract string ConstructHeader(string meth, IProcScope scope, int tabCount);

        // перенести сюда реализацию  EVA
        public abstract string ConstructHeader(IProcRealizationScope scope, int tabCount);

        // перенести сюда реализацию  EVA
        public abstract string ConstructOverridedMethodHeader(IProcScope scope, out int off);

        // перенести сюда реализацию  EVA
        public abstract string FindExpression(int off, string Text, int line, int col, out KeywordKind keyw);

        // перенести сюда реализацию  EVA
        public abstract string FindExpressionForMethod(int off, string Text, int line, int col, char pressed_key, ref int num_param);

        public string FindExpressionFromAnyPosition(int off, string Text, int line, int col, out string expr_without_brackets)
        {
            return FindExpressionFromAnyPosition(off, Text, line, col, out _, out expr_without_brackets);
        }

        // перенести сюда реализацию  EVA
        public abstract string FindExpressionFromAnyPosition(int off, string Text, int line, int col, out KeywordKind keyw, out string expr_without_brackets);

        public virtual string FindOnlyIdentifier(int off, string Text, int line, int col, ref string name)
        {
            int i = off - 1;
            if (i < 0)
                return "";
            bool is_char = false;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            if (Text[i] != ' ' && !char.IsControl(Text[i]))
            {
                sb.Remove(0, sb.Length);
                while (i >= 0 && (Char.IsLetterOrDigit(Text[i]) || Text[i] == '_' || Text[i] == '&' || Text[i] == '!'))
                {
                    //sb.Insert(0,Text[i]);//.Append(Text[i]);
                    i--;
                }
                is_char = true;
            }
            i++;
            if (i < Text.Length && Text[i] != ' ' && !char.IsControl(Text[i]))
            {
                while (i < Text.Length && (Char.IsLetterOrDigit(Text[i]) || Text[i] == '_' || Text[i] == '&' || Text[i] == '!'))
                {
                    sb.Append(Text[i]);//.Append(Text[i]);
                    i++;
                }
                is_char = true;
            }
            name = sb.ToString();
            KeywordKind keyw = KeywordKind.None;
            if (is_char)
            {
                return FindExpression(i, Text, line, col, out keyw);
            }
            return null;
        }

        public virtual string FindPattern(int off, string Text, out bool is_pattern)
        {
            System.Text.StringBuilder sb = null;
            is_pattern = false;
            if (off > 0 && (char.IsLetterOrDigit(Text[off - 1]) || Text[off - 1] == '_' || Text[off - 1] == '&' || Text[off - 1] == '!'))
            {
                sb = new System.Text.StringBuilder();
                int i = off - 1;
                is_pattern = true;
                while (i >= 0 && (char.IsLetterOrDigit(Text[i]) || Text[i] == '_' || Text[off - 1] == '&' || Text[i] == '!'))
                    sb.Insert(0, Text[i--]);
                return sb.ToString();
            }
            return null;
        }

        public virtual string GetArrayDescription(string elementType, int rank)
        {
            if (rank == 1)
                return "array of " + elementType;
            else
            {
                StringBuilder sb = new StringBuilder();
                sb.Append('[');
                for (int i = 0; i < rank - 1; i++)
                    sb.Append(DelimiterInIndexer);
                sb.Append(']');
                return "array" + sb.ToString() + " of " + elementType;
            }
        }

        public virtual string GetClassKeyword(class_keyword keyw)
        {
            switch (keyw)
            {
                case class_keyword.Class: return "class";
                case class_keyword.Interface: return "interface";
                case class_keyword.Record: return "record";
                case class_keyword.TemplateClass: return "template class";
                case class_keyword.TemplateRecord: return "template record";
                case class_keyword.TemplateInterface: return "template interface";
            }
            return null;
        }

        public virtual string GetKeyword(SymbolKind kind)
        {
            switch (kind)
            {
                case SymbolKind.Class: return "class";
                case SymbolKind.Enum: return "enum";
                case SymbolKind.Struct: return "record";
                case SymbolKind.Type: return "type";
                case SymbolKind.Interface: return "interface";
                case SymbolKind.Null: return "nil";
            }
            return "";
        }

        public string GetCompiledTypeRepresentation(Type t, MemberInfo mi, ref int line, ref int col)
        {
            StringBuilder sb = new StringBuilder();
            int ln = 1;
            if (t.Namespace == "System")
                sb.AppendLine("unit SystemUnit;");
            else
                sb.AppendLine("unit " + t.Namespace.Replace(".", "_") + ";");
            ln++;
            sb.AppendLine(); ln++;
            sb.AppendLine("type "); ln++;

            if (mi == t)
            {
                line = ln;
                col = 1;
            }
            string doc = CodeCompletionTools.AssemblyDocCache.GetDocumentation(t);
            if (!string.IsNullOrEmpty(doc))
            {
                doc = doc.Trim(' ', '\n', '\t', '\r').Replace(Environment.NewLine, Environment.NewLine + "  /// ");
                doc = doc.Replace("<returns>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_RETURN_VALUE"));
                doc = doc.Replace("<params>", "");
                doc = doc.Replace("<param>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_PARAMETER"));
                doc = doc.Replace("</param>", "");
                sb.AppendLine("  /// " + doc);
            }
            if (mi == t)
            {
                line = get_line_nr(sb);
                col = 1;
            }
            sb.Append("  ");
            int ind = t.Name.IndexOf('`');
            if (ind != -1 || t.IsGenericType)
            {
                if (ind != -1)
                    sb.Append(prepare_member_name(t.Name.Substring(0, ind)));
                else
                    sb.Append(t.Name);
                sb.Append(GenericTypesStartBracket);
                Type[] gen_args = t.GetGenericArguments();
                for (int i = 0; i < gen_args.Length; i++)
                {
                    sb.Append(gen_args[i].Name);
                    if (i < gen_args.Length - 1)
                        sb.Append(", ");
                }
                sb.Append(GenericTypesEndBracket);
            }
            else
                sb.Append(prepare_member_name(t.Name));
            sb.Append(" = " + (t.IsSealed && t.IsAbstract ? "static " : "") + GetClassKeyword(t));
            bool bracket = false;
            if (t.IsEnum)
            {
                sb.AppendLine(get_enum_constants(t));
                sb.AppendLine();
                sb.AppendLine("end.");
                return sb.ToString();
            }
            if (t.BaseType != null && t.BaseType != typeof(object))
            {
                sb.Append("(");
                bracket = true;
                sb.Append(GetFullTypeName(t.BaseType));
            }
            Type[] intfs = t.GetInterfaces();
            if (intfs.Length > 0)
                if (!bracket)
                {
                    sb.Append("(");
                    bracket = true;
                }
                else
                    sb.Append(", ");
            for (int i = 0; i < intfs.Length; i++)
            {
                sb.Append(GetFullTypeName(intfs[i]));
                if (i < intfs.Length - 1)
                    sb.Append(", ");
            }
            if (bracket)
                sb.Append(")");
            sb.AppendLine(); ln++;
            FieldInfo[] fields = t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (fields.Length > 0)
            {
                sb.AppendLine("  {$region " + PascalABCCompiler.StringResources.Get("CODE_COMPLETION_FIELDS") + "}");
                for (int i = 0; i < fields.Length; i++)
                {
                    if (fields[i].DeclaringType == t && !fields[i].IsPrivate && !fields[i].IsAssembly)
                    {
                        doc = CodeCompletionTools.AssemblyDocCache.GetDocumentation(fields[i]);
                        if (!string.IsNullOrEmpty(doc))
                        {
                            doc = doc.Trim(' ', '\n', '\t', '\r').Replace(Environment.NewLine, Environment.NewLine + "    /// ");
                            doc = doc.Replace("<returns>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_RETURN_VALUE"));
                            doc = doc.Replace("<params>", "");
                            doc = doc.Replace("<param>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_PARAMETER"));
                            doc = doc.Replace("</param>", "");
                            sb.AppendLine("    /// " + doc);
                            ln++;
                        }
                        if (fields[i] == mi || fields[i].Name == mi.Name)
                        {
                            line = get_line_nr(sb);
                            col = 3;
                        }
                        sb.Append("    ");
                        sb.Append(GetDescriptionForCompiledField(fields[i]));
                        sb.AppendLine(); ln++;
                        sb.AppendLine(); ln++;
                    }
                }
                sb.AppendLine("  {$endregion}");
                sb.AppendLine();
            }
            EventInfo[] events = t.GetEvents(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (events.Length > 0)
            {
                sb.AppendLine("  {$region " + PascalABCCompiler.StringResources.Get("CODE_COMPLETION_EVENTS") + "}");
                for (int i = 0; i < events.Length; i++)
                {
                    if (events[i].DeclaringType != t)
                        continue;
                    MethodInfo add_meth = events[i].GetAddMethod(true);
                    if (add_meth != null && add_meth.DeclaringType == t && !add_meth.IsPrivate && !add_meth.IsAssembly)
                    {
                        doc = CodeCompletionTools.AssemblyDocCache.GetDocumentation(events[i]);
                        if (!string.IsNullOrEmpty(doc))
                        {
                            doc = doc.Trim(' ', '\n', '\t', '\r').Replace(Environment.NewLine, Environment.NewLine + "    /// ");
                            doc = doc.Replace("<returns>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_RETURN_VALUE"));
                            doc = doc.Replace("<params>", "");
                            doc = doc.Replace("<param>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_PARAMETER"));
                            doc = doc.Replace("</param>", "");
                            sb.AppendLine("    /// " + doc);
                        }

                        if (events[i] == mi || events[i].Name == mi.Name)
                        {
                            line = get_line_nr(sb);
                            col = 3;
                        }
                        sb.Append("    ");
                        sb.Append(GetDescriptionForCompiledEvent(events[i]));
                        sb.AppendLine(); ln++;
                        sb.AppendLine(); ln++;
                    }
                }
                sb.AppendLine("  {$endregion}");
                sb.AppendLine();
            }
            PropertyInfo[] props = t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (props.Length > 0)
            {
                sb.AppendLine("  {$region " + PascalABCCompiler.StringResources.Get("CODE_COMPLETION_PROPERTIES") + "}");
                for (int i = 0; i < props.Length; i++)
                {
                    if (props[i].DeclaringType != t)
                        continue;
                    MethodInfo get_meth = props[i].GetGetMethod(true);
                    if (get_meth != null && get_meth.DeclaringType == t && !get_meth.IsPrivate && !get_meth.IsAssembly)
                    {
                        doc = CodeCompletionTools.AssemblyDocCache.GetDocumentation(props[i]);
                        if (!string.IsNullOrEmpty(doc))
                        {
                            doc = doc.Trim(' ', '\n', '\t', '\r').Replace(Environment.NewLine, Environment.NewLine + "    /// ");
                            doc = doc.Replace("<returns>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_RETURN_VALUE"));
                            doc = doc.Replace("<params>", "");
                            doc = doc.Replace("<param>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_PARAMETER"));
                            doc = doc.Replace("</param>", "");
                            sb.AppendLine("    /// " + doc);
                        }
                        if (props[i] == mi || props[i].Name == mi.Name)
                        {
                            line = get_line_nr(sb);
                            col = 3;
                        }
                        sb.Append("    ");
                        sb.Append(GetDescriptionForCompiledProperty(props[i]).Replace("; readonly", " read"));
                        sb.AppendLine(); ln++;
                        sb.AppendLine(); ln++;
                    }
                }
                sb.AppendLine("  {$endregion}");
                sb.AppendLine();
            }

            ConstructorInfo[] constrs = t.GetConstructors(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (constrs.Length > 0)
            {
                sb.AppendLine("  {$region " + PascalABCCompiler.StringResources.Get("CODE_COMPLETION_CONSTRUCTORS") + "}");
                for (int i = 0; i < constrs.Length; i++)
                {
                    if (constrs[i].DeclaringType == t && !constrs[i].IsPrivate && !constrs[i].IsAssembly)
                    {
                        doc = CodeCompletionTools.AssemblyDocCache.GetDocumentation(constrs[i]);
                        if (!string.IsNullOrEmpty(doc))
                        {
                            doc = doc.Trim(' ', '\n', '\t', '\r').Replace(Environment.NewLine, Environment.NewLine + "    /// ");
                            doc = doc.Replace("<returns>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_RETURN_VALUE"));
                            doc = doc.Replace("<params>", "");
                            doc = doc.Replace("<param>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_PARAMETER"));
                            doc = doc.Replace("</param>", "");
                            sb.AppendLine("    /// " + doc);
                        }
                        if (constrs[i] == mi)
                        {
                            line = get_line_nr(sb);
                            col = 3;
                        }
                        sb.Append("    ");
                        sb.Append(GetDescriptionForCompiledConstructor(constrs[i]));
                        sb.AppendLine(); ln++;
                        sb.AppendLine(); ln++;
                    }
                }
                sb.AppendLine("  {$endregion}");
                sb.AppendLine();
            }
            MethodInfo[] meths = t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (meths.Length > 0)
            {
                sb.AppendLine("  {$region " + PascalABCCompiler.StringResources.Get("CODE_COMPLETION_METHODS") + "}");
                for (int i = 0; i < meths.Length; i++)
                {
                    if (meths[i].DeclaringType == t && !meths[i].IsPrivate && !meths[i].IsAssembly && !meths[i].Name.StartsWith("get_") && !meths[i].Name.StartsWith("set_") && !meths[i].Name.StartsWith("add_") && !meths[i].Name.StartsWith("remove_"))
                    {
                        doc = CodeCompletionTools.AssemblyDocCache.GetDocumentation(meths[i]);
                        if (!string.IsNullOrEmpty(doc))
                        {
                            doc = doc.Trim(' ', '\n', '\t', '\r').Replace(Environment.NewLine, Environment.NewLine + "    /// ");
                            doc = doc.Replace("<returns>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_RETURN_VALUE"));
                            doc = doc.Replace("<params>", "");
                            doc = doc.Replace("<param>", PascalABCCompiler.StringResources.Get("CODE_COMPLETION_PARAMETER"));
                            doc = doc.Replace("</param>", "");
                            sb.AppendLine("    /// " + doc);
                        }
                        if (meths[i] == mi || (meths[i].Name == mi.Name))
                        {
                            line = get_line_nr(sb);
                            col = 3;
                        }
                        sb.Append("    ");
                        sb.Append(GetDescriptionForCompiledMethod(meths[i]));
                        sb.AppendLine(); ln++;
                        sb.AppendLine(); ln++;
                    }
                }
                sb.AppendLine("  {$endregion}");
                sb.AppendLine();
            }

            sb.AppendLine("  end;");
            sb.AppendLine();
            sb.AppendLine("end.");
            return sb.ToString();
        }

        private string GetDescriptionForCompiledField(FieldInfo fi)
        {
            StringBuilder sb = new StringBuilder();
            if (fi.IsPublic)
                sb.Append("public ");
            else if (fi.IsFamily)
                sb.Append("protected ");
            if (!fi.IsLiteral)
                if (fi.IsStatic) sb.Append("static ");
            if (!fi.IsLiteral)
            {
                sb.Append(prepare_member_name(fi.Name));
                sb.Append(" : " + GetFullTypeName(fi.FieldType));
            }
            else
            {
                var fitype = GetFullTypeName(fi.FieldType);
                sb.Append("const " + fi.Name + " : " + fitype);
                sb.Append(" = " + (fitype == "string" ? $"'{fi.GetRawConstantValue().ToString()}'" : fi.GetRawConstantValue().ToString()));
            }
            sb.Append(";");
            return sb.ToString();
        }

        private string GetDescriptionForCompiledEvent(EventInfo ei)
        {
            MethodInfo add_meth = ei.GetAddMethod(true);
            StringBuilder sb = new StringBuilder();
            if (add_meth.IsPublic)
                sb.Append("public ");
            else if (add_meth.IsFamily)
                sb.Append("protected ");
            sb.Append((add_meth.IsStatic ? "static " : "") + "event " + prepare_member_name(ei.Name) + ": " + GetFullTypeName(ei.EventHandlerType) + ";");
            return sb.ToString();
        }

        private string GetDescriptionForCompiledProperty(PropertyInfo pi)
        {
            StringBuilder sb = new StringBuilder();
            MethodInfo get_meth = pi.GetGetMethod(true);
            MethodInfo set_meth = pi.GetSetMethod(true);
            if (get_meth.IsPublic)
                sb.Append("public ");
            else if (get_meth.IsFamily)
                sb.Append("protected ");
            if (get_meth.IsStatic) sb.Append("static ");
            sb.Append("property " + prepare_member_name(pi.Name));
            ParameterInfo[] prms = get_meth.GetParameters();
            if (prms.Length > 0)
            {
                sb.Append('[');
                for (int i = 0; i < prms.Length; i++)
                {
                    sb.Append(prepare_member_name(prms[i].Name));
                    sb.Append(": ");
                    sb.Append(GetFullTypeName(prms[i].ParameterType));
                    if (i < prms.Length - 1)
                        sb.Append(ParameterDelimiter + " ");
                }
                sb.Append(']');
            }
            sb.Append(" : " + GetFullTypeName(pi.PropertyType));
            if (set_meth == null)
                sb.Append("; readonly");
            sb.Append(";");
            return sb.ToString();
        }

        private string GetDescriptionForCompiledConstructor(ConstructorInfo ci)
        {
            StringBuilder sb = new StringBuilder();
            if (ci.IsPublic)
                sb.Append("public ");
            else if (ci.IsFamily)
                sb.Append("protected ");
            if (ci.IsStatic)
                sb.Append("static ");
            sb.Append("constructor ");
            //sb.Append(".");
            //sb.Append("Create");
            sb.Append('(');
            ParameterInfo[] pis = ci.GetParameters();
            for (int i = 0; i < pis.Length; i++)
            {
                if (pis[i].ParameterType.IsByRef)
                    sb.Append("var ");
                else if (IsParams(pis[i]))
                    sb.Append("params ");
                sb.Append(prepare_member_name(pis[i].Name));
                sb.Append(": ");
                if (!pis[i].ParameterType.IsByRef)
                    sb.Append(GetFullTypeName(pis[i].ParameterType));
                else sb.Append(GetFullTypeName(pis[i].ParameterType.GetElementType()));
                if (i < pis.Length - 1)
                    sb.Append(ParameterDelimiter + " ");
            }
            sb.Append(')');
            sb.Append(';');
            return sb.ToString();
        }

        private string get_enum_constants(Type t)
        {
            FieldInfo[] fields = t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            bool outoforder = enum_out_of_order(fields);
            bool is_flags = Attribute.IsDefined(t, typeof(FlagsAttribute));
            int max_name_len = fields.Max(fi => fi.Name.Length);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("(");
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].Name != "value__")
                {
                    sb.Append(' ', 4);
                    sb.Append(fields[i].Name);
                    if (outoforder)
                    {
                        if (is_flags) sb.Append(' ', max_name_len - fields[i].Name.Length);
                        sb.Append(" = ");
                        if (is_flags)
                            sb.Append('$' + Convert.ToInt64(fields[i].GetRawConstantValue()).ToString("X"));
                        else
                            sb.Append(fields[i].GetRawConstantValue());
                    }
                    if (i < fields.Length - 1)
                        sb.AppendLine(",");
                    else
                        sb.AppendLine();
                }
            }
            sb.Append(");");

            return sb.ToString();
        }

        private bool enum_out_of_order(FieldInfo[] fields) //возвращает true, если значения полей этого enum'а идут не по порядку или не с нуля (IDE issue #117)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].Name != "value__")
                {
                    object o = fields[i].GetRawConstantValue(); //ошибка была здесь, так как я не знал, что у констант enum'а может быть другой тип помимо int
                    if (o is byte b1)
                    {
                        if (b1 != i - 1) return true;
                    }
                    else if (o is sbyte b2)
                    {
                        if (b2 != i - 1) return true;
                    }
                    else if (o is short b3)
                    {
                        if (b3 != i - 1) return true;
                    }
                    else if (o is ushort b4)
                    {
                        if (b4 != i - 1) return true;
                    }
                    else if (o is int b5)
                    {
                        if (b5 != i - 1) return true;
                    }
                    else if (o is uint b6)
                    {
                        return true;
                    }
                    else if (o is long b7)
                    {
                        return true;
                    }
                    else if (o is ulong b8)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private int get_line_nr(StringBuilder sb)
        {
            int line = 1;
            for (int i = 0; i < sb.Length; i++)
                if (sb[i] == '\n')
                    line++;
            return line;
        }

        private string GetClassKeyword(Type t)
        {
            if (t.IsInterface)
                return "interface";
            if (t.IsEnum)
                return "";
            if (t.IsValueType)
                return "record";
            if (t.IsClass)
                return "class";
            return "";
        }

        public abstract string GetDescription(IBaseScope scope);


        // поменять на abstract EVA
        public virtual string GetDocumentTemplate(string lineText, string Text, int line, int col, int pos)
        {
            return null;
        }

        public abstract string GetUnitTemplate(string unitName);

        public string GetFullTypeName(ICompiledTypeScope scope, bool no_alias = true)
        {
            return UseCompactPascalSignatures ? FormatPascalScopeType(scope) :
                GetFullTypeName(scope.CompiledType);
        }

        protected abstract string GetFullTypeName(Type ctn, bool no_alias = true);

        protected virtual bool UseCompactPascalSignatures => false;

        public string GetDescriptionForProcedure(IProcScope scope)
        {
            return GetDescriptionForProcedure(scope, spaceLambdaArrows: false);
        }

        public string GetDescriptionForProcedure(IProcScope scope, bool spaceLambdaArrows)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            string extensionType = null;
            bool receiverInPrefix = false;
            if (scope.IsExtension && scope.Parameters.Length > 0)
            {
                extensionType = GetSimpleDescription(scope.Parameters[0].Type);
            }
            if (scope.IsExtension)
            {
                if (extensionType != null && extensionType.IndexOf(' ') != -1)
                {
                    sb.Append("(" + PascalABCCompiler.StringResources.Get("CODE_COMPLETION_EXTENSION") + " " + extensionType + ") ");
                    receiverInPrefix = UseCompactPascalSignatures;
                    extensionType = null;
                }
                else
                {
                    sb.Append("(" + PascalABCCompiler.StringResources.Get("CODE_COMPLETION_EXTENSION") + ") ");
                }
            }

            if (scope.IsStatic) sb.Append("static ");
            if (scope.IsConstructor())
                sb.Append("constructor ");
            else
            if (scope.ReturnType == null && ProcedureName != null)
                sb.Append(ProcedureName + " ");
            else
                sb.Append(FunctionName + " ");
            if (!scope.IsConstructor())
            {
                if (extensionType != null)
                {
                    sb.Append(extensionType + ".");
                    sb.Append(scope.Name);
                }
                else
                {
                    if (!receiverInPrefix)
                        sb.Append(GetTopScopeName(scope.TopScope));
                    sb.Append(scope.Name);
                }
            }
            else
            {
                sb.Append(GetTopScopeNameWithoutDot(scope.TopScope));
            }
            /*string[] template_args = scope.TemplateParameters;
			if (template_args != null)
			{
				sb.Append('<');
				for (int i=0; i<template_args.Length; i++)
				{
					sb.Append(template_args[i]);
					if (i < template_args.Length-1)
						sb.Append(',');
				}
				sb.Append('>');
			}*/
            sb.Append(GetGenericString(GetVisibleTemplateParameters(scope)));
            IElementScope[] parameters = scope.Parameters;
            int firstParameter = scope.IsExtension ? 1 : 0;
            bool showParameters = !UseCompactPascalSignatures || parameters.Length > firstParameter;
            if (showParameters) sb.Append('(');
            for (int i = firstParameter; i < parameters.Length; i++)
            {
                sb.Append(UseCompactPascalSignatures && spaceLambdaArrows
                    ? GetSimpleDescriptionForElementScope(parameters[i], spaceLambdaArrows: true)
                    : GetSimpleDescription(parameters[i]));
                if (i < parameters.Length - 1)
                {
                    sb.Append(ParameterDelimiter + " ");
                }
            }
            if (showParameters) sb.Append(')');
            if (scope.ReturnType != null && !scope.IsConstructor() && !(scope.ReturnType is IProcType && (scope.ReturnType as IProcType).Target == scope))
                sb.Append(ReturnTypeDelimiter + " " + GetSimpleDescription(scope.ReturnType));
            //if (scope.IsStatic) sb.Append("; static");
            if (scope.IsAbstract && UseCompactPascalSignatures) sb.Append("; abstract");
            else if (scope.IsVirtual) sb.Append("; virtual");
            else if (scope.IsAbstract) sb.Append("; abstract");
            else if (scope.IsOverride) sb.Append("; override");
            else if (scope.IsReintroduce) sb.Append("; reintroduce");
            sb.Append(';');
            return sb.ToString();
        }

        public string[] GetIndexerString(IBaseScope scope)
        {
            IBaseScope tmp_si = scope;
            if (scope == null) return null;
            if (scope is IElementScope)
                if ((scope as IElementScope).Indexers.Length == 0)
                    scope = (scope as IElementScope).Type;
            if (scope is IProcScope) scope = (scope as IProcScope).ReturnType;
            if (!(scope is IElementScope))
            {
                ITypeScope ts = scope as ITypeScope;
                if (ts == null) return null;
                ITypeScope[] indexers = ts.Indexers;
                if (tmp_si is ITypeScope)
                    indexers = ts.StaticIndexers;
                if ((indexers == null || indexers.Length == 0) && !(ts is IArrayScope))
                    return null;
                StringBuilder sb = new StringBuilder();
                if (!(tmp_si is ITypeScope))
                    sb.Append("this");
                else
                    sb.Append(GetSimpleDescriptionWithoutNamespace(tmp_si as ITypeScope));
                sb.Append('[');
                if (indexers != null)
                    for (int i = 0; i < indexers.Length; i++)
                    {
                        sb.Append(GetSimpleDescriptionWithoutNamespace(indexers[i]));
                        if (i < indexers.Length - 1)
                            sb.Append(',');
                    }
                else
                    sb.Append(IntTypeName);
                sb.Append("] : ");
                sb.Append(GetSimpleDescriptionWithoutNamespace(ts.ElementType));
                return new string[1] { sb.ToString() };
            }
            else
            {
                IElementScope es = scope as IElementScope;
                ITypeScope[] indexers = es.Indexers;
                if (indexers == null || indexers.Length == 0 || es.ElementType == null) return null;
                StringBuilder sb = new StringBuilder();
                sb.Append(es.Name);
                sb.Append('[');
                for (int i = 0; i < indexers.Length; i++)
                {
                    sb.Append(GetSimpleDescriptionWithoutNamespace(indexers[i]));
                    if (i < indexers.Length - 1)
                        sb.Append(',');
                }
                sb.Append("] : ");
                sb.Append(GetSimpleDescriptionWithoutNamespace(es.ElementType));
                return new string[1] { sb.ToString() };
            }
        }

        protected string GetDescriptionForEnum(IEnumScope scope)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append('(');
            var constants = scope.EnumConsts;
            for (int i = 0; i < constants.Length; i++)
            {
                if (i > 0)
                    sb.Append(", ");
                sb.Append(constants[i]);
                if (i == 2 && constants.Length > 3)
                {
                    sb.Append(", …");
                    break;
                }
            }
            sb.Append(')');
            return sb.ToString();
        }

        private void append_modifiers(StringBuilder sb, IElementScope scope)
        {
            if (scope.IsVirtual) sb.Append("; virtual");
            if (scope.IsAbstract) sb.Append("; abstract");
            if (scope.IsOverride) sb.Append("; override");
            //if (scope.IsStatic) sb.Append("; static");
            if (scope.IsReintroduce) sb.Append("; reintroduce");
        }

        protected string get_index_description(IElementScope scope)
        {
            ITypeScope[] indexers = scope.Indexers;
            if (indexers == null || indexers.Length == 0) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append('[');
            for (int i = 0; i < indexers.Length; i++)
            {
                sb.Append(GetSimpleDescription(indexers[i]));
                if (i < indexers.Length - 1)
                    sb.Append(',');
            }
            sb.Append(']');
            return sb.ToString();
        }

        protected string GetDescriptionForElementScope(IElementScope scope)
        {
            string type_name = null;
            StringBuilder sb = new StringBuilder();
            if (scope.Type == null) type_name = "";
            else
                type_name = GetSimpleDescription(scope.Type);
            if (type_name.StartsWith("$"))
                type_name = type_name.Substring(1, type_name.Length - 1);
            switch (scope.ElemKind)
            {
                case SymbolKind.Variable: sb.Append("var " + GetTopScopeName(scope.TopScope) + scope.Name + ((type_name != "") ? ": " + type_name : "")); break;
                case SymbolKind.Parameter:
                    string parameterLabel = UseCompactPascalSignatures
                        ? PascalABCCompiler.StringResources.Get("CODE_COMPLETION_PARAMETER")
                        : "parameter";
                    if (parameterLabel == "CODE_COMPLETION_PARAMETER") parameterLabel = "parameter";
                    string parameterPrefix = kind_of_param(scope);
                    if (!UseCompactPascalSignatures || scope.ParamKind != parametr_kind.params_parametr)
                        parameterPrefix += parameterLabel.Trim().ToLowerInvariant() + " ";
                    sb.Append(parameterPrefix + scope.Name + ": " + type_name + (scope.ConstantValue != null ? (":=" + scope.ConstantValue.ToString()) : "")); break;
                case SymbolKind.Constant:
                    {
                        if (scope.ConstantValue == null)
                            sb.Append("const " + GetTopScopeName(scope.TopScope) + scope.Name + ": " + type_name);
                        else sb.Append("const " + GetTopScopeName(scope.TopScope) + scope.Name + ": " + type_name + " = " + scope.ConstantValue.ToString());
                    }
                    break;
                case SymbolKind.Event:
                    if (scope.IsStatic) sb.Append("static ");
                    sb.Append("event " + GetTopScopeName(scope.TopScope) + scope.Name + ": " + type_name);
                    append_modifiers(sb, scope);
                    break;
                case SymbolKind.Field:
                    if (scope.IsStatic)
                        sb.Append("static ");
                    else
                        sb.Append("var ");
                    sb.Append(GetTopScopeName(scope.TopScope) + scope.Name + ": " + type_name);
                    append_modifiers(sb, scope);
                    //if (scope.IsStatic) sb.Append("; static");
                    if (scope.IsReadOnly) sb.Append("; readonly");
                    break;
                case SymbolKind.Property:
                    if (scope.IsStatic)
                        sb.Append("static ");
                    sb.Append("property " + GetTopScopeName(scope.TopScope) + scope.Name + get_index_description(scope) + ": " + type_name);
                    if (scope.IsReadOnly)
                        sb.Append("; readonly");
                    append_modifiers(sb, scope);
                    break;

            }
            if (!UseCompactPascalSignatures || (scope.ElemKind != SymbolKind.Variable && scope.ElemKind != SymbolKind.Constant &&
                scope.ElemKind != SymbolKind.Parameter && scope.ElemKind != SymbolKind.Field))
                sb.Append(';');
            return sb.ToString();
        }

        protected string GetDescriptionForArray(IArrayScope scope)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("array");
            ITypeScope[] inds = scope.Indexers;
            if (!scope.IsDynamic)
            {
                sb.Append('[');
                for (int i = 0; i < inds.Length; i++)
                {
                    sb.Append(GetSimpleDescription(inds[i]));
                    if (i < inds.Length - 1) sb.Append(',');
                }
                sb.Append(']');
            }
            if (scope.ElementType != null)
            {
                string s = GetSimpleDescription(scope.ElementType);
                if (s.Length > 0 && s[0] == '$') s = s.Substring(1, s.Length - 1);
                sb.Append(" of " + s);
            }
            return sb.ToString();
        }

        protected string GetDescriptionForDelegate(IProcType t)
        {
            StringBuilder sb = new StringBuilder();
            if (t.Target.ReturnType != null || ProcedureName == null)
                sb.Append(FunctionName);
            else sb.Append(ProcedureName);
            IElementScope[] prms = t.Target.Parameters;
            if (prms.Length > 0)
            {
                sb.Append('(');
                for (int i = 0; i < prms.Length; i++)
                {
                    sb.Append(GetSimpleDescription(prms[i]));
                    if (i < prms.Length - 1)
                    {
                        sb.Append(ParameterDelimiter + " ");
                    }
                }
                sb.Append(')');
            }
            if (t.Target.ReturnType != null)
            {
                sb.Append(ReturnTypeDelimiter + " " + GetSimpleDescription(t.Target.ReturnType));
            }
            return sb.ToString();
        }

        protected string GetDescriptionForCompiledEvent(ICompiledEventScope scope)
        {
            var genericArgs = UseCompactPascalSignatures ? GetPascalGenericArguments(scope.TopScope as ITypeScope) : null;
            string owner = UseCompactPascalSignatures
                ? FormatPascalReflectionType(scope.CompiledEvent.DeclaringType, genericArgs, noAlias: true)
                : GetShortTypeName(scope.CompiledEvent.DeclaringType, true);
            string eventType = UseCompactPascalSignatures
                ? FormatPascalReflectionType(scope.CompiledEvent.EventHandlerType, genericArgs) : GetSimpleDescription(scope.Type);
            return (scope.IsStatic ? "static " : "") + "event " + owner + "." + scope.CompiledEvent.Name + ": " + eventType + ";";
        }

        protected string GetDescriptionForShortString(IShortStringScope scope)
        {
            return "string" + "[" + scope.Length + "]";
        }

        public KeywordKind GetKeywordKind(string name)
        {
            if (languageInformation.KeywordsStorage.KeywordKinds.TryGetValue(name, out var kind))
                return kind;
            else
                return KeywordKind.None;
        }

        public virtual string GetShortName(ICompiledConstructorScope scope)
        {
            return StringConstants.default_constructor_name;
        }

        public string GetShortName(ICompiledTypeScope scope)
        {
            return GetShortTypeName(scope.CompiledType);
        }

        protected string GetShortTypeName(MethodInfo mi)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(mi.Name);
            if (mi.GetGenericArguments().Length > 0)
                sb.Append(GenericTypesStartBracket + GenericTypesEndBracket);
            return sb.ToString();
        }

        public string GetShortName(ICompiledMethodScope scope)
        {
            if (UseCompactPascalSignatures && scope.IsExtension)
                return scope.CompiledMethod.Name + (GetVisibleCompiledTypeArguments(scope).Length > 0
                    ? GenericTypesStartBracket + GenericTypesEndBracket : "");
            return GetShortTypeName(scope.CompiledMethod);
        }


        public string GetShortName(IProcScope scope)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(scope.Name);
            if (GetVisibleTemplateParameters(scope)?.Length > 0)
                sb.Append("<>");
            return sb.ToString();
        }

        public abstract string GetShortTypeName(Type t, bool noalias = true);

        public abstract string GetSimpleDescription(IBaseScope scope);

        protected virtual string GetSimpleDescriptionForType(ITypeScope scope)
        {
            string template_str = GetTemplateString(scope);
            if (scope.Name.StartsWith("$"))
                return scope.Name.Substring(1, scope.Name.Length - 1) + template_str;
            if (!string.IsNullOrEmpty(template_str))
                return scope.Name.Replace(GenericTypesStartBracket + GenericTypesEndBracket, "") + template_str;
            return scope.Name + template_str;
        }

        protected string GetDescriptionForCompiledMethod(ICompiledMethodScope scope)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            ParameterInfo[] pis = scope.CompiledMethod.GetParameters();
            Type declaringType = scope.CompiledMethod.DeclaringType;
            bool interfaceMember = UseCompactPascalSignatures && declaringType.IsInterface;
            string extensionType = null;
            string extensionReceiver = null;
            string parallelReceiver = null;
            Type arrayElementParameter = null;
            string arrayElementType = null;
            var genericArgs = UseCompactPascalSignatures && !scope.IsExtension
                ? GetPascalGenericArguments(scope.DeclaringType, scope.GenericArgs) : scope.GenericArgs;
            // Arrays have an element type but no generic arguments of their own.
            var receiverArguments = scope.IsExtension && genericArgs?.Count > 0 && !(scope.DeclaringType is IArrayScope)
                ? scope.DeclaringType.GenericInstances
                : Array.Empty<ITypeScope>();
            if (scope.IsExtension && scope.Parameters.Length > 0)
            {
                Type receiver = pis[0].ParameterType;
                // IGrouping<TKey, TElement> implements IEnumerable<TElement>.
                if (UseCompactPascalSignatures && receiver.IsGenericType && receiver.GetGenericTypeDefinition() == typeof(IEnumerable<>) &&
                    scope.DeclaringType is ICompiledTypeScope group && group.CompiledType.IsGenericType &&
                    group.CompiledType.GetGenericTypeDefinition() == typeof(IGrouping<,>) && receiverArguments.Length == 2)
                    receiverArguments = new[] { receiverArguments[1] };
                // A closed sequence receiver has a concrete element type even if its scope
                // has not yet populated GenericInstances.
                extensionType = receiver.IsGenericType && !receiver.ContainsGenericParameters &&
                    receiver.GetGenericTypeDefinition() == typeof(IEnumerable<>)
                    ? GetShortTypeName(receiver, false)
                    : GetSimpleDescription(scope.Parameters[0].Type);
                if (UseCompactPascalSignatures && declaringType == typeof(ParallelEnumerable) &&
                    genericArgs?.Count == 1 && receiver.IsGenericType &&
                    (scope.CompiledMethod.Name == nameof(ParallelEnumerable.AsParallel) ||
                     scope.CompiledMethod.Name == nameof(ParallelEnumerable.Where)))
                {
                    parallelReceiver = get_type_instance(receiver, genericArgs);
                    extensionType = parallelReceiver;
                }
                if (receiver.IsArray && receiver.GetElementType() is Type elementParameter &&
                    elementParameter.IsGenericParameter && scope.DeclaringType is IArrayScope array &&
                    array.ElementType != null)
                {
                    arrayElementParameter = elementParameter;
                    arrayElementType = GetSimpleDescription(array.ElementType);
                    extensionType = GetDescriptionForArray(array);
                    genericArgs = genericArgs ?? new List<string>();
                }
            }
            if (scope.IsExtension)
            {
                if (extensionType != null && extensionType.IndexOf(' ') != -1)
                {
                    sb.Append("(" + PascalABCCompiler.StringResources.Get("CODE_COMPLETION_EXTENSION") + " " + extensionType + ") ");
                }
                else
                {
                    sb.Append("(" + PascalABCCompiler.StringResources.Get("CODE_COMPLETION_EXTENSION") + ") ");
                    if (UseCompactPascalSignatures) extensionReceiver = extensionType;
                    extensionType = null;
                }
            }

            if (scope.IsStatic && !scope.IsGlobal) sb.Append("static ");
            if (scope.ReturnType == null && ProcedureName != null)
                sb.Append(ProcedureName + " ");
            else
                sb.Append(FunctionName + " ");
            Dictionary<string, string> generic_param_args = null;
            Dictionary<string, int> class_generic_table = new Dictionary<string, int>();
            Type[] tt = GetVisibleCompiledTypeArguments(scope);
            int gen_ind = 0;
            if (!scope.IsExtension)
            {
                int ind = 0;
                foreach (Type gen_arg in declaringType.GetGenericArguments())
                {
                    if (gen_arg.IsGenericParameter)
                    {
                        if (generic_param_args == null)
                            generic_param_args = new Dictionary<string, string>();
                        if (genericArgs != null && genericArgs.Count > ind)
                            generic_param_args.Add(gen_arg.Name, genericArgs[ind]);
                        else if (scope.DeclaringType.TemplateArguments != null && scope.DeclaringType.TemplateArguments.Length > ind)
                            generic_param_args.Add(gen_arg.Name, scope.DeclaringType.TemplateArguments[ind]);
                    }
                    ind++;
                }
                sb.Append(UseCompactPascalSignatures
                    ? FormatPascalReflectionType(declaringType, genericArgs, generic_param_args, noAlias: true)
                    : GetShortTypeName(declaringType));

            }
            else
            {
                gen_ind = 0;
                generic_param_args = new Dictionary<string, string>();
                if (arrayElementParameter != null)
                    generic_param_args.Add(arrayElementParameter.Name, arrayElementType);
                for (int i = 0; i < pis.Length; i++)
                {
                    if (i == 0)
                    {
                        Type[] class_generic_args = pis[i].ParameterType.GetGenericArguments();
                        for (int j = 0; j < class_generic_args.Length; j++)
                        {
                            if (!class_generic_table.ContainsKey(class_generic_args[j].Name))
                                class_generic_table.Add(class_generic_args[j].Name, j);
                            if (scope.GenericArgs != null && scope.GenericArgs.Count > j)
                            {
                                if (receiverArguments.Length > j)
                                    generic_param_args[class_generic_args[j].Name] = GetSimpleDescription(receiverArguments[j]);
                                else if (scope.DeclaringType is ICompiledTypeScope)
                                {
                                    Type ctn = (scope.DeclaringType as ICompiledTypeScope).CompiledType;
                                    if (ctn.IsGenericType && !ctn.IsGenericTypeDefinition && ctn.GetGenericArguments().Length > j)
                                        generic_param_args[class_generic_args[j].Name] = GetSimpleDescriptionForCompiledType((scope.DeclaringType as ICompiledTypeScope).GetCompiledGenericArguments()[j]);
                                }
                            }
                            else if (scope.DeclaringType.TemplateArguments != null && scope.DeclaringType.TemplateArguments.Length > j)
                                generic_param_args[class_generic_args[j].Name] = scope.DeclaringType.TemplateArguments[j];
                        }
                        break;
                    }
                }
                if (extensionType == null)
                    sb.Append(parallelReceiver ?? extensionReceiver ?? GetShortTypeName(pis[0].ParameterType));
            }
            //if (scope.Name != "Invoke")
            {
                if (extensionType == null)
                    sb.Append(".");
                sb.Append(scope.Name);
            }

            if (tt.Length > 0 && parallelReceiver == null)
            {
                sb.Append(GenericTypesStartBracket);
                for (int i = gen_ind; i < tt.Length; i++)
                {
                    if (tt[i] == arrayElementParameter)
                        sb.Append(arrayElementType);
                    else if (class_generic_table.ContainsKey(tt[i].Name))
                    {
                        int ind = class_generic_table[tt[i].Name];
                        if (scope.GenericArgs != null && scope.GenericArgs.Count > ind)
                        {
                            if (receiverArguments.Length > ind)
                            {
                                sb.Append(GetSimpleDescription(receiverArguments[ind]));
                                if (!generic_param_args.ContainsKey(tt[i].Name))
                                    generic_param_args.Add(tt[i].Name, GetSimpleDescription(receiverArguments[ind]));
                            }
                            else if (scope.DeclaringType is ICompiledTypeScope)
                            {
                                Type ctn = (scope.DeclaringType as ICompiledTypeScope).CompiledType;
                                if (ctn.IsGenericType && !ctn.IsGenericTypeDefinition)
                                {
                                    sb.Append(GetSimpleDescription((scope.DeclaringType as ICompiledTypeScope).GetCompiledGenericArguments()[ind]));
                                    if (!generic_param_args.ContainsKey(tt[i].Name))
                                        generic_param_args.Add(tt[i].Name, GetSimpleDescription((scope.DeclaringType as ICompiledTypeScope).GetCompiledGenericArguments()[ind]));
                                }
                            }
                        }
                    }

                    else
                        sb.Append(UseCompactPascalSignatures ? FormatPascalReflectionType(tt[i]) : tt[i].Name);
                    if (i < tt.Length - 1) sb.Append(", ");
                }
                sb.Append(GenericTypesEndBracket);
            }
            int firstParameter = scope.IsExtension ? 1 : 0;
            bool showParameters = !UseCompactPascalSignatures || pis.Length > firstParameter;
            if (showParameters) sb.Append('(');
            for (int i = firstParameter; i < pis.Length; i++)
            {
                if (pis[i].ParameterType.IsByRef)
                    sb.Append("var ");
                else if (IsParams(pis[i]))
                    sb.Append("params ");
                sb.Append(pis[i].Name);
                sb.Append(": ");
                string inst_type = null;
                if (!pis[i].ParameterType.IsByRef)
                {
                    if (UseCompactPascalSignatures || genericArgs != null)
                    {
                        inst_type = get_type_instance(pis[i].ParameterType, genericArgs, generic_param_args);
                    }
                    if (inst_type == null)
                        sb.Append(GetShortTypeName(pis[i].ParameterType, false));
                    else
                        sb.Append(inst_type);
                    if (pis[i].IsOptional)
                    {
                        sb.Append(" := ");
                        if (pis[i].DefaultValue != null)
                        {
                            if (pis[i].DefaultValue is string) sb.Append($"'{pis[i].DefaultValue.ToString()}'");
                            else sb.Append(pis[i].DefaultValue.ToString());
                        }
                        else sb.Append("nil");
                    }
                }
                else
                {
                    Type t = pis[i].ParameterType.GetElementType();
                    if (UseCompactPascalSignatures || genericArgs != null)
                    {
                        inst_type = get_type_instance(t, genericArgs, generic_param_args);
                    }
                    if (inst_type == null)
                        sb.Append(GetShortTypeName(t, false));
                    else
                        sb.Append(inst_type);
                }
                if (i < pis.Length - 1)
                    sb.Append(ParameterDelimiter + " ");
            }
            if (showParameters) sb.Append(')');
            string ret_inst_type = null;
            if (scope.ReturnType != null)
            {
                Type returnType = scope.CompiledMethod.ReturnType;
                if (UseCompactPascalSignatures)
                    ret_inst_type = FormatPascalReflectionType(returnType, genericArgs, generic_param_args);
                else if (genericArgs != null)
                {
                    ret_inst_type = get_type_instance(scope.CompiledMethod.ReturnType, genericArgs, generic_param_args);
                }
                if (ret_inst_type == null)
                {
                    if (scope.ReturnType is ICompiledTypeScope)
                        sb.Append(ReturnTypeDelimiter + " " + GetFullTypeName((scope.ReturnType as ICompiledTypeScope).CompiledType, false));
                    else
                        sb.Append(ReturnTypeDelimiter + " " + GetSimpleDescription(scope.ReturnType));
                }
                else
                    sb.Append(ReturnTypeDelimiter + " " + ret_inst_type);
            }
            //if (scope.CompiledMethod.IsStatic) sb.Append("; static");
            if (!interfaceMember)
            {
                if (scope.IsAbstract && UseCompactPascalSignatures) sb.Append("; abstract");
                else if (scope.IsVirtual) sb.Append("; virtual");
                else if (scope.IsAbstract) sb.Append("; abstract");
            }
            //else if (scope.CompiledMethod.IsHideBySig) sb.Append("; reintroduce");
            sb.Append(';');
            return sb.ToString();
        }

        // TODO: Адаптировать к многоязычности EVA
        protected string GetDescriptionForCompiledMethod(MethodInfo mi)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();

            if (mi.IsPublic)
                sb.Append("public ");
            else if (mi.IsFamily)
                sb.Append("protected ");
            if (mi.IsStatic) sb.Append("static ");
            if (mi.ReturnType == typeof(void) && ProcedureName != null)
                sb.Append(ProcedureName + " ");
            else
                sb.Append(FunctionName + " ");
            sb.Append(prepare_member_name(mi.Name));
            if (mi.GetGenericArguments().Length > 0)
            {
                Type[] tt = mi.GetGenericArguments();
                sb.Append(GenericTypesStartBracket);
                for (int i = 0; i < tt.Length; i++)
                {
                    sb.Append(tt[i].Name);
                    if (i < tt.Length - 1) sb.Append(", ");
                }
                sb.Append(GenericTypesEndBracket);
            }
            ParameterInfo[] pis = mi.GetParameters();
            bool showParameters = !UseCompactPascalSignatures || pis.Length > 0;
            if (showParameters) sb.Append('(');
            for (int i = 0; i < pis.Length; i++)
            {
                if (pis[i].ParameterType.IsByRef)
                    sb.Append("var ");
                else if (IsParams(pis[i]))
                    sb.Append("params ");
                sb.Append(prepare_member_name(pis[i].Name));
                sb.Append(": ");
                string inst_type = null;
                if (!pis[i].ParameterType.IsByRef)
                {
                    sb.Append(GetFullTypeName(pis[i].ParameterType));
                    if (pis[i].IsOptional)
                    {
                        sb.Append(" := ");
                        if (pis[i].DefaultValue != null)
                        {
                            if (pis[i].DefaultValue is string) sb.Append($"'{pis[i].DefaultValue.ToString()}'");
                            else sb.Append(pis[i].DefaultValue.ToString());
                        }
                        else sb.Append("nil");
                    }
                }
                else
                {
                    Type t = pis[i].ParameterType.GetElementType();
                    sb.Append(GetFullTypeName(t));
                }

                if (i < pis.Length - 1)
                    sb.Append(ParameterDelimiter + " ");
            }
            if (showParameters) sb.Append(')');
            string ret_inst_type = null;
            if (mi.ReturnType != typeof(void))
            {
                sb.Append(ReturnTypeDelimiter + " " + GetFullTypeName(mi.ReturnType));
            }
            //if (scope.CompiledMethod.IsStatic) sb.Append("; static");
            if (!UseCompactPascalSignatures || !mi.DeclaringType.IsInterface)
            {
                if (mi.IsAbstract && UseCompactPascalSignatures) sb.Append("; abstract");
                else if (mi.IsVirtual && !mi.IsFinal) sb.Append("; virtual");
                else if (mi.IsAbstract) sb.Append("; abstract");
            }
            //else if (scope.CompiledMethod.IsHideBySig) sb.Append("; reintroduce");
            sb.Append(';');
            return sb.ToString();
        }

        protected string GetDescriptionForCompiledField(ICompiledFieldScope scope)
        {
            StringBuilder sb = new StringBuilder();
            if (!scope.CompiledField.IsLiteral)
                if (scope.CompiledField.IsStatic && !scope.IsGlobal) sb.Append("static ");
                else sb.Append("var ");
            string inst_type = null;
            var genericArgs = UseCompactPascalSignatures
                ? GetPascalGenericArguments(scope.TopScope as ITypeScope, scope.GenericArgs) : scope.GenericArgs;
            if (UseCompactPascalSignatures || genericArgs != null)
                inst_type = get_type_instance(scope.CompiledField.FieldType, genericArgs);
            var declaringType = scope.CompiledField.DeclaringType;
            string ownerName = UseCompactPascalSignatures
                ? FormatPascalReflectionType(declaringType, genericArgs, noAlias: true) : GetShortTypeName(declaringType);
            if (!scope.CompiledField.IsLiteral)
                sb.Append(ownerName + "." + scope.CompiledField.Name + ": " + (inst_type != null ? inst_type : GetSimpleDescription(scope.Type)));
            else
                sb.Append("const " + ownerName + "." + scope.CompiledField.Name + ": " + GetSimpleDescription(scope.Type));
            //if (scope.CompiledField.IsStatic) sb.Append("; static");
            if (scope.IsReadOnly) sb.Append("; readonly");
            if (!UseCompactPascalSignatures) sb.Append(';');
            return sb.ToString();
        }

        protected string GetDescriptionForCompiledProperty(ICompiledPropertyScope scope)
        {
            StringBuilder sb = new StringBuilder();
            MethodInfo acc = scope.CompiledProperty.GetGetMethod();
            string inst_type = null;
            if (acc != null)
                if (acc.IsStatic) sb.Append("static ");
            var receiver = scope.TopScope as ICompiledTypeScope;
            var genericArgs = UseCompactPascalSignatures
                ? GetPascalGenericArguments(receiver, scope.GenericArgs) : scope.GenericArgs;
            if (UseCompactPascalSignatures)
                inst_type = FormatPascalReflectionType(scope.CompiledProperty.PropertyType, genericArgs);
            else if (scope.Type is ICompiledTypeScope propertyType && genericArgs != null)
                inst_type = get_type_instance(propertyType.CompiledType, genericArgs);
            var owner = scope.CompiledProperty.DeclaringType;
            var ownerName = UseCompactPascalSignatures
                ? FormatPascalReflectionType(owner, genericArgs, noAlias: true)
                : owner.IsGenericType && genericArgs != null && receiver?.CompiledType == owner
                    ? get_type_instance(owner, genericArgs, no_alias: true) : GetShortTypeName(owner);
            sb.Append("property " + ownerName + "." + scope.CompiledProperty.Name + get_indexer_for_prop(scope, genericArgs));
            if (inst_type == null)
            {
                if (scope.Type is ICompiledTypeScope)
                    sb.Append(": " + GetFullTypeName((scope.Type as ICompiledTypeScope).CompiledType, false));
                else
                    sb.Append(": " + GetSimpleDescription(scope.Type));
            }
            else
                sb.Append(": " + inst_type);
            if (acc != null)
                //if (acc.IsStatic) sb.Append("; static");
                if (!owner.IsInterface && acc.IsAbstract && UseCompactPascalSignatures) sb.Append("; abstract");
                else if (!owner.IsInterface && acc.IsVirtual) sb.Append("; virtual");
                else if (!owner.IsInterface && acc.IsAbstract) sb.Append("; abstract");
            if (scope.IsReadOnly) sb.Append("; readonly");
            sb.Append(';');
            return sb.ToString();
        }

        protected string FormatPascalReflectionType(Type type, IReadOnlyList<string> arguments = null,
            Dictionary<string, string> bindings = null, bool noAlias = false)
        {
            if (type.IsGenericParameter)
            {
                if (bindings != null)
                    return bindings.TryGetValue(type.Name, out var bound) ? bound : type.Name;
                return arguments != null && type.GenericParameterPosition < arguments.Count
                    ? arguments[type.GenericParameterPosition] : type.Name;
            }
            if (type.IsArray)
            {
                int rank = type.GetArrayRank();
                return (rank == 1 ? "array" : "array[" + new string(',', rank - 1) + "]") +
                    " of " + FormatPascalReflectionType(type.GetElementType(), arguments, bindings);
            }
            if (type.IsPointer)
                return type == typeof(void).MakePointerType() ? "pointer" :
                    "^" + FormatPascalReflectionType(type.GetElementType(), arguments, bindings);
            if (type.IsByRef)
                return FormatPascalReflectionType(type.GetElementType(), arguments, bindings);
            if (!noAlias && type == typeof(Action)) return "() -> ()";
            if (!type.IsGenericType)
                return GetShortTypeName(type);

            var formatted = type.GetGenericArguments().Select(argument =>
                FormatPascalReflectionType(argument, arguments, bindings)).ToArray();
            if (IsRuntimeTuple(type)) return "(" + string.Join(", ", formatted) + ")";
            if (!noAlias && IsPascalSequence(type)) return "sequence of " + formatted[0];
            if (!noAlias && IsPascalLambdaType(type))
                return FormatPascalLambdaType(type, formatted);
            return GetNestedGenericTypeName(type, formatted);
        }

        protected bool IsPascalLambdaType(Type type) => type == typeof(Action) ||
            type.IsGenericType && type.Namespace == "System" &&
            (type.Name.StartsWith("Func`", StringComparison.Ordinal) ||
             type.Name.StartsWith("Action`", StringComparison.Ordinal) || type.Name == "Predicate`1");

        private string GetNestedGenericTypeName(Type type, string[] arguments)
        {
            int inheritedCount = type.DeclaringType?.GetGenericArguments().Length ?? 0;
            string name = type.IsNested ? type.Name : GetShortTypeName(type);
            int arity = name.IndexOf(type.IsNested ? '`' : '<');
            if (arity >= 0) name = name.Substring(0, arity);
            if (arguments.Length > inheritedCount)
                name += GenericTypesStartBracket + string.Join(", ", arguments.Skip(inheritedCount)) + GenericTypesEndBracket;
            if (type.IsNested)
                name = GetNestedGenericTypeName(type.DeclaringType, arguments.Take(inheritedCount).ToArray()) + "." + name;
            return name;
        }

        private string FormatPascalLambdaType(Type type, string[] arguments)
        {
            bool predicate = type.Name == "Predicate`1";
            bool function = IsPascalFunc(type);
            int count = arguments.Length - (function ? 1 : 0);
            string input = string.Join(", ", arguments.Take(count));
            if (count != 1 || input.StartsWith("array of ", StringComparison.Ordinal) ||
                input.StartsWith("array[", StringComparison.Ordinal) || input.StartsWith("set of ", StringComparison.Ordinal) ||
                input.StartsWith("file of ", StringComparison.Ordinal))
                input = "(" + input + ")";
            return input + " -> " + (predicate ? "boolean" : function ? arguments[count] : "()");
        }

        private List<string> GetPascalGenericArguments(ITypeScope scope, List<string> fallback = null)
        {
            return scope?.GenericInstances?.Length > 0
                ? scope.GenericInstances.Select(GetSimpleDescriptionWithoutNamespace).ToList() : fallback;
        }

        protected string FormatPascalScopeType(ICompiledTypeScope scope)
        {
            return FormatPascalReflectionType(scope.CompiledType, GetPascalGenericArguments(scope));
        }

        protected string GetDescriptionForCompiledConstructor(ICompiledConstructorScope scope)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("constructor ");
            var declaringType = scope.CompiledConstructor.DeclaringType;
            var owner = scope.TopScope as ICompiledTypeScope;
            var genericArguments = GetPascalGenericArguments(owner);
            sb.Append(UseCompactPascalSignatures ? FormatPascalReflectionType(declaringType, genericArguments, noAlias: true) :
                GetShortTypeName(declaringType));
            ParameterInfo[] pis = scope.CompiledConstructor.GetParameters();
            bool showParameters = !UseCompactPascalSignatures || pis.Length > 0;
            if (showParameters) sb.Append('(');
            for (int i = 0; i < pis.Length; i++)
            {
                if (pis[i].ParameterType.IsByRef)
                    sb.Append("var ");
                else if (IsParams(pis[i]))
                    sb.Append("params ");
                sb.Append(pis[i].Name);
                sb.Append(": ");
                var parameterType = pis[i].ParameterType.IsByRef ? pis[i].ParameterType.GetElementType() : pis[i].ParameterType;
                sb.Append(UseCompactPascalSignatures ? FormatPascalReflectionType(parameterType, genericArguments) :
                    GetFullTypeName(parameterType));
                if (i < pis.Length - 1)
                    sb.Append(ParameterDelimiter + " ");
            }
            if (showParameters) sb.Append(')');
            sb.Append(';');
            return sb.ToString();
        }

        private string get_indexer_for_prop(ICompiledPropertyScope scope, List<string> genericArgs)
        {
            if (UseCompactPascalSignatures)
            {
                var parameters = scope.CompiledProperty.GetIndexParameters();
                return parameters.Length == 0 ? "" : "[" + string.Join(", ", parameters.Select(parameter =>
                    FormatPascalReflectionType(parameter.ParameterType, genericArgs))) + "]";
            }
            ITypeScope[] indexers = scope.Indexers;
            if (indexers.Length == 0) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append('[');
            for (int i = 0; i < indexers.Length; i++)
            {
                sb.Append(GetSimpleDescriptionWithoutNamespace(indexers[i]));
                if (i < indexers.Length - 1)
                    sb.Append(',');
            }
            sb.Append(']');
            return sb.ToString();
        }

        protected string prepare_member_name(string s)
        {
            if (IsKeyword(s))
                return "&" + s;
            return s;
        }

        // TODO: Адаптировать к многоязычности EVA
        protected string GetSimpleDescriptionForCompiledType(ICompiledTypeScope scope, bool fullName)
        {
            if (UseCompactPascalSignatures) return FormatPascalScopeType(scope);
            if (scope.CompiledType.Name != null && scope.CompiledType.Name.Contains("Func`"))
            {
                return getLambdaRepresentation(scope, true);
            }
            else if (scope.CompiledType.Name != null && scope.CompiledType.Name.Contains("Action`"))
            {
                return getLambdaRepresentation(scope, false);
            }
            else if (scope.CompiledType.Name != null && scope.CompiledType.Name.Contains("Predicate`1"))
            {
                return getLambdaRepresentation(scope, false);
            }
            else if (IsPascalSequence(scope.CompiledType) || scope.CompiledType.Name == "IEnumerable`1")
            {
                ITypeScope[] instances = scope.GenericInstances;
                if (instances != null && instances.Length > 0)
                {
                    return "sequence of " + GetSimpleDescriptionWithoutNamespace(instances[0]);
                }
                else
                    return "sequence of " + GetShortTypeName(scope.CompiledType.GetGenericArguments()[0], false);
            }
            else if (IsRuntimeTuple(scope.CompiledType))
            {
                ITypeScope[] instances = scope.GenericInstances;
                if (instances != null && instances.Length > 0)
                {
                    return get_tuple_string(instances);
                }
                else
                    return scope.CompiledType.IsGenericTypeDefinition ? "(T1,...)" : get_tuple_string(scope.CompiledType);
            }
            else
            {
                string s = !fullName ? GetShortTypeName(scope.CompiledType) : GetFullTypeName(scope.CompiledType);
                ITypeScope[] instances = scope.GenericInstances;
                if (instances != null && instances.Length > 0)
                {
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    int ind = s.IndexOf(GenericTypesStartBracket);
                    if (ind != -1) sb.Append(s.Substring(0, ind));
                    else
                        sb.Append(s);
                    sb.Append(GenericTypesStartBracket);
                    for (int i = 0; i < instances.Length; i++)
                    {
                        sb.Append(GetSimpleDescriptionWithoutNamespace(instances[i]));
                        if (i < instances.Length - 1) sb.Append(", ");
                    }
                    sb.Append(GenericTypesEndBracket);
                    s = sb.ToString();
                }
                return s;
            }
        }

        protected string GetSimpleDescriptionForCompiledType(ICompiledTypeScope scope)
        {
            return GetSimpleDescriptionForCompiledType(scope, false);
        }

        protected bool IsParams(ParameterInfo _par)
        {
            object[] objarr = _par.GetCustomAttributes(typeof(ParamArrayAttribute), true);
            if ((objarr == null) || (objarr.Length == 0))
            {
                return false;
            }
            return true;
        }

        protected string GetTopScopeName(IBaseScope sc)
        {
            if (sc == null) return "";
            if (sc.Name == "" || sc.Name.Contains("$") || sc.Name == "PABCSystem") return "";
            if (sc is IProcScope) return "";
            if (sc is ITypeScope type)
            {
                if (UseCompactPascalSignatures && (type.GenericInstances?.Length > 0 || type.TemplateArguments?.Length > 0))
                    return GetSimpleDescriptionWithoutNamespace(type) + ".";
                return sc.Name + ((type.TemplateArguments != null && !sc.Name.EndsWith("<>") && sc.Name != "class") ? "<>" : "") + ".";
            }

            if (sc is IInterfaceUnitScope && languageInformation.SpecialModulesAliases != null)
            {
                var p = languageInformation.SpecialModulesAliases.FirstOrDefault(kv => kv.Value == sc.Name);

                if (!p.Equals(default(KeyValuePair<string, string>)))
                    return p.Key + ".";
            }

            return sc.Name + ".";
        }

        protected string GetTopScopeNameWithoutDot(IBaseScope sc)
        {
            if (sc == null) return "";
            if (sc.Name == "" || sc.Name.Contains("$") || sc.Name == "PABCSystem") return "";
            if (sc is IProcScope) return "";
            if (sc is ITypeScope type)
            {
                if (UseCompactPascalSignatures && (type.GenericInstances?.Length > 0 || type.TemplateArguments?.Length > 0))
                    return GetSimpleDescriptionWithoutNamespace(type);
                return sc.Name + ((type.TemplateArguments != null && !sc.Name.EndsWith("<>")) ? "<>" : "");
            }

            if (sc is IInterfaceUnitScope && languageInformation.SpecialModulesAliases != null)
            {
                var p = languageInformation.SpecialModulesAliases.FirstOrDefault(kv => kv.Value == sc.Name);

                if (!p.Equals(default(KeyValuePair<string, string>)))
                    return p.Key + ".";
            }

            return sc.Name;
        }

        protected string kind_of_param(IElementScope scope)
        {
            switch (scope.ParamKind)
            {
                case PascalABCCompiler.SyntaxTree.parametr_kind.const_parametr: return "const ";
                case PascalABCCompiler.SyntaxTree.parametr_kind.var_parametr: return "var ";
                case PascalABCCompiler.SyntaxTree.parametr_kind.params_parametr: return "params ";
                case PascalABCCompiler.SyntaxTree.parametr_kind.out_parametr: return "out ";
            }
            return "";
        }

        protected string GetSimpleDescriptionForElementScope(IElementScope scope)
        {
            return GetSimpleDescriptionForElementScope(scope, spaceLambdaArrows: false);
        }

        private string GetSimpleDescriptionForElementScope(IElementScope scope, bool spaceLambdaArrows)
        {
            string type_name = GetSimpleDescription(scope.Type);
            if (type_name.StartsWith("$")) type_name = type_name.Substring(1, type_name.Length - 1);
            if (spaceLambdaArrows)
                type_name = System.Text.RegularExpressions.Regex.Replace(type_name, @"[ 	]*->[ 	]*", " -> ");
            return kind_of_param(scope) + scope.Name + ": " + type_name + (scope.ConstantValue != null ? (":=" + scope.ConstantValue.ToString()) : "");
        }

        protected string GetSimpleDescriptionForProcedure(IProcScope scope)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            if (scope.TopScope is ITypeScope && scope.Realization == null)
                sb.Append(GetTopScopeName(scope.TopScope));
            sb.Append(scope.Name);
            sb.Append(GetGenericString(GetVisibleTemplateParameters(scope)));
            IElementScope[] parameters = scope.Parameters;
            bool showParameters = !UseCompactPascalSignatures || parameters.Length > 0;
            if (showParameters) sb.Append('(');
            for (int i = 0; i < parameters.Length; i++)
            {
                sb.Append(GetSimpleDescription(parameters[i]));
                if (i < parameters.Length - 1)
                {
                    sb.Append(ParameterDelimiter + " ");
                }
            }
            if (showParameters) sb.Append(')');
            return sb.ToString();
        }

        protected bool IsPascalSequence(Type type) => UseCompactPascalSignatures && type.IsGenericType &&
            type.GetGenericTypeDefinition().FullName == "System.Collections.Generic.IEnumerable`1";

        protected static bool IsRuntimeTuple(Type type) =>
            type.IsGenericType && StringConstants.IsTupleTypeName(type.GetGenericTypeDefinition().FullName);

        protected string get_tuple_string(ITypeScope[] generic_args)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("(");
            for (int i = 0; i < generic_args.Length; i++)
            {
                sb.Append(GetSimpleDescriptionWithoutNamespace(generic_args[i]));
                if (i < generic_args.Length - 1)
                    sb.Append(", ");
            }
            sb.Append(")");
            return sb.ToString();
        }

        protected string get_tuple_string(Type t)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("(");
            Type[] generic_args = t.GetGenericArguments();
            for (int i = 0; i < generic_args.Length; i++)
            {
                sb.Append(GetShortTypeName(generic_args[i], false));
                if (i < generic_args.Length - 1)
                    sb.Append(", ");
            }
            sb.Append(")");
            return sb.ToString();
        }

        // Omit generic parameters that are already displayed in the extension receiver.
        private string[] GetVisibleTemplateParameters(IProcScope method)
        {
            var parameters = method.TemplateParameters;
            if (!UseCompactPascalSignatures || !method.IsExtension || parameters == null ||
                parameters.Length == 0 || method.Parameters == null || method.Parameters.Length == 0)
                return parameters;

            var receiverParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visited = new HashSet<ITypeScope>();
            void Collect(ITypeScope type)
            {
                if (type == null || !visited.Add(type)) return;
                if (type is ITemplateParameterScope)
                {
                    receiverParameters.Add(type.Name.TrimStart('$'));
                    return;
                }
                var instances = type.GenericInstances;
                if (instances != null && instances.Length != 0)
                {
                    foreach (var argument in instances) Collect(argument);
                }
                else if (type is ICompiledTypeScope compiled && !compiled.CompiledType.IsGenericTypeDefinition)
                {
                    foreach (var argument in GetTypeParameters(compiled.CompiledType))
                        receiverParameters.Add(argument.Name);
                }

                if (type is IArrayScope || type is ISetScope || type is IFileScope || type is IPointerScope)
                    Collect(type.ElementType);
                if (type is IProcType lambda)
                {
                    foreach (var parameter in lambda.Target.Parameters ?? Array.Empty<IElementScope>())
                        Collect(parameter.Type as ITypeScope);
                    Collect(lambda.Target.ReturnType);
                }
            }

            Collect(method.Parameters[0].Type as ITypeScope);
            var visible = parameters.Where(name => !receiverParameters.Contains(name)).ToArray();
            return visible.Length == 0 ? null : visible;
        }

        private static IEnumerable<Type> GetTypeParameters(Type type)
        {
            if (type.IsGenericParameter)
                yield return type;
            else if (type.HasElementType)
            {
                foreach (var argument in GetTypeParameters(type.GetElementType()))
                    yield return argument;
            }
            else if (type.IsGenericType)
            {
                foreach (var component in type.GetGenericArguments())
                    foreach (var argument in GetTypeParameters(component))
                        yield return argument;
            }
        }

        private Type[] GetVisibleCompiledTypeArguments(ICompiledMethodScope scope)
        {
            var method = scope.CompiledMethod;
            var arguments = method.GetGenericArguments();
            if (!UseCompactPascalSignatures || !scope.IsExtension || arguments.Length == 0 ||
                method.GetParameters().Length == 0)
                return arguments;
            var definition = method.GetGenericMethodDefinition();
            var receiverParameters = new HashSet<Type>(GetTypeParameters(definition.GetParameters()[0].ParameterType));
            var declarationParameters = definition.GetGenericArguments();
            return arguments.Where((argument, index) => !receiverParameters.Contains(declarationParameters[index])).ToArray();
        }

        protected string GetGenericString(string[] template_args)
        {
            StringBuilder sb = new StringBuilder();
            if (template_args != null)
            {
                sb.Append(GenericTypesStartBracket);
                for (int i = 0; i < template_args.Length; i++)
                {
                    sb.Append(template_args[i]);
                    if (i < template_args.Length - 1)
                        sb.Append(", ");
                }
                sb.Append(GenericTypesEndBracket);
            }
            return sb.ToString();
        }

        public string GetSimpleDescriptionWithoutNamespace(ITypeScope scope)
        {
            ICompiledTypeScope cts = scope as ICompiledTypeScope;
            if (cts == null)
                return GetSimpleDescription(scope);
            if (UseCompactPascalSignatures) return FormatPascalScopeType(cts);
            if (IsRuntimeTuple(cts.CompiledType) || IsPascalFunc(cts.CompiledType) || IsPascalSequence(cts.CompiledType))
                return GetSimpleDescriptionForCompiledType(cts, false);
            string s = GetShortName(cts);
            ITypeScope[] instances = scope.GenericInstances;
            if (instances != null && instances.Length > 0)
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                int ind = s.IndexOf(GenericTypesStartBracket);
                if (ind != -1) sb.Append(s.Substring(0, ind));
                else
                    sb.Append(s);
                sb.Append(GenericTypesStartBracket);
                for (int i = 0; i < instances.Length; i++)
                {
                    sb.Append(GetSimpleDescriptionWithoutNamespace(instances[i]));
                    if (i < instances.Length - 1) sb.Append(", ");
                }
                sb.Append(GenericTypesEndBracket);
                s = sb.ToString();
            }
            return s;
        }

        public abstract string GetStandardTypeByKeyword(KeywordKind keyw);

        public virtual string GetStringForChar(char c)
        {
            return "'" + c.ToString() + "'";
        }

        public virtual string GetStringForSharpChar(int num)
        {
            return "#" + num.ToString();
        }

        public virtual string GetStringForString(string s)
        {
            return "'" + s + "'";
        }

        public abstract string GetSynonimDescription(ITypeScope scope);

        public abstract string GetSynonimDescription(ITypeSynonimScope scope);

        public abstract string GetSynonimDescription(IProcScope scope);

        protected string GetTemplateString(ITypeScope scope)
        {
            var templateString = GetTemplateStringWithoutBrackets(scope);

            if (templateString != null)
                return GenericTypesStartBracket + templateString + GenericTypesEndBracket;

            return null;
        }

        protected string GetTemplateStringWithoutBrackets(ITypeScope scope)
        {
            string[] generic_params = scope.TemplateArguments;
            if (generic_params != null && generic_params.Length > 0)
            {
                ITypeScope[] gen_insts = scope.GenericInstances;
                if (gen_insts == null || gen_insts.Length == 0)
                {
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    for (int i = 0; i < generic_params.Length; i++)
                    {
                        sb.Append(generic_params[i]);
                        if (i < generic_params.Length - 1)
                            sb.Append(',');
                    }
                    return sb.ToString();
                }
                else
                {
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    for (int i = 0; i < gen_insts.Length; i++)
                    {
                        sb.Append(GetSimpleDescriptionWithoutNamespace(gen_insts[i]));
                        if (i < gen_insts.Length - 1)
                            sb.Append(", ");
                    }
                    return sb.ToString();
                }
            }
            return null;
        }

        public virtual bool IsDefinitionIdentifierAfterKeyword(KeywordKind keyw)
        {
            if (keyw == KeywordKind.Function || keyw == KeywordKind.Constructor || keyw == KeywordKind.Destructor || keyw == KeywordKind.Type || keyw == KeywordKind.Var
                   || keyw == KeywordKind.Unit || keyw == KeywordKind.Const || keyw == KeywordKind.Program || keyw == KeywordKind.Punkt)
                return true;
            return false;
        }

        public bool IsKeyword(string value)
        {
            return languageInformation.KeywordsStorage.KeywordsForIntellisenseSet.Contains(value);
        }

        public virtual bool IsMethodCallParameterSeparator(char key)
        {
            return key == ',';
        }

        public virtual bool IsNamespaceAfterKeyword(KeywordKind keyw)
        {
            return keyw == KeywordKind.Uses;
        }

        public virtual bool IsOpenBracketForIndex(char key)
        {
            return key == '[';
        }

        public virtual bool IsOpenBracketForMethodCall(char key)
        {
            return key == '(';
        }

        public virtual bool IsTypeAfterKeyword(KeywordKind keyw)
        {
            if (keyw == KeywordKind.Colon || keyw == KeywordKind.Of || keyw == KeywordKind.TypeDecl)
                return true;
            return false;
        }

        // перенести реализацию сюда EVA
        public virtual string SkipNew(int off, string Text, ref KeywordKind keyw)
        {
            return null;
        }

        public abstract KeywordKind TestForKeyword(string Text, int i);

        // TODO: поправить для универсальности EVA
        protected void TestForKeyword(string Text, int i, ref int bound, bool sym_punkt, out KeywordKind keyword)
        {
            StringBuilder sb = new StringBuilder();
            while (i >= 0 && (char.IsLetterOrDigit(Text[i]) || Text[i] == '_'))
            {
                sb.Insert(0, Text[i]);
                i--;
            }
            while (i >= 0 && char.IsWhiteSpace(Text[i]))
            {
                i--;
            }
            if (i >= 0 && (Text[i] == '.' || Text[i] == '&'))
                sb.Insert(0, Text[i]);
            string s = sb.ToString().ToLower();
            if (s == "new")
            {
                bound = i + 1;
                keyword = KeywordKind.New;
            }
            else if ((s == "procedure" || s == "function") && !sym_punkt)
            {
                keyword = KeywordKind.Function;
            }
            else if (s == "constructor" && !sym_punkt)
            {
                keyword = KeywordKind.Constructor;
            }
            else if (s == "destructor" && !sym_punkt)
            {
                keyword = KeywordKind.Destructor;
            }
            else if (s == "uses")
            {
                keyword = KeywordKind.Uses;
            }
            else if (s == "inherited")
            {
                bound = i + 1;
                keyword = KeywordKind.Inherited;
            }
            else if (s == "raise")
            {
                keyword = KeywordKind.Raise;
            }
            else if (languageInformation.KeywordsStorage.KeywordsTreatedAsFunctions.Contains(s))
            {
                keyword = KeywordKind.None;
            }
            else if (IsKeyword(s))
            {
                keyword = KeywordKind.CommonKeyword;
            }

            else keyword = KeywordKind.None;
        }

        protected bool IsPunctuation(string Text, int ind)
        {
            while (ind < Text.Length && char.IsWhiteSpace(Text[ind]))
                ind++;
            if (ind >= Text.Length)
                return true;
            return char.IsPunctuation(Text[ind]);
        }

        protected bool IsPascalFunc(Type type) => UseCompactPascalSignatures && type.IsGenericType &&
            type.Namespace == "System" && type.Name.StartsWith("Func`", StringComparison.Ordinal);

        protected string getLambdaRepresentation(Type t, bool has_return_value, List<string> parameters, Dictionary<string, string> generic_param_args = null)
        {
            if (UseCompactPascalSignatures && IsPascalLambdaType(t))
                return FormatPascalReflectionType(t, parameters, generic_param_args);
            var arguments = new List<string>();
            int index = 0;
            foreach (Type argument in t.GetGenericArguments())
            {
                if (!argument.IsGenericParameter)
                    arguments.Add(get_type_instance(argument, arguments, generic_param_args));
                else if (generic_param_args != null)
                    arguments.Add(generic_param_args.TryGetValue(argument.Name, out var bound) ? bound : argument.Name);
                else
                    arguments.Add(index < parameters.Count ? parameters[index++] : argument.Name);
            }

            if (arguments.Count == 0)
                return t.Name;
            bool complex = arguments.Any(argument => !isIdentifier(argument));
            if (complex && !IsPascalFunc(t))
                return get_type_instance(t, arguments, generic_param_args, true);

            bool predicate = t.Name == "Predicate`1";
            int count = arguments.Count - (has_return_value && !predicate ? 1 : 0);
            string input = string.Join(UseCompactPascalSignatures ? ", " : ",", arguments.Take(count));
            if (count != 1 ||
                (count == 1 && (input.StartsWith("array of ", StringComparison.Ordinal) ||
                                input.StartsWith("array[", StringComparison.Ordinal) ||
                                input.StartsWith("set of ", StringComparison.Ordinal) ||
                                input.StartsWith("file of ", StringComparison.Ordinal))))
                input = "(" + input + ")";
            string output = predicate ? "boolean" : has_return_value ? arguments[count] : "()";
            return input + (UseCompactPascalSignatures ? " -> " : "->") + output;
        }

        protected string getLambdaRepresentation(ICompiledTypeScope scope, bool has_return_value)
        {
            StringBuilder sb = new StringBuilder();
            ITypeScope[] instances = scope.GenericInstances;
            List<string> parameters = new List<string>();
            if (instances != null && instances.Length > 0)
            {
                foreach (ITypeScope ts in instances)
                    parameters.Add(GetSimpleDescriptionWithoutNamespace(ts));
            }
            /*else
            {
                foreach (Type t in scope.CompiledType.GetGenericArguments())
                    parameters.Add(t.Name);
            }*/
            return getLambdaRepresentation(scope.CompiledType, has_return_value, parameters);
        }

        protected bool isIdentifier(string str)
        {
            foreach (char c in str)
            {
                if (!char.IsLetterOrDigit(c))
                    return false;
            }
            return true;
        }

        protected string get_type_instance(Type t, List<string> generic_args, Dictionary<string, string> generic_param_args = null, bool no_alias = false)
        {
            if (UseCompactPascalSignatures)
                return FormatPascalReflectionType(t, generic_args, generic_param_args, no_alias);
            if (t.IsGenericParameter)
            {
                if (generic_param_args != null)
                {
                    if (generic_param_args.ContainsKey(t.Name))
                        return generic_param_args[t.Name];
                    else
                        return t.Name;
                }
                else if (t.GenericParameterPosition < generic_args.Count)
                    return generic_args[t.GenericParameterPosition];
                else
                    return t.Name;
            }
            if (t.IsArray)
                return "array of " + get_type_instance(t.GetElementType(), generic_args, generic_param_args, no_alias);
            if (IsRuntimeTuple(t) && (!no_alias || !t.IsGenericTypeDefinition))
                return "(" + string.Join(", ", t.GetGenericArguments().Select(
                    argument => get_type_instance(argument, generic_args, generic_param_args))) + ")";
            if (t.ContainsGenericParameters)
            {
                if (!no_alias)
                {
                    if (t.Name == "IEnumerable`1")
                    {
                        Type tt = t.GetGenericArguments()[0];
                        if (generic_param_args != null)
                        {
                            if (tt.IsGenericParameter && generic_param_args.ContainsKey(tt.Name))
                                return "sequence of " + generic_param_args[tt.Name];
                            else
                                return "sequence of " + GetShortTypeName(tt, false);
                        }
                        else
                            return "sequence of " + (generic_args.Count > 0 ? generic_args[0] : GetShortTypeName(tt, false));
                    }
                    else if (t.Name.Contains("Func`") || t.Name.Contains("Predicate`"))
                        return getLambdaRepresentation(t, true, generic_args, generic_param_args);
                    else if (t.Name.Contains("Action`"))
                        return getLambdaRepresentation(t, false, generic_args, generic_param_args);
                }
                string name = GetShortTypeName(t);
                StringBuilder sb = new StringBuilder();
                int ind = name.IndexOf(GenericTypesStartBracket);
                if (ind == -1)
                    return name;
                sb.Append(name.Substring(0, ind));
                Type[] args = t.GetGenericArguments();
                sb.Append(GenericTypesStartBracket);
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i].IsGenericParameter)
                    {
                        if (generic_param_args != null)
                        {
                            if (generic_param_args.ContainsKey(args[i].Name))
                                sb.Append(generic_param_args[args[i].Name]);
                            else
                                sb.Append(args[i].Name);
                        }
                        else if (args[i].GenericParameterPosition < generic_args.Count)
                            sb.Append(generic_args[args[i].GenericParameterPosition]);
                        else
                            sb.Append(args[i].Name);
                    }
                    else
                        sb.Append(get_type_instance(args[i], generic_args, generic_param_args));
                    if (i < args.Length - 1)
                        sb.Append(", ");
                }
                sb.Append(GenericTypesEndBracket);
                return sb.ToString();
            }
            return GetFullTypeName(t, no_alias);
        }

        public int FindClosingParenthesis(string descriptionAfterOpeningParenthesis, char parenthesis)
        {
            char openingParenthesis = parenthesis == ')' ? '(' : '[';

            int count = 1;

            int i = 0;

            foreach (char c in descriptionAfterOpeningParenthesis)
            {
                if (c == openingParenthesis)
                {
                    count++;
                }
                else if (c == parenthesis)
                {
                    count--;
                }

                if (count == 0)
                {
                    break;
                }

                i++;
            }

            if (count > 0)
                return -1;

            return i;
        }

        public int FindParamDelim(string descriptionAfterOpeningParenthesis, int number) => FindParamDelim(descriptionAfterOpeningParenthesis, number, ParameterDelimiter);

        public int FindParamDelimForIndexer(string descriptionAfterOpeningParenthesis, int number) => FindParamDelim(descriptionAfterOpeningParenthesis, number, DelimiterInIndexer);

        public int FindParamDelim(string descriptionAfterOpeningParenthesis, int number, string paramDelim)
        {
            int count = 1;

            int i = 0;

            int delimNum = 0;

            foreach (char c in descriptionAfterOpeningParenthesis)
            {
                if (c == '(' || c == '[' || c == '<' || c == '{')
                {
                    count++;
                }
                else if (c == ')' || c == ']' || c == '}' ||
                    (c == '>' && (i == 0 || descriptionAfterOpeningParenthesis[i - 1] != '-')))
                {
                    count--;
                }

                if (count == 0)
                {
                    break;
                }
                // если не внутри внутренних скобок
                else if (count == 1)
                {
                    if (descriptionAfterOpeningParenthesis.Substring(i).StartsWith(paramDelim))
                    {
                        delimNum++;

                        if (delimNum == number)
                            break;
                    }
                }

                i++;
            }

            if (delimNum < number || i == descriptionAfterOpeningParenthesis.Length)
                return -1;

            return i;
        }
    }
}
