// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using PascalABCCompiler;
using PascalABCCompiler.Contracts.CodeCompletion;
using PascalABCCompiler.Contracts.Parsers;
using PascalABCCompiler.SyntaxTree;
using PascalABCCompiler.TreeRealization;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CodeCompletion
{

    public class ExtensionMethodsCache
    {

    }

    class TypeUtility
    {
        public static bool IsStandType(Type t)
        {
            if (t.IsEnum) return false;
            switch (Type.GetTypeCode(t))
            {
                case TypeCode.Int32:
                case TypeCode.Double:
                case TypeCode.Boolean:
                case TypeCode.String:
                case TypeCode.Char:
                case TypeCode.Byte:
                case TypeCode.SByte:
                case TypeCode.Int16:
                case TypeCode.Int64:
                case TypeCode.UInt16:
                case TypeCode.UInt32:
                case TypeCode.UInt64:
                case TypeCode.Single: return true;
            }
            if (t.IsPointer) return true;
            return false;
        }
        public static string GetTypeName(Type ctn)
        {
            TypeCode tc = Type.GetTypeCode(ctn);
            if (ctn.FullName == null && !ctn.IsArray && !ctn.IsGenericTypeDefinition)
                return "T";
            if (!ctn.IsEnum)
                switch (tc)
                {
                    case TypeCode.Int32: return StringConstants.integer_type_name;
                    case TypeCode.Double: return StringConstants.real_type_name;
                    case TypeCode.Boolean: return StringConstants.bool_type_name;
                    case TypeCode.String: return StringConstants.string_type_name;
                    case TypeCode.Char: return StringConstants.char_type_name;
                    case TypeCode.Byte: return StringConstants.byte_type_name;
                    case TypeCode.SByte: return StringConstants.sbyte_type_name;
                    case TypeCode.Int16: return StringConstants.short_type_name;
                    case TypeCode.Int64: return StringConstants.long_type_name;
                    case TypeCode.UInt16: return StringConstants.ushort_type_name;
                    case TypeCode.UInt32: return StringConstants.uint_type_name;
                    case TypeCode.UInt64: return StringConstants.ulong_type_name;
                    case TypeCode.Single: return StringConstants.float_type_name;
                }
            else return ctn.FullName;

            if (ctn.Name.Contains("`"))
            {
                int len = ctn.GetGenericArguments().Length;
                Type[] gen_ps = ctn.GetGenericArguments();
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                sb.Append(ctn.Namespace + "." + ctn.Name.Substring(0, ctn.Name.IndexOf('`')));
                sb.Append('<');
                for (int i = 0; i < len; i++)
                {
                    sb.Append(gen_ps[i].Name);
                    if (i < len - 1)
                        sb.Append(',');
                }
                sb.Append('>');
                return sb.ToString();
            }
            if (ctn.IsArray) return "array of " + GetTypeName(ctn.GetElementType());
            if (ctn == Type.GetType("System.Void*")) return StringConstants.pointer_type_name;
            return ctn.FullName;
        }

        public static string GetShortTypeName(Type ctn)
        {
            TypeCode tc = Type.GetTypeCode(ctn);
            if (ctn.FullName == null && !ctn.IsArray && !ctn.IsGenericTypeDefinition)
                return "T";
            if (ctn.IsEnum) return ctn.Name;

            if (ctn.Name.Contains("`"))
            {
                int len = ctn.GetGenericArguments().Length;
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                sb.Append(ctn.Name.Substring(0, ctn.Name.IndexOf('`')));
                sb.Append('<');
                sb.Append('>');
                /*sb.Append('<');
                for (int i=0; i<len; i++)
                {
                    sb.Append('T');
                    if (i<len-1)
                    sb.Append(',');
                }
                sb.Append('>');*/
                return sb.ToString();
            }
            //if (ctn.IsArray) return "array of "+GetTypeName(ctn.GetElementType());
            //if (ctn == Type.GetType("System.Void*")) return StringConstants.pointer_type_name;
            return ctn.Name;
        }

        public static string GetTopScopeName(SymScope sc)
        {
            if (sc == null || sc.si == null) return "";
            if (sc.si.name == "" || sc.si.name.Contains("$") || sc.si.name == StringConstants.pascalSystemUnitName) return "";
            if (sc is ProcScope) return "";
            return sc.si.name + ".";
        }
    }



    public class SymScope : IBaseScope
    {
        public SymScope topScope;
        public string file_name;
        public List<SymScope> used_units;
        public SymInfo si;
        public location loc;
        public location head_loc;
        public location body_loc;
        public List<SymScope> members;
        public Hashtable symbol_table;
        public int cur_line = -1;
        public int cur_col = -1;
        public SymScope declaringUnit;
        public string documentation;
        internal bool IsDocumentationHidden => documentation?.StartsWith("--", StringComparison.Ordinal) == true;
        public access_modifer acc_mod;
        public bool is_static = false;
        public bool is_virtual = false;
        public bool is_abstract = false;
        public bool is_override = false;
        public bool is_reintroduce = false;
        
        public List<Position> regions;
        public Dictionary<TypeScope, List<ProcScope>> extension_methods;

        public SymScope() { }

        public SymScope(SymInfo si, SymScope topScope)
        {
            this.si = si;
            si.IsUnitNamespace = true;
            this.topScope = topScope;
            this.used_units = new List<SymScope>();
            members = new List<SymScope>();
        }

        /// <summary>
        /// Использует глубокое копирование SymInfo для создания нового экземпляра, остальное копируется поверхностно
        /// </summary>
        public SymScope CopyWithNewSymInfo()
        {
            var s = (SymScope)MemberwiseClone();
            s.si = new SymInfo(si);
            return s;
        }

        public virtual void Clear()
        {
            if (members != null)
                members.Clear();
            if (symbol_table != null)
                symbol_table.Clear();
            if (used_units != null)
                used_units.Clear();
            if (extension_methods != null)
            {
                foreach (TypeScope ts in extension_methods.Keys)
                {
                    List<ProcScope> meths = extension_methods[ts];
                    foreach (ProcScope meth in meths)
                        ts.RemoveExtensionMethod(ts, meth);
                }
                extension_methods.Clear();
            }
            UnitDocCache.RemoveItem(this);
            declaringUnit = null;
            topScope = null;
        }

        IList<Position> IBaseScope.Regions
        {
            get
            {
                return regions;
            }
        }

        IBaseScope[] IBaseScope.Members
        {
            get
            {
                lock (CodeCompletionController.ModelSyncRoot)
                    return members?.ToArray();
            }
        }

        public virtual ScopeKind Kind
        {
            get
            {
                return ScopeKind.None;
            }
        }

        public access_modifer AccessModifier
        {
            get
            {
                return acc_mod;
            }
        }

        public virtual SymInfo SymbolInfo
        {
            get
            {
                return si;
            }
        }

        public virtual SymbolKind ElemKind
        {
            get
            {
                switch (si.kind)
                {
                    case SymbolKind.Block: return SymbolKind.Block;
                    case SymbolKind.Class: return SymbolKind.Class;
                    case SymbolKind.Constant: return SymbolKind.Constant;
                    case SymbolKind.Delegate: return SymbolKind.Delegate;
                    case SymbolKind.Enum: return SymbolKind.Enum;
                    case SymbolKind.Event: return SymbolKind.Event;
                    case SymbolKind.Field: return SymbolKind.Field;
                    case SymbolKind.Interface: return SymbolKind.Interface;
                    case SymbolKind.Method: return SymbolKind.Method;
                    case SymbolKind.Parameter: return SymbolKind.Parameter;
                    case SymbolKind.Property: return SymbolKind.Property;
                    case SymbolKind.Struct: return SymbolKind.Struct;
                    case SymbolKind.Type: return SymbolKind.Type;
                    case SymbolKind.Variable: return SymbolKind.Variable;
                }
                return SymbolKind.Block;
            }
        }

        public virtual string Name
        {
            get
            {
                return si.name;
            }
        }

        public virtual string Description
        {
            get
            {
                if (si != null) return si.description;
                return null;
            }
        }

        public IBaseScope TopScope
        {
            get
            {
                return topScope;
            }
        }

        public virtual IElementScope MakeElementScope()
        {
            return new ElementScope(this);
        }

        public void IncreaseEndLine()
        {
            this.loc.end_line_num += 1;

        }

        protected bool IsHiddenName(string name)
        {
            char c = name[0];
            return c == '!' || c == '#' || c == '%' || c == '<' || name.Contains("$") || name.Contains("_<>");
        }

        public void AddExtensionMethod(string name, ProcScope meth, TypeScope ts)
        {
            if (ts.original_type != null)
            {
                ts.original_type.AddExtensionMethod(name, meth, ts.original_type);
            }
            if (extension_methods == null)
                extension_methods = new Dictionary<TypeScope, List<ProcScope>>();
            List<ProcScope> meth_list = null;
            if (ts is CompiledScope && (ts as CompiledScope).CompiledType.IsGenericType && !(ts as CompiledScope).CompiledType.IsGenericTypeDefinition)
                ts = TypeTable.get_compiled_type((ts as CompiledScope).CompiledType.GetGenericTypeDefinition());
            if (ts.original_type != null)
                ts = ts.original_type;
            if (!extension_methods.TryGetValue(ts, out meth_list))
            {
                meth_list = new List<ProcScope>();
                extension_methods.Add(ts, meth_list);
            }
            meth_list.Add(meth);
        }

        public void RemoveExtensionMethod(TypeScope ts, ProcScope meth)
        {
            List<ProcScope> meth_list = null;
            if (extension_methods != null && extension_methods.TryGetValue(ts, out meth_list))
            {
                if (meth_list.Contains(meth))
                    meth_list.Remove(meth);
            }
        }

        public SymInfo[] GetSymInfosForExtensionMethods(TypeScope ts)
        {
            /*if (ts is ArrayScope && !(ts as ArrayScope).is_dynamic_arr)
                return new SymInfo[0];*/
            List<SymInfo> lst = new List<SymInfo>();
            List<ProcScope> meth_list = GetExtensionMethods(ts);
            for (int i = 0; i < meth_list.Count; i++)
                lst.Add(meth_list[i].GetExtensionCompletionInfo(ts));
            return lst.ToArray();
        }

        public List<ProcScope> GetExtensionMethods(string name, TypeScope ts)
        {
            /*if (ts is ArrayScope && !(ts as ArrayScope).is_dynamic_arr)
                return new List<ProcScope>();*/
            /*List<ProcScope> meths = GetExtensionMethods(ts, name);
            List<ProcScope> lst = new List<ProcScope>();
            
            for (int i = 0; i < meths.Count; i++)
            {
                if (string.Compare(meths[i].si.name, name, true) == 0)
                {
                    lst.Add(meths[i]);
                }
            }*/
            return GetExtensionMethods(ts, name);
        }

        public List<ProcScope> GetExtensionMethods(TypeScope ts, string name=null)
        {
            StringComparison comparison = CodeCompletionController.CurrentLanguage.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

            if (ts is TypeSynonim)
                return GetExtensionMethods((ts as TypeSynonim).actType, name);
            if (ts.original_type != null)
                return GetExtensionMethods(ts.original_type, name)
                    .Where(method => HasCompatibleExtensionArguments(ts, method)).ToList();
            List<ProcScope> lst = new List<ProcScope>();
            List<ProcScope> meths = null;
            TypeScope tmp_ts = ts;
            if (ts is ArrayScope && !(ts as ArrayScope).is_dynamic_arr && !(ts as ArrayScope).is_multi_dyn_arr)
                return lst;
            if (extension_methods != null)
            {
                while (tmp_ts != null)
                {
                    TypeScope tmp_ts2 = tmp_ts;
                    if (tmp_ts is CompiledScope && (tmp_ts as CompiledScope).CompiledType.IsGenericType && !(tmp_ts as CompiledScope).CompiledType.IsGenericTypeDefinition)
                        tmp_ts2 = TypeTable.get_compiled_type((tmp_ts as CompiledScope).CompiledType.GetGenericTypeDefinition());
                    if (extension_methods.TryGetValue(tmp_ts2, out meths))
                    {
                        foreach (var meth in meths)
                        {
                            if (!lst.Contains(meth) && (name == null || meth.si.name.Equals(name, comparison)))
                                lst.Add(meth);
                        }
                    }
                    else
                    {
                        foreach (TypeScope t in extension_methods.Keys)
                        {
                            if (t.GenericTypeDefinition == tmp_ts2.GenericTypeDefinition || 
                                t.IsEqual(tmp_ts2) || 
                                (t is ArrayScope && tmp_ts2.IsArray && t.Rank == tmp_ts2.Rank) || 
                                ( tmp_ts2 is ArrayScope && t.IsArray && tmp_ts2.Rank == t.Rank) || 
                                t is TemplateParameterScope ||
                                t is FileScope && tmp_ts2 is FileScope &&
                                ((t as FileScope).elementType == null) == ((tmp_ts2 as FileScope).elementType == null)
                                )
                            {
                                var meth_list = extension_methods[t];
                                foreach (var meth in meth_list)
                                {
                                    if (!lst.Contains(meth) && (name == null || meth.si.name.Equals(name, comparison)))
                                        lst.Add(meth);
                                }
                            }
                        }
                    }
                    if (ts is ArrayScope && !(ts as ArrayScope).is_dynamic_arr)
                        tmp_ts = null;
                    else
                        tmp_ts = tmp_ts.baseScope;
                }

                var implementedInterfaces = ts.GetAllImplementedInterfaces();

                if (implementedInterfaces != null)
                {
                    foreach (TypeScope int_ts in implementedInterfaces)
                    {
                        TypeScope int_ts2 = int_ts;
                        if (int_ts is CompiledScope && (int_ts as CompiledScope).CompiledType.IsGenericType && !(int_ts as CompiledScope).CompiledType.IsGenericTypeDefinition)
                            int_ts2 = TypeTable.get_compiled_type((int_ts as CompiledScope).CompiledType.GetGenericTypeDefinition());
                        if (extension_methods.TryGetValue(int_ts2, out meths))
                        {
                            foreach (var meth in meths)
                            {
                                if (!lst.Contains(meth) && (name == null || meth.si.name.Equals(name, comparison)))
                                    lst.Add(meth);
                            }
                        }
                        else
                        {
                            foreach (TypeScope t in extension_methods.Keys)
                            {
                                if (t.GenericTypeDefinition == int_ts2.GenericTypeDefinition || t.IsEqual(int_ts2) ||
                                        (t is ArrayScope && int_ts2.IsArray && t.Rank == int_ts2.Rank) ||
                                        (int_ts2 is ArrayScope && t.IsArray && int_ts2.Rank == t.Rank) ||
                                        t is FileScope && int_ts2 is FileScope &&
                                        ((t as FileScope).elementType == null) == ((int_ts2 as FileScope).elementType == null))
                                {
                                    var meth_list = extension_methods[t];
                                    foreach (var meth in meth_list)
                                    {
                                        if (!lst.Contains(meth) && (name == null || meth.si.name.Equals(name, comparison)))
                                            lst.Add(meth);
                                    }
                                    //break;
                                }
                            }
                        }
                    }
                }
            }
            if (this.used_units != null)
                for (int i = 0; i < this.used_units.Count; i++)
                {
            		if (!hasUsesCycle(this))
                    {
                        var unit_meth_lst = this.used_units[i].GetExtensionMethods(ts, name);
                        foreach (var meth in unit_meth_lst)
                        {
                            if (!lst.Contains(meth) && (name == null || meth.si.name.Equals(name, comparison)))
                                lst.Add(meth);
                        }
                    }
                       
                }
            return lst.Where(method => HasCompatibleExtensionArguments(ts, method)).ToList();
        }

        private static bool HasCompatibleExtensionArguments(TypeScope receiver, ProcScope method)
        {
            // Candidate discovery also visits open definitions. Filter only
            // after returning to the receiver that supplies the actual arguments.
            bool isOpenDefinition = receiver is CompiledScope compiled
                ? compiled.CompiledType.IsGenericTypeDefinition
                : receiver.original_type == null && receiver.generic_params?.Count > 0;
            if (isOpenDefinition && (receiver.GetInstances()?.Count ?? 0) == 0)
                return true;
            var expected = method.parameters?.FirstOrDefault()?.sc as TypeScope;
            if (expected is TypeSynonim synonym)
                expected = synonym.GetLeafActType();
            if (expected == null || expected is TemplateParameterScope || expected.IsGenericParameter)
                return true;
            if (expected is ArrayScope array && receiver.IsArray)
                return MatchesExtensionArgument(receiver.GetElementType(), array.elementType, false);
            var expectedArguments = expected.GetInstances();
            if (expectedArguments == null || expectedArguments.Count == 0)
                return true;

            var candidates = new List<TypeScope>();
            for (var current = receiver; current != null; current = current.baseScope)
                candidates.Add(current);
            var interfaces = receiver.GetAllImplementedInterfaces();
            if (interfaces != null)
                candidates.AddRange(interfaces);
            return candidates.Any(candidate =>
                HaveSameGenericTypeDefinition(candidate, expected) &&
                MatchesExtensionArgument(candidate, expected, false));
        }

        private static bool MatchesExtensionArgument(TypeScope actual, TypeScope expected, bool covariant)
        {
            if (actual is TypeSynonim actualSynonym)
                actual = actualSynonym.GetLeafActType();
            if (expected is TypeSynonim expectedSynonym)
                expected = expectedSynonym.GetLeafActType();
            if (expected is TemplateParameterScope || expected != null && expected.IsGenericParameter)
                return true;
            if (actual == null || expected == null || actual is UnknownScope)
                return false;
            if (actual is TemplateParameterScope || actual.IsGenericParameter)
                return true;
            var expectedArguments = expected.GetInstances();
            var actualArguments = actual.GetInstances();
            if (expectedArguments != null && expectedArguments.Count > 0 &&
                HaveSameGenericTypeDefinition(actual, expected))
            {
                if (actualArguments == null || actualArguments.Count != expectedArguments.Count)
                    return false;
                var definition = expected.GenericTypeDefinition as CompiledScope;
                var parameters = definition?.CompiledType.GetGenericArguments();
                for (int i = 0; i < expectedArguments.Count; i++)
                {
                    // An implicit Pascal receiver parameter can be stored as an unresolved name.
                    if (expectedArguments[i] is UnknownScope placeholder &&
                        expected.original_type?.generic_params?.Any(name =>
                            string.Equals(name, placeholder.Name, StringComparison.OrdinalIgnoreCase)) == true)
                        continue;

                    bool variant = parameters != null &&
                        (parameters[i].GenericParameterAttributes & GenericParameterAttributes.Covariant) != 0;
                    if (!MatchesExtensionArgument(actualArguments[i], expectedArguments[i], variant))
                        return false;
                }
                return true;
            }
            if (actual.IsArray && expected.IsArray)
                return actual.Rank == expected.Rank &&
                    MatchesExtensionArgument(actual.GetElementType(), expected.GetElementType(), true);
            if (actual.IsEqual(expected))
                return true;
            // Generic covariance permits reference conversions, not numeric conversions.
            return covariant && actual is CompiledScope actualCompiled && expected is CompiledScope expectedCompiled &&
                !actualCompiled.CompiledType.IsValueType &&
                expectedCompiled.CompiledType.IsAssignableFrom(actualCompiled.CompiledType);
        }

        protected static bool HaveSameGenericTypeDefinition(TypeScope left, TypeScope right)
        {
            if (left is CompiledScope leftCompiled && right is CompiledScope rightCompiled &&
                leftCompiled.CompiledType.IsGenericType && rightCompiled.CompiledType.IsGenericType)
                return leftCompiled.CompiledType.GetGenericTypeDefinition() == rightCompiled.CompiledType.GetGenericTypeDefinition();
            return (left.original_type ?? left.GenericTypeDefinition) ==
                   (right.original_type ?? right.GenericTypeDefinition);
        }
        
        private bool hasUsesCycle(SymScope unit, int deep=0)
        {
            if (unit.Name == StringConstants.pascalSystemUnitName)
                return true;
            if (deep > 100)
                return true;
            if (this.used_units != null)
        		for (int i = 0; i < this.used_units.Count; i++)
                {
                    if (this.used_units[i] == unit || this.used_units[i] == this)
                    	return true;
                    else
                    {
                        if (this.used_units[i].hasUsesCycle(unit, deep+1))
                            return true;
                    }
                    	
                }
        	return false;
        }
        
        public virtual bool IsAssembliesChanged()
        {
            return false;
        }

        public virtual void InitAssemblies()
        {
        }

        public void AddUsedUnit(SymScope unit)
        {
            // Убрал условие  EVA 14.02.2026
            // if (this.si.name != StringConstants.pascalSystemUnitName || unit is NamespaceScope)
            used_units.Add(unit);
        }

        /// <summary>
        /// Получить массив всех транзитивно используемых модулей (ислючая пр-ва имен).
        /// По умолчанию для InterfaceUnitScope ищутся и зависимости реализации тоже.
        /// </summary>
        public SymScope[] GetRealUsedUnitsTransitive(bool includeImplementationDependenciesForUnit = true)
        {
            var unitsList = new List<SymScope>();

            HashSet<SymScope> visited = new HashSet<SymScope>();

            void CollectUnitsHelper(SymScope currentScope)
            {
                IEnumerable<SymScope> usedUnitsLocal = currentScope.used_units?.Where(unit => unit.file_name != null);

                foreach (var unit in usedUnitsLocal)
                {
                    if (unitsList.Find(u => u.file_name == unit.file_name) == null)
                        unitsList.Add(unit);
                }

                if (currentScope is InterfaceUnitScope interfaceScope && includeImplementationDependenciesForUnit && interfaceScope.impl_scope != null)
                {
                    CollectUnitsHelper(interfaceScope.impl_scope);
                }

                foreach (var unit in usedUnitsLocal)
                {
                    if (!visited.Contains(unit))
                    {
                        visited.Add(unit);
                        CollectUnitsHelper(unit);
                    }
                }
            }

            visited.Add(this);
            CollectUnitsHelper(this);

            unitsList.Remove(this);

            return unitsList.ToArray();
        }

        public virtual string GetFullName()
        {
            return si.name;
        }

        /// <summary>
        /// Построение зависимого от языка описания scope и сохранение его в description, addit_name при необходимости
        /// </summary>
        public virtual void BuildDescription() { }

        /// <summary>
        /// Вызывает BuildDescription для текущего scope, если Description не равно null.
        /// Документация внутри Description остается прежней.
        /// </summary>
        public SymScope WithRefreshedDescription()
        {
            // случай задания описания вручную
            if (documentation != null && documentation.Length > 0 && documentation[0] == '-')
                return this;

            if (Description != null)
            {
                int ind = Description.IndexOf("\n");

                string docs = null;

                if (ind != -1)
                {
                    docs = Description.Substring(ind + 1);
                }

                BuildDescription();

                if (ind != -1)
                {
                    si.description += "\n" + docs;
                }
            }

            return this;
        }

        public virtual string GetDescription()
        {
            if (si != null)
                return si.description;
            return "";
        }

        public virtual string GetDescriptionWithoutDoc()
        {
            return si.name;
        }

        public Position GetPosition()
        {
            Position pos = new Position();
            if (loc != null)
            {
                pos.file_name = loc.file_name;
                pos.line = loc.begin_line_num;
                pos.column = loc.begin_column_num;
                pos.end_line = loc.end_line_num;
                pos.end_column = loc.end_column_num;
            }
            return pos;
        }

        public Position GetHeaderPosition()
        {
            Position pos = new Position();
            if (head_loc != null)
            {
                pos.file_name = head_loc.file_name;
                pos.line = head_loc.begin_line_num;
                pos.column = head_loc.begin_column_num;
                pos.end_line = head_loc.end_line_num;
                pos.end_column = head_loc.end_column_num;
            }
            return pos;
        }

        public Position GetBodyPosition()
        {
            Position pos = new Position();
            if (body_loc != null)
            {
                pos.file_name = body_loc.file_name;
                pos.line = body_loc.begin_line_num;
                pos.column = body_loc.begin_column_num;
                pos.end_line = body_loc.end_line_num;
                pos.end_column = body_loc.end_column_num;
            }
            return pos;
        }

        bool IBaseScope.IsEqual(IBaseScope scope)
        {
            return this.IsEqual(scope as SymScope);
            //return this == scope;
        }

        public virtual bool IsEqual(SymScope ts)
        {
            return this == ts;
        }

        public virtual void AddDocumentation(string doc)
        {
            try
            {
                if (!string.IsNullOrEmpty(doc))
                {
                    doc = doc.Trim(' ', '\n', '\t', '\r');
                    if (!string.IsNullOrEmpty(doc) && !doc.StartsWith("--", StringComparison.Ordinal))
                    {
                        string[] arr = doc.Split(new string[]{"!!"},StringSplitOptions.None);
                        if (CodeCompletionController.currentLanguageISO == "en")
                        {
                            if (arr.Length > 1)
                                doc = arr[1].Trim();
                            else
                                doc = "";
                        }
                        else
                            doc = arr[0].Trim();
                    }
                    this.documentation = doc;
                    if (doc.Length > 0 && doc[0] == '-')
                    {
                        string s = doc.Substring(1);
                        if (s.Length >= 1 && s[0] == '-')
                        {
                            si.description = null;
                            si.has_doc = false;
                            si.not_include = true;
                            return;
                        }
                        s = s.TrimStart(' ', '\t');
                        int end_ind = s.IndexOf('\n');
                        if (end_ind != -1)
                        {
                            si.description = s.Substring(0, end_ind);
                            if (end_ind < s.Length - 1)
                                si.description += "\n" + AssemblyDocCache.GetNormalHint(s.Substring(end_ind + 1));
                        }
                        else
                            si.description = s.Substring(0);
                        //si.describe = s.TrimStart(' ','\t');
                    }
                    else if (doc.Length > 0 && doc[0] == '<')
                    {
                        this.documentation = AssemblyDocCache.GetNormalHint(doc);
                        si.description += "\n" + this.documentation;
                    }
                    else
                    {

                        si.description += "\n" + doc;
                    }
                    si.has_doc = true;
                }
            }
            catch
            {

            }
        }

        public virtual void ClearNames()
        {
            if (members != null)
                foreach (SymScope ss in members)
                    if (ss is ProcScope) ss.ClearNames();
        }

        public virtual  bool InUsesRange(int line, int column)
        {
            return false;
        }

        //proverka na vhozhdenie v scope
        public virtual bool IsInScope(location loc, int line, int column)
        {
            if (loc == null) return false;
            if (loc.begin_line_num < line && loc.end_line_num > line)
                return true;
            if (loc.begin_line_num > line || loc.end_line_num < line)
                return false;
            if (loc.begin_line_num == line && loc.end_line_num == line)
            {
                if (loc.begin_column_num <= column && loc.end_column_num >= column) return true;
                else return false;
            }
            else if (loc.end_line_num != line && loc.begin_column_num <= column) return true;
            else if (loc.begin_line_num != line && loc.end_column_num >= column) return true;
            return false;
        }

        public virtual SymInfo[] GetNamesAsInBaseClass(ExpressionVisitor ev, bool is_static)
        {
            return new SymInfo[0];
        }

        public virtual bool IsChildScopeOf(SymScope ss)
        {
            return false;
        }

        IBaseScope IBaseScope.FindScopeByLocation(int line, int column)
        {
            return this.FindScopeByLocation(line, column);
        }

        public virtual SymScope FindScopeByLocation(int line, int column)
        {
            SymScope minScope = null;

            // задает нужна ли модификация алгоритма с обходом всех кандидатов   EVA
            bool findMinScope = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.UsesFunctionsOverlappingSourceContext;

            SymScope foundScope = FindScopeByLocation(line, column, ref minScope, findMinScope);

            return findMinScope ? minScope?.WithRefreshedDescription() : foundScope?.WithRefreshedDescription();
        }

        // Only used while the completed DOM is queried by semantic correction.
        // Keep the original order and include descendants outside their parent's
        // range (notably a method body following a class declaration).
        private Dictionary<int, List<SymScope>> locationBlocks;
        private const int LinesPerBlock = 16;
        internal void PrepareLocationBlocks()
        {
            if (members == null || members.Count < 64) return;
            var index = new Dictionary<int, List<SymScope>>();
            var blocks = new HashSet<int>();
            var visited = new HashSet<SymScope>();
            bool AddRange(location range)
            {
                if (range == null) return true;
                int first = range.begin_line_num / LinesPerBlock;
                int last = range.end_line_num / LinesPerBlock;
                if (last - first > 4096) return false;
                for (int i = first; i <= last; i++) blocks.Add(i);
                return true;
            }
            bool Collect(SymScope scope)
            {
                if (scope == null || !visited.Add(scope)) return true;
                if (!AddRange(scope.loc)) return false;
                if (scope is ProcRealization body) return Collect(body.def_proc);
                if (scope is TypeScope type && !AddRange(type.predef_loc)) return false;
                if (scope.members != null)
                    foreach (var child in scope.members)
                        if (child != scope.topScope && child.loc != null && !Collect(child)) return false;
                return true;
            }
            foreach (var member in members)
            {
                if (member == this || member == topScope || member.loc == null) continue;
                blocks.Clear();
                visited.Clear();
                if (!Collect(member)) return;
                foreach (int block in blocks)
                {
                    if (!index.TryGetValue(block, out var list))
                        index.Add(block, list = new List<SymScope>());
                    list.Add(member);
                }
            }
            locationBlocks = index;
        }

        internal void ClearLocationBlocks() => locationBlocks = null;

        //naiti scope po location
        //algoritm lokalizueztsja scope v glubinu poka ne naidetsja istinnyj scope, soderzhashij mesto gde nahodimsja
        public virtual SymScope FindScopeByLocation(int line, int column, ref SymScope minScope, bool findMinScope)
        {
            SymScope res = null;

            cur_line = line;
            cur_col = column;
            if (members == null) return null;
            //if (loc != null && loc.begin_line_num <= line && loc.end_line_num >= line && loc.begin_column_num <= column && loc.end_column_num >= column)
            if (IsInScope(loc, line, column))
                minScope = res = this;
            TypeScope ts = this as TypeScope;
            if (res == null && ts != null && ts.predef_loc != null && IsInScope(ts.predef_loc, line, column))
                minScope = res = this;
            var candidates = members;
            if (locationBlocks != null && !locationBlocks.TryGetValue(line / LinesPerBlock, out candidates))
                return res;
            foreach (SymScope ss in candidates)
                if (this != ss && this.topScope != ss && ss.loc != null && (loc == null || loc != null && loc.file_name != null && ss.loc.file_name == loc.file_name))
                {
                    if (IsInScope(ss.loc, line, column))
                    {
                        if (this is TypeScope && ss.loc.end_line_num > loc.end_line_num)
                            continue;
                        res = ss;
                        
                        SymScope tmp = ss.FindScopeByLocation(line, column, ref minScope, findMinScope);
                        if (tmp != null)
                        {
                            res = tmp;
                        }

                        if (!findMinScope)
                            return res;

                        UpdateMinScopeIfNeeded(ref minScope, res);
                    }
                    else if (!(ss is CompiledScope))
                    {
                        SymScope tmp = ss.FindScopeByLocation(line, column, ref minScope, findMinScope);
                        if (tmp != null)
                        {
                            res = tmp;

                            if (!findMinScope)
                                return res;
                            
                            UpdateMinScopeIfNeeded(ref minScope, res);
                        }
                    }
                }
            return res;
        }

        /// <summary>
        /// Сравнивает minScope и scopeToCompare, если второй занимает меньше строк или minScope = null, то minScope = scopeToCompare.
        /// scopeToCompare не должен быть равен null
        /// </summary>
        /// <returns></returns>
        private static SymScope UpdateMinScopeIfNeeded(ref SymScope minScope, SymScope scopeToCompare)
        {
            if (minScope != null)
            {
                if (scopeToCompare.loc.end_line_num - scopeToCompare.loc.begin_line_num <= minScope.loc.end_line_num - minScope.loc.begin_line_num)
                    minScope = scopeToCompare;
            }
            else
            {
                minScope = scopeToCompare;
            }

            return minScope;
        }

        //poluchenie vseh imen posle tochki
        public virtual SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            List<SymInfo> lst = new List<SymInfo>();
            foreach (SymScope ss in members)
            {
                if (ss != this && !(ss is NamespaceScope) && ss.si.kind != SymbolKind.Namespace && !IsHiddenName(ss.si.name))
                {
                    lst.Add(ss.WithRefreshedDescription().si);
                    if (!ss.si.has_doc)
                        UnitDocCache.AddDescribeToComplete(ss);
                }
            }
            return lst.ToArray();
        }

        protected bool IsClassMember(SymScope scope)
        {
            if (scope is ProcScope && (scope as ProcScope).declaringType != null)
                return true;
            if (scope is ElementScope && (scope as ElementScope).declaringUnit is TypeScope)
                return true;
            return false;
        }

        protected bool IsAfterDefinition(int def_line, int def_col)
        {
            if (cur_line == -1 || cur_col == -1) return true;
            if (cur_line > def_line) return true;
            if (cur_line == def_line) return (cur_col > def_col);
            return false;
        }

        public virtual SymInfo[] GetNames()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            List<SymInfo> lst = new List<SymInfo>();
            foreach (SymScope ss in members)
            {
                if (ss != this && !IsHiddenName(ss.si.name))
                {
                    if (ss.loc != null && loc != null)
                    {
                        if (string.Compare(ss.loc.file_name, loc.file_name, true) == 0)
                        {
                            if (IsAfterDefinition(ss.loc.begin_line_num, ss.loc.begin_column_num))
                            {
                                lst.Add(ss.WithRefreshedDescription().si);
                            }
                        }
                        else lst.Add(ss.WithRefreshedDescription().si);
                    }
                    else
                        lst.Add(ss.WithRefreshedDescription().si);
                    if (!ss.si.has_doc)
                        UnitDocCache.AddDescribeToComplete(ss);
                }
            }
            if (topScope != null) lst.AddRange(topScope.GetNames());
            return lst.ToArray();
        }

        public SymInfo[] GetNamesInAllTopScopesNonVirtual(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            List<SymInfo> lst = new List<SymInfo>();
            foreach (SymScope ss in members)
            {
                TypeScope ts = ss as TypeScope;
                if (ss != this && !IsHiddenName(ss.si.name))
                {
                    //if (ts != null && !is_static && ts.IsStatic)
                    //    continue;
                    if (ss.loc != null && loc != null)
                    {
                        if (string.Compare(ss.loc.file_name, loc.file_name, true) == 0)
                        {
                            if (IsAfterDefinition(ss.loc.begin_line_num, ss.loc.begin_column_num))
                            {
                                lst.Add(ss.WithRefreshedDescription().si);
                            }
                            else if (ts != null && ts.predef_loc != null && IsAfterDefinition(ts.predef_loc.begin_line_num, ts.predef_loc.begin_column_num))
                            {
                                lst.Add(ss.WithRefreshedDescription().si);
                            }
                        }
                        else lst.Add(ss.WithRefreshedDescription().si);
                    }
                    else
                        lst.Add(ss.WithRefreshedDescription().si);
                    if (!ss.si.has_doc)
                        UnitDocCache.AddDescribeToComplete(ss);
                }
            }
            if (topScope != null)
                lst.AddRange(topScope.GetNamesInAllTopScopes(all_names, ev, is_static));
            if (used_units != null && all_names)
                for (int i = 0; i < used_units.Count; i++)
                {
                    lst.AddRange(used_units[i].GetNames());
                }
            return lst.ToArray();
        }

        //poluchenie vseh imen vnutri Scope i vo vseh objemlushih scopah
        //ispolzuetsja pri nazhatii ctrl+space
        public virtual SymInfo[] GetNamesInAllTopScopes(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            return GetNamesInAllTopScopesNonVirtual(all_names, ev, is_static);
        }

        public virtual SymInfo[] GetNamesAsInObject()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            List<SymInfo> lst = new List<SymInfo>();
            foreach (SymScope ss in members)
            {
                if (ss != this && !(ss is NamespaceScope) && ss.si.kind != SymbolKind.Namespace) lst.Add(ss.WithRefreshedDescription().si);
                if (!ss.si.has_doc)
                    UnitDocCache.AddDescribeToComplete(ss);
            }
            return lst.ToArray();
        }

        //poisk v scope IsAfterDefinition proverjaet nahoditsja li opisanie do ispolzovanija
        //eto nuzhno tak kak u nas tablicy vse zapolneny
        protected SymScope internal_find(string name, bool check_for_def)
        {
            if (name.Length > 0 && name[0] == '?')
                name = name.Substring(1);
            if (symbol_table != null)
            {
                object o = symbol_table[name];
                if (o == null)
                    return null;
                SymScope ss = null;
                if (o is SymScope)
                    ss = o as SymScope;
                else
                    if (!CodeCompletionController.CurrentLanguage.CaseSensitive)
                        ss = (o as List<SymScope>)[0];
                    else
                    {
                        List<SymScope> lst = o as List<SymScope>;
                        
                        // у generic типов надо убрать префикс
                        string shortName = System.Text.RegularExpressions.Regex.Replace(name, @"`\d+$", "");

                        foreach (SymScope s in lst)
                        {
                            // Добавил второе условие с aliasName, чтобы работали подсказки для anotherName при использовании from ... import name as anotherName EVA
                            if (s.si.name == shortName || s.si.aliasName == shortName)
                            {
                                ss = s;
                                // изменил на возврат первого совпадения для стандартных типов в SPython пока они не в фиктивном модуле, а в SPythonSystem EVA
                                break;
                            }
                        }
                    }
                if (ss == null) return null;
                TypeScope ts = ss as TypeScope;
                if (CodeCompletionController.CurrentLanguage.CaseSensitive)
                {
                    string shortName = System.Text.RegularExpressions.Regex.Replace(name, @"`\d+$", "");

                    if (ss.si.name != shortName && ss.si.aliasName != shortName)
                        return null;
                }
                if (ss.loc != null && loc != null && check_for_def && cur_line != -1 && cur_col != -1)
                {
                    if (string.Compare(ss.loc.file_name, loc.file_name, true) == 0 && this != ss)
                    {
                        if (IsClassMember(ss) || IsAfterDefinition(ss.loc.begin_line_num, ss.loc.begin_column_num) ||
                            ts != null && ts.predef_loc != null && IsAfterDefinition(ts.predef_loc.begin_line_num, ts.predef_loc.begin_column_num))
                        {
                            return ss;
                        }
                        else return null;
                    }
                    else return ss;
                }
                else return ss;
            }
            else
                if (members != null)
                foreach (SymScope ss in members)
                    if (string.Compare(ss.si.name, name, !CodeCompletionController.CurrentLanguage.CaseSensitive) == 0)
                        if (ss.loc != null && loc != null && check_for_def && cur_line != -1 && cur_col != -1)
                        {
                            if (string.Compare(ss.loc.file_name, loc.file_name, !CodeCompletionController.CurrentLanguage.CaseSensitive) == 0 && this != ss)
                            {
                                if (IsClassMember(ss) || IsAfterDefinition(ss.loc.begin_line_num, ss.loc.begin_column_num))
                                {
                                    return ss;
                                }
                                else return null;
                            }
                            else return ss;
                        }
                        else return ss;
            return null;
        }

        protected List<SymScope> internal_find_overloads(string name, bool check_for_def)
        {
            List<SymScope> names = new List<SymScope>();
            if (symbol_table != null)
            {
                object o = symbol_table[name];
                if (o == null)
                    return names;
                List<SymScope> tmp_names = new List<SymScope>();
                if (o is SymScope)
                    tmp_names.Add(o as SymScope);
                else
                    tmp_names.AddRange(o as List<SymScope>);
                foreach (SymScope ss in tmp_names)
                    if (ss.loc != null && loc != null && check_for_def && cur_line != -1 && cur_col != -1)
                    {
                        if (string.Compare(ss.loc.file_name, loc.file_name, true) == 0 && this != ss)
                        {
                            if (IsAfterDefinition(ss.loc.begin_line_num, ss.loc.begin_column_num))
                            {
                                names.Add(ss);
                            }
                            //else return null;
                        }
                        else names.Add(ss);
                    }
                    else names.Add(ss);
            }
            else if (members != null)
                foreach (SymScope ss in members)
                    if (string.Compare(ss.si.name, name, !CodeCompletionController.CurrentLanguage.CaseSensitive) == 0)
                        if (ss.loc != null && loc != null && check_for_def && cur_line != -1 && cur_col != -1)
                        {
                            if (string.Compare(ss.loc.file_name, loc.file_name, true) == 0 && this != ss && ss.topScope != this)
                            {
                                if (IsAfterDefinition(ss.loc.begin_line_num, ss.loc.begin_column_num))
                                {
                                    names.Add(ss);
                                }
                                //else return null;
                            }
                            else
                                names.Add(ss);
                        }
                        else
                            names.Add(ss);
            return names;
        }

        ITypeScope IBaseScope.GetElementType()
        {
            return this.GetElementType();
        }

        public virtual TypeScope GetElementType()
        {
            return null;
        }

        public virtual void AddName(string name, SymScope sc)
        {
            //ht[name] = sc;
            sc.si.name = name;
            members.Add(sc);
        }

        IBaseScope IBaseScope.FindNameOnlyInType(string name)
        {
            return this.FindNameOnlyInType(name);
        }

        public virtual SymScope FindNameOnlyInType(string name)
        {
            return internal_find(name, false);
        }

        public virtual List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return internal_find_overloads(name, false);
        }

        public virtual SymScope FindNameOnlyInThisType(string name)
        {
            return internal_find(name, false);
        }

        public virtual List<SymScope> FindOverloadNames(string name)
        {
            List<SymScope> names = internal_find_overloads(name, true);
            if (topScope != null)
                names.AddRange(topScope.FindOverloadNames(name));
            if (used_units != null)
                for (int i = 0; i < used_units.Count; i++)
                {
                    names.AddRange(used_units[i].FindOverloadNamesOnlyInType(name));
                }
            return names;
        }

        public virtual SymScope FindName(string name)
        {
            SymScope sc = internal_find(name, true);
            if (sc != null && !(sc is InterfaceUnitScope)) 
                return sc;
            SymScope saved_sc = sc;
            if (topScope != null) 
                return topScope.FindName(name);
            for (int i = 0; i < used_units.Count; i++)
            {
                sc = used_units[i].FindNameOnlyInType(name);
                if (sc != null) 
                    return sc;
            }
            return saved_sc;
        }

        public virtual ProcScope FindNameOnlyInUses(string name)
        {
            if (used_units != null)
            {
                foreach (SymScope ss in used_units)
                {
                    SymScope tmp = ss.FindNameOnlyInType(name);
                    if (tmp != null && tmp is ProcScope)
                        return tmp as ProcScope;
                }
            }
            return null;
        }

        IBaseScope IBaseScope.FindNameInAnyOrder(string name)
        {
            return this.FindNameInAnyOrder(name);
        }

        public virtual SymScope FindNameInAnyOrder(string name)
        {
            SymScope sc = internal_find(name, false);
            if (sc != null && !(sc is InterfaceUnitScope)) 
                return sc;
            SymScope saved_sc = sc;
            if (topScope != null) 
                return topScope.FindName(name);
            for (int i = 0; i < used_units.Count; i++)
            {
                sc = used_units[i].FindNameOnlyInType(name);
                if (sc != null) 
                    return sc;
            }
            return saved_sc;
        }
    }

    

    public class InterfaceUnitScope : SymScope, IInterfaceUnitScope
    {
        public ImplementationUnitScope impl_scope;
        private List<Assembly> ref_assms;
        public location uses_source_range;
        private bool is_namespace;
        private List<InterfaceUnitScope> namespace_units = new List<InterfaceUnitScope>();
        private InterfaceUnitScope main_namespace_unit;

        public InterfaceUnitScope(SymInfo si, SymScope topScope, bool isNamespace=false, string fileName=null)
            : base(si, topScope)
        {
            UnitDocCache.AddDescribeToComplete(this);
            this.symbol_table = new Hashtable(StringComparer.CurrentCultureIgnoreCase);
            is_namespace = isNamespace;
            file_name = fileName;

            BuildDescription();
        }

        ~InterfaceUnitScope()
        {

        }

        IImplementationUnitScope IInterfaceUnitScope.ImplementationUnitScope
        {
            get
            {
                return impl_scope;
            }
        }

        public void AddNamespaceUnit(InterfaceUnitScope unit)
        {
            InterfaceUnitScope to_remove = null;
            foreach (var un in namespace_units)
                if (un.file_name == unit.file_name)
                {
                    to_remove = un;
                    break;
                }
            if (to_remove != null)
                namespace_units.Remove(to_remove);
            namespace_units.Add(unit);
            unit.main_namespace_unit = this;
        }

        public override bool InUsesRange(int line, int column)
        {
            if (this.uses_source_range != null)
                return IsInScope(this.uses_source_range, line, this.uses_source_range.end_column_num);
            return false;
        }

        public override void Clear()
        {
            if (is_namespace)
                return;
            base.Clear();
            if (ref_assms != null)
                ref_assms.Clear();
        }

        public override bool IsAssembliesChanged()
        {
            if (ref_assms != null)
                foreach (Assembly a in ref_assms)
                    if (PascalABCCompiler.NetHelper.NetHelper.IsAssemblyChanged(a.ManifestModule.ScopeName))
                        return true;
            return false;
        }

        public override void InitAssemblies()
        {
            if (ref_assms != null)
                foreach (Assembly a in ref_assms)
                    PascalABCCompiler.NetHelper.NetHelper.init_namespaces(a);
        }

        public void AddReferencedAssembly(System.Reflection.Assembly assm)
        {
            if (ref_assms == null) ref_assms = new List<Assembly>();
            else if (ref_assms.Contains(assm)) return;
            ref_assms.Add(assm);
            List<Type> lst;
            PascalABCCompiler.NetHelper.NetHelper.entry_types.TryGetValue(assm, out lst);
            Type entry_type = null;
            if (lst != null && lst.Count > 0)
                entry_type = lst[0];
            if (entry_type != null)
            {
                NamespaceScope ns = new NamespaceScope(entry_type.Namespace);
                ns.entry_type = TypeTable.get_compiled_type(new SymInfo("", SymbolKind.Type, ""), entry_type);
                used_units.Add(ns);
            }
        }

        public override void AddName(string name, SymScope sc)
        {
            string pure_name = name;
            int ind = name.IndexOf('`');
            if (ind != -1)
                pure_name = name.Substring(0, ind);
            sc.si.name = pure_name;
            object o = symbol_table[pure_name];
            if (o != null && !IsHiddenName(pure_name))
            {
                if (o is SymScope)
                {
                    List<SymScope> lst = new List<SymScope>();
                    lst.Add(o as SymScope);
                    lst.Add(sc);
                    symbol_table[name] = lst;
                    if (pure_name != name)
                        symbol_table[pure_name] = lst;
                }
                else
                {
                    (o as List<SymScope>).Add(sc);
                }
            }
            else
            {
                symbol_table[name] = sc;
                if (pure_name != name)
                    symbol_table[pure_name] = sc;
            }
                
            members.Add(sc);
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.UnitInterface;
            }
        }

        public bool IsNamespaceUnit
        {
            get
            {
                return is_namespace;
            }
        }

        internal void AddReexport(InterfaceUnitScope source, string sourceName, string publicName)
        {
            if (source == this || FindNameOnlyInType(publicName) != null)
                return;

            var group = source.FindOverloadNamesOnlyInType(sourceName);
            if (group.Count != 0 && group.All(s => s is TypeScope))
            {
                foreach (TypeScope type in group)
                {
                    var info = new SymInfo(type.si) { name = publicName };
                    var alias = new TypeSynonim(info, type, type.generic_params)
                    {
                        loc = type.loc, head_loc = type.head_loc, body_loc = type.body_loc,
                        declaringUnit = type.declaringUnit, topScope = type.topScope
                    };
                    AddName(publicName, alias);
                }
                return;
            }
            if (group.Count == 1 && group[0] is ElementScope element &&
                (element.ElemKind == SymbolKind.Constant || element.ElemKind == SymbolKind.Variable))
            {
                var alias = (ElementScope)element.CopyWithNewSymInfo();
                AddName(publicName, alias);
                alias.MakeDescription();
                return;
            }
            if (group.Any(s => !(s is ProcScope procedure) || procedure.is_extension))
                return;

            // The original overload chain and the original symbol names belong to the source unit.
            ProcScope previous = null;
            foreach (ProcScope procedure in group)
            {
                var alias = (ProcScope)procedure.CopyWithNewSymInfo();
                alias.nextProc = null;
                AddName(publicName, alias);
                alias.Complete();
                if (previous != null)
                    previous.nextProc = alias;
                previous = alias;
            }
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            SymInfo[] names = base.GetNamesAsInObject(ev);
            if (namespace_units.Count == 0)
                return names;
            List<SymInfo> lst = new List<SymInfo>();
            lst.AddRange(names);
            foreach (var un in namespace_units)
                lst.AddRange(un.GetNamesAsInObject(ev));
            return lst.ToArray();
        }

        public override SymInfo[] GetNames()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            SymInfo[] names = base.GetNames();
            if (namespace_units.Count == 0)
                return names;
            List<SymInfo> lst = new List<SymInfo>();
            lst.AddRange(names);
            foreach (var un in namespace_units)
                lst.AddRange(un.GetNames());
            return lst.ToArray();
        }

        public override SymInfo[] GetNamesInAllTopScopes(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            SymInfo[] names = base.GetNamesInAllTopScopes(all_names, ev, is_static);
            if (namespace_units.Count == 0 && main_namespace_unit == null)
                return names;
            List<SymInfo> lst = new List<SymInfo>();
            lst.AddRange(names);
            if (main_namespace_unit != null)
            { 
                foreach (var un in main_namespace_unit.namespace_units)
                    if (un != this)
                        lst.AddRange(un.GetNamesInAllTopScopesNonVirtual(all_names, ev, is_static));
            }
            else
            {
                foreach (var un in namespace_units)
                    lst.AddRange(un.GetNamesInAllTopScopes(all_names, ev, is_static));
            }
                
            return lst.ToArray();
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            SymInfo[] names = base.GetNamesAsInObject();
            if (namespace_units.Count == 0)
                return names;
            List<SymInfo> lst = new List<SymInfo>();
            lst.AddRange(names);
            foreach (var un in namespace_units)
                lst.AddRange(un.GetNamesAsInObject());
            return lst.ToArray();
        }

        public override void BuildDescription()
        {
            si.description = ToString();
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetSimpleDescription(this);
        }
    }

    public class NamespaceUnitScope : SymScope
    {
        public List<InterfaceUnitScope> units;

        public NamespaceUnitScope(SymInfo si, SymScope topScope) : base(si, topScope)
        {
            units = new List<InterfaceUnitScope>();
        }

        public override SymScope FindName(string name)
        {
            foreach (InterfaceUnitScope unit in units)
            {
                SymScope ss = unit.FindName(name);
                if (ss != null)
                    return ss;
            }
            return null;
        }
    }

    //interfejsnyj scope
    public class ImplementationUnitScope : SymScope, IImplementationUnitScope
    {
        public location uses_source_range;

        public ImplementationUnitScope(SymInfo si, SymScope topScope)
            : base(si, topScope)
        {
            this.symbol_table = new Hashtable(StringComparer.CurrentCultureIgnoreCase);
        }

        public override bool InUsesRange(int line, int column)
        {
            if (this.uses_source_range != null)
                return IsInScope(this.uses_source_range, line, this.uses_source_range.end_column_num);
            return false;
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.UnitImplementation;
            }
        }

        //osobyj porjadok poiska
        //ishem v scope, potom v usesah scopa, potom v interfacenom scope (i usesah intefejsnogo scopa)
        public override SymScope FindName(string name)
        {
            SymScope sc = internal_find(name, true);
            if (sc != null) return sc;
            for (int i = 0; i < used_units.Count; i++)
            {
                sc = used_units[i].FindNameOnlyInType(name);
                if (sc != null) return sc;
            }
            if (topScope != null) return topScope.FindName(name);
            return null;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            List<SymScope> names = internal_find_overloads(name, true);
            for (int i = 0; i < used_units.Count; i++)
            {
                names.AddRange(used_units[i].FindOverloadNamesOnlyInType(name));
            }
            if (topScope != null)
                names.AddRange(topScope.FindOverloadNames(name));
            return names;
        }

        public override void AddName(string name, SymScope sc)
        {
            string pure_name = name;
            int ind = name.IndexOf('`');
            if (ind != -1)
                pure_name = name.Substring(0, ind);
            sc.si.name = pure_name;
            object o = symbol_table[pure_name];
            if (o != null && !IsHiddenName(pure_name))
            {
                if (o is SymScope)
                {
                    List<SymScope> lst = new List<SymScope>();
                    lst.Add(o as SymScope);
                    lst.Add(sc);
                    symbol_table[name] = lst;
                    if (pure_name != name)
                        symbol_table[pure_name] = lst;
                }
                else
                {
                    (o as List<SymScope>).Add(sc);
                }
            }
            else
            {
                symbol_table[name] = sc;
                if (pure_name != name)
                    symbol_table[pure_name] = sc;
            }

            members.Add(sc);
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            SymScope sc = internal_find(name, false);
            if (sc != null) return sc;
            for (int i = 0; i < used_units.Count; i++)
            {
                sc = used_units[i].FindNameOnlyInType(name);
                if (sc != null) return sc;
            }
            if (topScope != null) return topScope.FindName(name);
            return null;
        }
    }

    /// <summary> 
    ///element - perem, pole, parametr, svojstvo, konstanta
    ///takzhe obertka nad vsem ostalnym, ispolzuetsja v ExpressionVisitor
    /// </summary>
    public class ElementScope : SymScope, IElementScope
    {
        public SymScope sc;
        public PascalABCCompiler.SyntaxTree.parametr_kind param_kind;
        public object cnst_val;
        public List<TypeScope> indexers;
        public TypeScope elementType;
        public bool is_readonly;

        public ElementScope() { }
        public ElementScope(SymInfo si, SymScope sc, SymScope topScope)
        {
            this.si = si;
            this.sc = sc;
            this.topScope = topScope;
            
            MakeDescription();
            //UnitDocCache.AddDescribeToComplete(this);
            //if (sc is ProcScope) si.kind = SymbolKind.Delegate;
            //si.describe = si.name + ": " + sc.ToString();
        }

        public ElementScope(SymInfo si, SymScope sc, object cnst_val, SymScope topScope)
        {
            this.si = si;
            this.sc = sc;
            this.topScope = topScope;
            this.cnst_val = cnst_val;
            MakeDescription();
            //UnitDocCache.AddDescribeToComplete(this);
        }

        public ElementScope(SymScope sc)
        {
            this.si = new SymInfo("", SymbolKind.Type, "");
            this.sc = sc;
            if (sc != null)
                this.acc_mod = sc.acc_mod;
            //UnitDocCache.AddDescribeToComplete(this);
            if (sc is ProcScope)
            {
                MakeDescription();
                si.kind = SymbolKind.Delegate;
            }
        }

        public virtual bool IsReadOnly
        {
            get
            {
                return is_readonly;
            }
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.ElementScope;
            }
        }

        public bool IsIndexedProperty
        {
            get
            {
                return this.ElemKind == SymbolKind.Property && indexers != null && indexers.Count > 0;
            }
           
        }

        public PascalABCCompiler.SyntaxTree.parametr_kind ParamKind
        {
            get
            {
                return param_kind;
            }
        }

        public IBaseScope Type
        {
            get
            {
                return sc;
            }
        }

        public object ConstantValue
        {
            get
            {
                return cnst_val;
            }
        }

        public virtual ITypeScope ElementType
        {
            get
            {
                return elementType;
            }
        }

        public ITypeScope[] Indexers
        {
            get
            {
                return GetIndexers();
            }
        }

        public virtual bool IsVirtual
        {
            get
            {
                return is_virtual;
            }
        }

        public virtual bool IsOverride
        {
            get
            {
                return is_override;
            }
        }

        public virtual bool IsStatic
        {
            get
            {
                return is_static;
            }
        }

        public virtual bool IsAbstract
        {
            get
            {
                return is_abstract;
            }
        }

        public virtual bool IsReintroduce
        {
            get
            {
                return is_reintroduce;
            }
        }

        public override void BuildDescription()
        {
            si.description = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }   

        public void MakeDescription()
        {
            if (IsDocumentationHidden)
            {
                si.description = null;
                return;
            }
            si.description = CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetDescription(this);
            if (!string.IsNullOrEmpty(documentation))
                si.description += Environment.NewLine + documentation;
        }

        public virtual void AddIndexer(TypeScope ts)
        {
            if (indexers == null) indexers = new List<TypeScope>();
            indexers.Add(ts);
        }

        public virtual TypeScope[] GetIndexers()
        {
            if (indexers != null && indexers.Count > 0)
                return indexers.ToArray();
            else return new TypeScope[0];
        }

        public override SymScope FindName(string s)
        {
            if (string.Compare(si.name, s, true) == 0)
                return this;
            return topScope.FindName(s);
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            if (string.Compare(si.name, name, true) == 0)
                return new List<SymScope>() { this };
            List<SymScope> names = sc.FindOverloadNames(name);
            if (topScope != null)
                names.AddRange(topScope.FindOverloadNames(name));
            return names;
        }

        public override TypeScope GetElementType()
        {
            return sc.GetElementType();
        }

        //		public override SymInfo[] GetNames(ExpressionVisitor ev)
        //		{
        //			return sc.GetNamesAsInObject(ev);
        //		}

        public override SymInfo[] GetNamesAsInObject()
        {
            return sc.GetNamesAsInObject();
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            return sc.GetNamesAsInObject(ev);
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return sc.FindNameOnlyInType(name);
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            return sc.FindNameOnlyInThisType(name);
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return sc.FindOverloadNamesOnlyInType(name);
        }

        public override SymInfo[] GetNames()
        {
            return sc.GetNamesAsInObject();
        }

        public override SymInfo[] GetNamesInAllTopScopes(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            return topScope.GetNamesInAllTopScopes(all_names, ev, is_static);
        }

        public override bool IsEqual(SymScope ts)
        {
           
            if (this == ts)
                return true;
            if (this.Name != ts.Name)
                return false;
            
            ElementScope es = ts as ElementScope;
            if (es == null)
                return false;
            if (this.sc != es.sc)
                return false;
            if (this.si.kind != SymbolKind.Parameter || ts.si.kind != SymbolKind.Parameter)
                return false;
            ProcScope ps1 = this.topScope as ProcScope;
            ProcScope ps2 = es.topScope as ProcScope;
            if (ps1 == null || ps2 == null)
                return false;
            if (ps1 == ps2 || ps1 is ProcRealization && (ps1 as ProcRealization).def_proc == ps2 || ps1.procRealization == ps2)
                return true;
            return false;
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetSimpleDescription(this);
        }
    }

    //relizacija procedury delegiruet vse metody svoemu opisaniju
    public class ProcRealization : ProcScope, IProcRealizationScope
    {
        public ProcScope def_proc;
        public SymScope top_mod_scope;
        internal location methodNameLocation;

        public ProcRealization(ProcScope def_proc, SymScope top_mod_scope)
        {
            this.def_proc = def_proc;
            this.top_mod_scope = top_mod_scope;
            def_proc.procRealization = this;
            this.topScope = def_proc.topScope;
            this.si = new SymInfo(def_proc.si.name, def_proc.si.kind, def_proc.si.description);
            this.documentation = def_proc.documentation;
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.ProcRealization;
            }
        }

        public IProcScope DefProc
        {
            get
            {
                return def_proc;
            }
        }

        public override bool IsVirtual
        {
            get
            {
                return def_proc.is_virtual;
            }
        }

        public override bool IsOverride
        {
            get
            {
                return def_proc.is_override;
            }
        }

        public override bool IsStatic
        {
            get
            {
                return def_proc.is_static;
            }
        }

        public override bool IsAbstract
        {
            get
            {
                return def_proc.is_abstract;
            }
        }

        public override bool IsReintroduce
        {
            get
            {
                return def_proc.is_reintroduce;
            }
        }

        public override IElementScope[] Parameters
        {
            get
            {
                return def_proc.Parameters;
            }
        }

        public override void AddName(string name, SymScope sc)
        {
            //ht[name] = sc;
            def_proc.AddName(name, sc);
        }

        public override bool IsConstructor()
        {
            return def_proc.IsConstructor();
        }

        public override void AddParameter(ElementScope par)
        {
            def_proc.AddParameter(par);
        }

        public override void ClearNames()
        {
            def_proc.ClearNames();
        }

        public override SymScope FindScopeByLocation(int line, int column, ref SymScope minScope, bool findMinScope)
        {
            return def_proc.FindScopeByLocation(line, column, ref minScope, findMinScope);
        }

        public override string GetDescriptionWithoutDoc()
        {
            string s = def_proc.GetDescriptionWithoutDoc();
            if (def_proc.topScope is TypeScope)
            {
                return TypeUtility.GetTopScopeName(def_proc.topScope) + s;
            }
            return s;
        }

        public override SymScope FindName(string name)
        {
            //SymScope sc = ht[name] as SymScope;
            /*SymScope sc = def_proc.FindNameOnlyInType(name);
            if (sc != null) return sc;
            if (top_mod_scope != null) 
                return top_mod_scope.FindName(name);
            return null;*/
            return def_proc.FindName(name);
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            //SymScope sc = ht[name] as SymScope;
            return def_proc.FindNameOnlyInType(name);
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            //SymScope sc = ht[name] as SymScope;
            return def_proc.FindNameOnlyInType(name);
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            return def_proc.GetNamesAsInObject();
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            return def_proc.GetNamesAsInObject(ev);
        }

        public override SymInfo[] GetNames()
        {
            List<SymInfo> names = new List<SymInfo>();
            names.AddRange(def_proc.GetNames());
            if (top_mod_scope != null)
                names.AddRange(top_mod_scope.GetNames());
            return names.ToArray();
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            SymScope sc = def_proc.FindNameInAnyOrder(name);
            if (sc != null) return sc;
            if (top_mod_scope != null) return top_mod_scope.FindNameInAnyOrder(name);
            return null;
        }

        public override int GetParametersCount()
        {
            return def_proc.GetParametersCount();
        }

        public override SymInfo[] GetNamesAsInBaseClass(ExpressionVisitor ev, bool is_static)
        {
            return def_proc.GetNamesAsInBaseClass(ev, is_static);
        }

        //		public override SymInfo[] GetNames(ExpressionVisitor ev)
        //		{
        //			List<SymInfo> names = new List<SymInfo>();
        //			names.AddRange(def_proc.GetNames(ev));
        //			if (top_mod_scope != null)
        //				names.AddRange(top_mod_scope.GetNames(ev));
        //			return names.ToArray();	
        //		}

        public override SymInfo[] GetNamesInAllTopScopes(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            List<SymInfo> names = new List<SymInfo>();
            //names.AddRange(def_proc.GetNamesInAllTopScopes(all_names,ev,is_static));
            names.AddRange(def_proc.GetNames());
            if (top_mod_scope != null)
                names.AddRange(top_mod_scope.GetNamesInAllTopScopes(all_names, ev, is_static));
            return names.ToArray();
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            return def_proc.FindOverloadNames(name);
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return def_proc.FindOverloadNamesOnlyInType(name);
        }

        public override bool IsEqual(SymScope ts)
        {
            return def_proc.IsEqual(ts);
        }

        public override void BuildDescription()
        {
            def_proc.BuildDescription();
            
            si.description = def_proc.Description;
        }

        public override string ToString()
        {
            return def_proc.ToString();
        }
    }

    public class IndexedPropertyType : TypeScope
    {
        public TypeScope propertyType;

        public IndexedPropertyType(TypeScope propertyType)
        {
            this.propertyType = propertyType;
        }
    }

    public class ProcType : TypeScope, IProcType
    {
        public ProcScope target;
        private CompiledScope parent;
        private ProcScope invokeMeth;

        public ProcType(ProcScope target)
        {
            this.target = target;
            this.si = new SymInfo(this.ToString(), SymbolKind.Delegate, this.ToString());
            this.parent = TypeTable.get_compiled_type(PascalABCCompiler.NetHelper.NetHelper.MulticastDelegateType);
            
        }

        public ProcType(ProcScope target, List<string> generic_params):this(target)
        {
            this.generic_params = generic_params;
        }

        IProcScope IProcType.Target
        {
            get
            {
                return target;
            }
        }

        public override bool IsDelegate
        {
            get
            {
                return true;
            }
        }

        public override SymbolKind ElemKind
        {
            get { return SymbolKind.Delegate; }
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.Delegate;
            }
        }

        public ProcScope InvokeMethod
        {
            get
            {
                if (invokeMeth == null)
                {
                    invokeMeth = new ProcScope("Invoke", target);
                    invokeMeth.declaringType = parent;
                    invokeMeth.parameters = target.parameters;
                    invokeMeth.return_type = target.return_type;
                    invokeMeth.is_virtual = true;
                    invokeMeth.Complete();
                }
                return invokeMeth;
            }
        }

        private ProcScope beginInvokeMethod;
        private ProcScope endInvokeMethod;

        public ProcScope BeginInvokeMethod
        {
            get
            {
                if (beginInvokeMethod == null)
                {
                    beginInvokeMethod = new ProcScope("BeginInvoke", target);
                    beginInvokeMethod.declaringType = parent;
                    beginInvokeMethod.parameters = new List<ElementScope>();
                    beginInvokeMethod.parameters.Add(new ElementScope(new SymInfo("callback",SymbolKind.Parameter,"callback"), TypeTable.get_compiled_type(typeof(AsyncCallback)),beginInvokeMethod));
                    beginInvokeMethod.parameters.Add(new ElementScope(new SymInfo("object", SymbolKind.Parameter, "object"), TypeTable.obj_type, beginInvokeMethod));
                    beginInvokeMethod.return_type = TypeTable.get_compiled_type(typeof(IAsyncResult));
                    beginInvokeMethod.is_virtual = true;
                    beginInvokeMethod.Complete();
                }
                return beginInvokeMethod;
            }
        }

        public ProcScope EndInvokeMethod
        {
            get
            {
                if (endInvokeMethod == null)
                {
                    endInvokeMethod = new ProcScope("EndInvoke", target);
                    endInvokeMethod.declaringType = parent;
                    endInvokeMethod.parameters = new List<ElementScope>();
                    endInvokeMethod.parameters.Add(new ElementScope(new SymInfo("result", SymbolKind.Parameter, "result"), TypeTable.get_compiled_type(typeof(IAsyncResult)), endInvokeMethod));
                   
                    //endInvokeMethod.return_type = TypeTable.get_compiled_type(typeof(IAsyncResult));
                    endInvokeMethod.is_virtual = true;
                    endInvokeMethod.Complete();
                }
                return endInvokeMethod;
            }
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            return this;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            List<SymScope> lst = new List<SymScope>();
            if (string.Compare(name, "Invoke", true) == 0)
                lst.Add(InvokeMethod);
            else if (string.Compare(name, "BeginInvoke", true) == 0)
                lst.Add(BeginInvokeMethod);
            else if (string.Compare(name, "EndInvoke", true) == 0)
                lst.Add(EndInvokeMethod);
            else
                lst.AddRange(parent.FindOverloadNames(name));
            return lst;
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            List<SymScope> lst = new List<SymScope>();
            if (string.Compare(name, "Invoke", true) == 0)
                lst.Add(InvokeMethod);
            else if (string.Compare(name, "BeginInvoke", true) == 0)
                lst.Add(BeginInvokeMethod);
            else if (string.Compare(name, "EndInvoke", true) == 0)
                lst.Add(EndInvokeMethod);
            else
                lst.AddRange(parent.FindOverloadNamesOnlyInType(name));
            return lst;
        }

        public override SymInfo[] GetNames()
        {
            List<SymInfo> lst = new List<SymInfo>();
            lst.Add(InvokeMethod.si);
            lst.Add(BeginInvokeMethod.si);
            lst.Add(EndInvokeMethod.si);
            lst.AddRange(parent.GetNames());
            return lst.ToArray();
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            return parent.GetNames(ev, keyword, called_in_base);
        }

        public override string GetDescription()
        {
            return this.ToString();
        }

        public override ProcScope GetConstructor()
        {
            return null;
        }

        public override List<ProcScope> GetConstructors(bool search_in_base)
        {
            return new List<ProcScope>(0);
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            List<SymInfo> lst = new List<SymInfo>();
            lst.Add(InvokeMethod.si);
            lst.Add(BeginInvokeMethod.si);
            lst.Add(EndInvokeMethod.si);
            lst.AddRange(parent.GetNamesAsInObject());
            return lst.ToArray();
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            List<SymInfo> lst = new List<SymInfo>();
            lst.Add(InvokeMethod.si);
            lst.Add(BeginInvokeMethod.si);
            lst.Add(EndInvokeMethod.si);
            lst.AddRange(parent.GetNamesAsInObject(ev));
            return lst.ToArray();
        }

        public override SymScope FindName(string name)
        {
            return topScope.FindName(name);
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            return parent.FindNameInAnyOrder(name);
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return parent.FindNameOnlyInType(name);
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            return parent.FindNameOnlyInThisType(name);
        }

        public override bool IsConvertable(TypeScope ts, bool strong = false)
        {
            if (IsEqual(ts))
                return true;
            if (ts is CompiledScope)
                return ts.IsConvertable(this, strong);
            if (ts is TemplateParameterScope || ts.IsGenericParameter)
                return true;
            return false;
        }

        public override bool IsEqual(SymScope ts)
        {
            if (ts is NullTypeScope)
                return true;
            if (ts is TypeSynonim)
                return this.IsEqual((ts as TypeSynonim).actType);
            if (ts is ProcType)
                return target.IsParamsEquals((ts as ProcType).target);
            if (ts is CompiledScope)
                return ts.IsEqual(this);
            return false;
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    //procedura-funcija-metod
    public class ProcScope : SymScope, IProcScope
    {
        public string name;
        public List<ElementScope> parameters;
        public TypeScope return_type;
        public ProcScope nextProc;//sled. peregruzhennaja procedura
        public bool is_constructor;
        public bool is_forward = false;
        public bool already_defined = false;//sush. li realizacija
        public ProcRealization procRealization;//ssylka na realizaciju 
        public List<string> template_parameters;
        public TypeScope declaringType;
        public bool is_extension = false;
        public List<string> generic_params;
        public List<string> generic_args;
        public ProcScope original_function;

        public ProcScope()
        {

        }

        public ProcScope(string name, SymScope topScope)
        {
            this.name = name;
            this.topScope = topScope;
            this.si = new SymInfo(name, SymbolKind.Method, name);
            //this.si.name = CodeCompletionController.CurrentParser.LanguageInformation.GetShortName(this);
            parameters = new List<ElementScope>();
            members = new List<SymScope>();
            //UnitDocCache.AddDescribeToComplete(this);
            if (topScope is TypeScope) declaringType = topScope as TypeScope;
        }

        public ProcScope(string name, SymScope topScope, bool is_constructor)
        {
            this.name = name;
            this.topScope = topScope;
            this.si = new SymInfo(name, SymbolKind.Method, name);
            //this.si.name = CodeCompletionController.CurrentParser.LanguageInformation.GetShortName(this);
            parameters = new List<ElementScope>();
            members = new List<SymScope>();
            this.is_constructor = is_constructor;
            //UnitDocCache.AddDescribeToComplete(this);
            if (topScope is TypeScope) declaringType = topScope as TypeScope;
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.Procedure;
            }
        }

        public virtual bool IsVirtual
        {
            get
            {
                return is_virtual;
            }
        }

        public virtual bool IsExtension
        {
            get { return is_extension; }
        }

        public virtual bool IsOverride
        {
            get
            {
                return is_override;
            }
        }

        public bool OfTypeInstance
        {
            get
            {
                return original_function != null || declaringType != null && declaringType.instances != null && declaringType.instances.Count > 0;
            }
        }

        public virtual bool IsStatic
        {
            get
            {
                return is_static;
            }
        }

        public virtual bool IsAbstract
        {
            get
            {
                return is_abstract;
            }
        }

        public virtual bool IsReintroduce
        {
            get
            {
                return is_reintroduce;
            }
        }

        ITypeScope IProcScope.DeclaringType
        {
            get
            {
                return declaringType;
            }
        }

        public virtual IElementScope[] Parameters
        {
            get
            {
                if (parameters != null)
                    return parameters.ToArray();
                return null;
            }
        }

        public virtual string[] TemplateParameters
        {
            get
            {
                if (template_parameters != null)
                    return template_parameters.ToArray();
                return null;
            }
        }

        public virtual IProcScope NextFunction
        {
            get
            {
                return nextProc;
            }
        }

        public virtual ITypeScope ReturnType
        {
            get
            {
                return return_type;
            }
        }

        public IProcRealizationScope Realization
        {
            get
            {
                return procRealization;
            }
        }

        public override void ClearNames()
        {
            members.Clear();
            //members
        }

        public override bool IsInScope(location loc, int line, int column)
        {
            bool res = base.IsInScope(loc, line, column);
            if (res)
                return res;
            if (procRealization != null && procRealization != this)
                return procRealization.IsInScope(loc, line, column);
            return false;
        }

        internal SymInfo GetExtensionCompletionInfo(TypeScope receiver, bool requireComplete = false)
        {
            var original = WithRefreshedDescription().si;
            if (!IsExtension || template_parameters == null || template_parameters.Count == 0 ||
                receiver == null ||
                !(parameters?.FirstOrDefault()?.sc is TypeScope pattern) ||
                !(CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport is
                    PascalABCCompiler.Parsers.BaseLanguageIntellisenseSupport formatter) ||
                documentation?.StartsWith("-", StringComparison.Ordinal) == true)
                return original;

            var candidates = new List<TypeScope> { receiver };
            // A bare generic receiver (Self: T) binds to the actual receiver itself.
            if (!IsCompletionTypeParameter(pattern))
            {
                for (var current = receiver.baseScope; current != null; current = current.baseScope)
                    candidates.Add(current);
                // Bind inherited interfaces using the receiver's type arguments, not the
                // arguments of the call which produced it (e.g. OrderBy or GroupBy).
                if (receiver is CompiledScope actual && actual.ctn.IsGenericType &&
                    pattern is CompiledScope expected && expected.ctn.IsGenericType && expected.ctn.IsInterface &&
                    actual.GetInstances().Count == actual.ctn.GetGenericArguments().Length)
                {
                    var definition = expected.ctn.GetGenericTypeDefinition();
                    foreach (var iface in actual.ctn.GetGenericTypeDefinition().GetInterfaces())
                        if (iface.IsGenericType && iface.GetGenericTypeDefinition() == definition)
                            candidates.Add(CompiledScope.get_type_instance(iface, actual.GetInstances()));
                }
                else
                {
                    var interfaces = receiver.GetAllImplementedInterfaces();
                    if (interfaces != null)
                        candidates.AddRange(interfaces);
                }
            }

            Dictionary<string, TypeScope> inferred = null;
            foreach (var candidate in candidates)
            {
                var bindings = new Dictionary<string, TypeScope>(StringComparer.OrdinalIgnoreCase);
                if (!MatchCompletionReceiver(pattern, candidate, bindings))
                    continue;
                if (!IsKnownCompletionType(candidate))
                    return original;
                if (inferred == null)
                    inferred = bindings;
                else if (inferred.Count != bindings.Count || inferred.Any(binding =>
                    !bindings.TryGetValue(binding.Key, out var type) ||
                    !MatchCompletionReceiver(binding.Value, type, null)))
                    return original;
            }
            if (inferred == null || inferred.Count == 0 || requireComplete && inferred.Count != template_parameters.Count)
                return original;

            var display = SubstituteCompletionSignature(this, inferred);
            var remainingParameters = template_parameters.Where(name => !inferred.ContainsKey(name)).ToList();
            display.template_parameters = remainingParameters.Count > 0 ? remainingParameters : null;
            string description = formatter.GetDescriptionForProcedure(display, spaceLambdaArrows: true);
            int docsStart = original.description?.IndexOf('\n') ?? -1;
            string docs = docsStart >= 0 ? original.description.Substring(docsStart + 1) : null;
            // Deferred XML documentation is attached to the original symbol.
            // Read it from the same cache for this independent completion item.
            var compiled = this as CompiledMethodScope;
            if (string.IsNullOrWhiteSpace(docs) && compiled != null)
                docs = AssemblyDocCache.GetDocumentation(compiled.mi);
            var completion = new SymInfo(original)
            {
                addit_name = formatter.GetShortName(display),
                description = description
            };
            if (!string.IsNullOrWhiteSpace(docs))
            {
                completion.description += "\n" + docs;
                completion.has_doc = true;
            }
            return completion;
        }

        private bool IsCompletionTypeParameter(TypeScope type) =>
            (type is TemplateParameterScope || type is UnknownScope || type.IsGenericParameter) &&
            template_parameters.Any(name => string.Equals(name, type.Name, StringComparison.OrdinalIgnoreCase));

        private bool MatchCompletionReceiver(TypeScope pattern, TypeScope actual, Dictionary<string, TypeScope> bindings)
        {
            pattern = (pattern as TypeSynonim)?.GetLeafActType() ?? pattern;
            actual = (actual as TypeSynonim)?.GetLeafActType() ?? actual;
            if (pattern == null || actual == null)
                return false;
            if (bindings != null && IsCompletionTypeParameter(pattern))
            {
                if (!IsKnownCompletionType(actual))
                    return true;
                if (bindings.TryGetValue(pattern.Name, out var previous))
                    return MatchCompletionReceiver(previous, actual, null);
                bindings.Add(pattern.Name, actual);
                return true;
            }
            if (pattern.IsArray || actual.IsArray)
                return pattern.IsArray && actual.IsArray && pattern.Rank == actual.Rank &&
                    MatchCompletionReceiver(pattern.GetElementType(), actual.GetElementType(), bindings);
            var patternArguments = pattern.GetInstances();
            var actualArguments = actual.GetInstances();
            if (patternArguments == null || patternArguments.Count == 0)
                return (actualArguments == null || actualArguments.Count == 0) && pattern.IsEqual(actual);
            return HaveSameGenericTypeDefinition(pattern, actual) &&
                actualArguments?.Count == patternArguments.Count &&
                patternArguments.Zip(actualArguments, (expected, found) =>
                    MatchCompletionReceiver(expected, found, bindings)).All(matches => matches);
        }

        private static bool IsKnownCompletionType(TypeScope type)
        {
            type = (type as TypeSynonim)?.GetLeafActType() ?? type;
            if (type == null || type is UnknownScope || type is TemplateParameterScope || type.IsGenericParameter)
                return false;
            if (type.IsArray)
                return IsKnownCompletionType(type.GetElementType());
            var arguments = type.GetInstances();
            // CompiledScope can use the CLR definition with separate Pascal type arguments.
            if (type is CompiledScope compiled && compiled.CompiledType.IsGenericTypeDefinition &&
                (arguments == null || arguments.Count != compiled.CompiledType.GetGenericArguments().Length))
                return false;
            return arguments?.All(IsKnownCompletionType) != false;
        }

        private ProcScope SubstituteCompletionSignature(ProcScope procedure, Dictionary<string, TypeScope> inferred, bool constructTypes = false)
        {
            var display = (ProcScope)procedure.CopyWithNewSymInfo();
            if (!(procedure.return_type is ProcType resultType && resultType.target == procedure))
                display.return_type = SubstituteCompletionType(procedure.return_type, inferred, constructTypes);
            display.parameters = procedure.parameters?.Select(parameter =>
            {
                var result = (ElementScope)parameter.CopyWithNewSymInfo();
                result.sc = SubstituteCompletionType(parameter.sc as TypeScope, inferred, constructTypes) ?? parameter.sc;
                return result;
            }).ToList();
            return display;
        }

        private TypeScope SubstituteCompletionType(TypeScope type, Dictionary<string, TypeScope> inferred, bool constructTypes = false)
        {
            if (type == null)
                return null;
            if (IsCompletionTypeParameter(type) && inferred.TryGetValue(type.Name, out var replacement))
                return replacement;
            if (type is ProcType procedure && procedure.target != this)
                return new ProcType(SubstituteCompletionSignature(procedure.target, inferred, constructTypes));
            // CLR arrays carry their type parameters in the element, not in GetInstances().
            if (type is CompiledScope compiled && compiled.ctn.IsArray && compiled.ctn.ContainsGenericParameters)
            {
                var element = SubstituteCompletionType(compiled.GetElementType(), inferred, constructTypes);
                return new ArrayScope(element, compiled.Rank > 1 ? new TypeScope[compiled.Rank] : null);
            }
            if (type is ArrayScope array)
            {
                var element = SubstituteCompletionType(type.GetElementType(), inferred, constructTypes);
                if (constructTypes)
                    return new ArrayScope(element, array.IsDynamic ? null : array.indexes);
                var display = (TypeScope)type.CopyWithNewSymInfo();
                display.elementType = element;
                return display;
            }
            var arguments = type.GetInstances();
            if (arguments == null || arguments.Count == 0)
                return type;
            var actual = arguments.Select(argument => SubstituteCompletionType(argument, inferred, constructTypes)).ToList();
            if (constructTypes && type.original_type != null && !arguments.SequenceEqual(actual))
                return type.original_type.GetInstance(actual, exact: true);
            var instance = (TypeScope)type.CopyWithNewSymInfo();
            instance.instances = actual;
            return instance;
        }

        // Pascal extensions such as PrintLines<T,T1>(Self: sequence of T; map: T->T1).
        internal bool HasSequenceMap
        {
            get
            {
                if (!IsExtension || this is CompiledMethodScope || template_parameters?.Count != 2 || parameters.Count != 2 ||
                    !(parameters[0].sc is CompiledScope source) || source.CompiledType != typeof(IEnumerable<>) ||
                    !(parameters[1].sc is CompiledScope map) || map.CompiledType != typeof(Func<,>))
                    return false;
                var args = map.GetInstances();
                return args.Count == 2 && source.GetInstances().FirstOrDefault()?.Name == template_parameters[0] &&
                    (return_type?.Name == template_parameters[0] ||
                     return_type is CompiledScope result && result.CompiledType == typeof(IEnumerable<>) &&
                     result.GetInstances().FirstOrDefault()?.Name == template_parameters[0]) &&
                    args[0].Name == template_parameters[0] && args[1].Name == template_parameters[1];
            }
        }

        internal bool HasInferredSignature { get; private set; }

        internal void SetSelectorResult(TypeScope result, TypeScope element = null)
        {
            if (!IsKnownCompletionType(result))
                return;
            // For ordering and extrema the selector determines the key, not the return type.
            if (original_function is CompiledMethodScope method && !method.IsLinqOrdering)
            {
                var item = method.IsLinqGroupBy ? GetGroupingType(element, result) : result;
                return_type = TypeTable.get_compiled_type(typeof(IEnumerable<>)).GetInstance(
                    new List<TypeScope> { item }, exact: true);
            }
            if (IsKnownCompletionType(element))
            {
                si = new SymInfo(si) { name = original_function.Name };
                parameters[1].sc = TypeTable.get_compiled_type(typeof(Func<,>)).GetInstance(
                    new List<TypeScope> { element, result }, exact: true);
                HasInferredSignature = true;
            }
        }

        internal ProcScope BindArrayReceiver(ArrayScope receiver)
        {
            // An exact overload can be selected using only the explicit arguments.
            // Infer T from Self: array of T, not from e.g. the size in Permutations(3).
            var method = original_function ?? this;
            if (receiver == null || !method.IsExtension || method is CompiledMethodScope ||
                method.template_parameters?.Count != 1 || !(method.parameters[0].sc is ArrayScope pattern))
                return this;

            var bindings = new Dictionary<string, TypeScope>(StringComparer.OrdinalIgnoreCase);
            if (!method.MatchCompletionReceiver(pattern, receiver, bindings) || bindings.Count != 1)
                return this;
            var bound = method.SubstituteCompletionSignature(method, bindings);
            bound.original_function = method;
            bound.template_parameters = null;
            bound.HasInferredSignature = true;
            return bound;
        }

        internal ProcScope GetHoverSignature()
        {
            if (original_function == null || HasInferredSignature)
                return this;

            // Cast and OfType take their only type argument from the result sequence.
            if (original_function is CompiledMethodScope method && method.mi.DeclaringType == typeof(Enumerable) &&
                (method.mi.Name == nameof(Enumerable.Cast) || method.mi.Name == nameof(Enumerable.OfType)) &&
                return_type?.GetInstances()?.FirstOrDefault() is TypeScope item && IsKnownCompletionType(item))
            {
                var signature = (ProcScope)MemberwiseClone();
                signature.si = new SymInfo(si) { name = method.mi.Name };
                signature.template_parameters = new List<string> { CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetSimpleDescription(item) };
                return signature;
            }
            return original_function;
        }

        // Reflection numbers the declaring type's and the method's parameters independently.
        // Type identity includes the owner, even when both parameters are named T.
        protected static TypeScope ResolveMethodType(Type type, TypeScope owner, Dictionary<Type, TypeScope> bindings)
        {
            TypeScope Resolve(Type part) => ResolveMethodType(part, owner, bindings);
            if (type.IsByRef) return Resolve(type.GetElementType());
            if (type.IsGenericParameter)
            {
                if (type.DeclaringMethod != null)
                {
                    if (bindings != null && bindings.TryGetValue(type, out var bound)) return bound;
                }
                else if (owner?.GetInstances() is List<TypeScope> args && type.GenericParameterPosition < args.Count)
                    return args[type.GenericParameterPosition];
            }
            if (type.IsArray)
                return new ArrayScope(Resolve(type.GetElementType()), type.GetArrayRank() > 1 ? new TypeScope[type.GetArrayRank()] : null);
            if (type.IsGenericType && type.ContainsGenericParameters)
                return CompiledScope.get_type_instance(type.GetGenericTypeDefinition(),
                    type.GetGenericArguments().Select(Resolve).ToList());
            return TypeTable.get_compiled_type(type);
        }

        internal static ProcScope BindReflectionCall(CompiledMethodScope method, List<TypeScope> arguments,
            bool explicitTypes, Func<int, TypeScope, TypeScope> selector = null)
        {
            var info = method.mi;
            var typeParameters = info.GetGenericArguments();
            var bindings = new Dictionary<Type, TypeScope>();
            TypeScope Resolve(Type type) => ResolveMethodType(type, method.declaringType, bindings);

            void Infer(Type formal, TypeScope actual)
            {
                if (actual == null || actual is UnknownScope) return;
                if (formal.IsByRef) formal = formal.GetElementType();
                if (formal.IsGenericParameter && formal.DeclaringMethod != null && IsKnownCompletionType(actual))
                    bindings[formal] = actual;
                else if (formal.IsArray && actual.IsArray && formal.GetArrayRank() == actual.Rank)
                    Infer(formal.GetElementType(), actual.GetElementType());
                else if (formal.IsGenericType && actual is CompiledScope compiled && compiled.ctn.IsGenericType &&
                    formal.GetGenericTypeDefinition() == compiled.ctn.GetGenericTypeDefinition())
                {
                    var parts = formal.GetGenericArguments();
                    var values = actual.GetInstances();
                    if (values.Count == parts.Length)
                        for (int i = 0; i < parts.Length; i++) Infer(parts[i], values[i]);
                }
            }

            var parameters = info.GetParameters();
            if (explicitTypes)
            {
                if (arguments.Count != typeParameters.Length) return method;
                for (int i = 0; i < arguments.Count; i++) bindings[typeParameters[i]] = arguments[i];
            }
            else
                for (int i = 0; i < parameters.Length && i < arguments.Count; i++)
                {
                    var formal = parameters[i].ParameterType;
                    if (arguments[i] is ProcType lambda && formal.BaseType == typeof(MulticastDelegate))
                    {
                        var invoke = formal.GetMethod("Invoke");
                        var inputs = invoke.GetParameters();
                        var result = selector != null && inputs.Length == 1
                            ? selector(i, Resolve(inputs[0].ParameterType)) ?? lambda.target.return_type : lambda.target.return_type;
                        Infer(invoke.ReturnType, result);
                    }
                    else Infer(formal, arguments[i]);
                }

            var call = new ProcScope(info.Name, method.declaringType)
            {
                original_function = method, is_static = method.IsStatic, is_virtual = method.IsVirtual,
                HasInferredSignature = typeParameters.All(bindings.ContainsKey),
                return_type = info.ReturnType == typeof(void) ? null : Resolve(info.ReturnType)
            };
            for (int i = 0; i < parameters.Length; i++)
            {
                var parameter = (ElementScope)method.parameters[i].CopyWithNewSymInfo();
                parameter.sc = Resolve(parameters[i].ParameterType);
                call.AddParameter(parameter);
            }
            return call;
        }

        private ProcScope BindPascalCall(List<TypeScope> arguments, bool explicitTypes)
        {
            if (this is CompiledMethodScope || IsExtension || template_parameters == null ||
                template_parameters.Count == 0 || arguments.Count == 0)
                return null;

            var bindings = new Dictionary<string, TypeScope>(StringComparer.OrdinalIgnoreCase);
            if (explicitTypes)
            {
                if (arguments.Count != template_parameters.Count) return null;
                for (int i = 0; i < arguments.Count; i++)
                    bindings[template_parameters[i]] = arguments[i];
            }
            else
            {
                // Value arguments follow the parameter list, not the type parameter list.
                if (arguments.Count != parameters.Count) return null;
                for (int i = 0; i < arguments.Count; i++)
                {
                    if (parameters[i].param_kind == parametr_kind.params_parametr ||
                        !(parameters[i].sc is TypeScope formal) ||
                        !MatchCompletionReceiver(formal, arguments[i], bindings))
                        return null;
                }
            }
            if (bindings.Count != template_parameters.Count || !bindings.Values.All(IsKnownCompletionType))
                return null;
            var bound = SubstituteCompletionSignature(this, bindings, constructTypes: true);
            bound.original_function = this;
            bound.template_parameters = null;
            bound.HasInferredSignature = true;
            return bound;
        }

        public ProcScope GetInstance(List<TypeScope> gen_args) => GetInstance(gen_args, explicitTypes: false);

        internal ProcScope GetInstance(List<TypeScope> gen_args, bool explicitTypes)
        {
            if (HasInferredSignature && !IsExtension) return this;
            if (this is CompiledMethodScope clr && !clr.IsExtension && clr.mi.IsGenericMethodDefinition)
                return BindReflectionCall(clr, gen_args, explicitTypes);
            var pascalCall = BindPascalCall(gen_args, explicitTypes);
            if (pascalCall != null) return pascalCall;
            // Pascal extension f<T,U>(self: sequence of T; value: U): U.
            if (IsExtension && !(this is CompiledMethodScope) && this.template_parameters?.Count == 2 &&
                parameters.Count == 2 && gen_args.Count == 2 &&
                parameters[0].sc is CompiledScope source && source.CompiledType == typeof(IEnumerable<>) &&
                source.GetInstances().FirstOrDefault()?.Name == this.template_parameters[0] &&
                parameters[1].sc?.Name == this.template_parameters[1] && return_type?.Name == this.template_parameters[1] &&
                gen_args.All(IsKnownCompletionType))
            {
                var bound = SubstituteCompletionSignature(this, new Dictionary<string, TypeScope>(StringComparer.OrdinalIgnoreCase)
                {
                    [this.template_parameters[0]] = gen_args[0],
                    [this.template_parameters[1]] = gen_args[1]
                });
                bound.original_function = this;
                bound.template_parameters = null;
                bound.HasInferredSignature = true;
                return bound;
            }

            if (gen_args.Count == 2 && gen_args[1] is ProcType map && HasSequenceMap && IsKnownCompletionType(gen_args[0]))
            {
                // Bind the entire element, including all tuple fields, to T.
                var bindings = new Dictionary<string, TypeScope>(StringComparer.OrdinalIgnoreCase)
                {
                    [this.template_parameters[0]] = gen_args[0]
                };
                if (IsKnownCompletionType(map.target.return_type))
                    bindings[this.template_parameters[1]] = map.target.return_type;
                var mapped = SubstituteCompletionSignature(this, bindings);
                mapped.original_function = this;
                mapped.template_parameters = null;
                return mapped;
            }

            // Select returns IEnumerable<TResult>. Substituting by position alone
            // binds its only type argument to TSource instead of the lambda result.
            TypeScope projection = null;
            if (this is CompiledMethodScope select && select.IsLinqSelect && gen_args.Count == 2 &&
                gen_args[1] is ProcType lambda)
                projection = lambda.target.return_type;

            if (this is CompiledMethodScope compiled && compiled.IsLinqGroupBy &&
                gen_args.Count == 2 && gen_args[0] != null && gen_args[1] is ProcType selector)
                return InstantiateGroupBy(gen_args[0], selector.target.return_type);

            List<string> template_parameters = this.template_parameters;
            bool ownerArguments = false;
            if ((this.template_parameters == null || this.template_parameters.Count == 0))
            {
                if (this.topScope is TypeScope)
                {
                    TypeScope ts = this.topScope as TypeScope;
                    if (ts.instances != null && ts.instances.Count > 0 && gen_args.Count > 0)
                    {
                        ownerArguments = true;
                        // Inference must not modify the constructed type's arguments.
                        gen_args = new List<TypeScope>(ts.instances);
                        template_parameters = new List<string>(ts.TemplateArguments);
                    }

                }
                if (!ownerArguments)
                    return this;
            }

            ProcScope instance = new ProcScope(this.name, this.topScope, this.is_constructor);
            instance.is_extension = this.is_extension;
            instance.original_function = this;
            instance.loc = this.loc;
            instance.body_loc = this.body_loc;
            instance.parameters = new List<ElementScope>(this.parameters.Count);
            // Check the whole params list before GetInstance reduces it to one argument.
            bool inferredParams = this.template_parameters?.Count == 1 && parameters.Count == 1 &&
                parameters[0].param_kind == parametr_kind.params_parametr && parameters[0].sc is ArrayScope array &&
                IsCompletionTypeParameter(array.GetElementType()) && gen_args.Count > 0 &&
                IsKnownCompletionType(gen_args[0]) && !gen_args[0].IsArray &&
                gen_args.All(type => type != null && gen_args[0].IsEqual(type));
            int i = 0;
            foreach (ElementScope parameter in this.parameters)
            {
                i++;
                if (parameter.sc is UnknownScope || (parameter.sc is TypeScope) && (parameter.sc as TypeScope).IsGenericParameter)
                {
                    int ind = template_parameters.IndexOf((parameter.sc as TypeScope).Name);
                    ElementScope inst_param = null;
                    if (gen_args.Count > ind && ind != -1)
                        inst_param = new ElementScope(new SymInfo(parameter.si.name, parameter.si.kind, parameter.si.description), gen_args[ind], parameter.topScope);
                    else
                        inst_param = new ElementScope(new SymInfo(parameter.si.name, parameter.si.kind, parameter.si.description), parameter.sc, parameter.topScope);
                    instance.parameters.Add(inst_param);
                }
                else
                {
                    ElementScope inst_param = null;
                    if ((parameter.sc as TypeScope).IsGeneric)
                        inst_param = new ElementScope(new SymInfo(parameter.si.name, parameter.si.kind, parameter.si.description), (parameter.sc as TypeScope).GetInstance(gen_args), parameter.topScope);
                    else if (!ownerArguments && parameter.param_kind == parametr_kind.params_parametr && (parameter.sc as TypeScope).IsArray && (parameter.sc as TypeScope).GetElementType().IsGenericParameter && i - 1 < gen_args.Count && gen_args[i - 1].IsArray)
                    {
                        gen_args[i - 1] = gen_args[i - 1].GetElementType();
                        inst_param = new ElementScope(new SymInfo(parameter.si.name, parameter.si.kind, parameter.si.description), (parameter.sc as TypeScope).GetInstance(gen_args), parameter.topScope);
                    }
                    else if ((parameter.sc as TypeScope).GetElementType() != null && (parameter.sc as TypeScope).GetElementType().IsGenericParameter)
                        inst_param = new ElementScope(new SymInfo(parameter.si.name, parameter.si.kind, parameter.si.description), (parameter.sc as TypeScope).GetInstance(gen_args), parameter.topScope);
                    else
                        inst_param = new ElementScope(new SymInfo(parameter.si.name, parameter.si.kind, parameter.si.description), parameter.sc, parameter.topScope);
                    instance.parameters.Add(inst_param);
                }
                if (ownerArguments)
                    instance.parameters[instance.parameters.Count - 1].param_kind = parameter.param_kind;
                if (!ownerArguments && parameter.param_kind == parametr_kind.params_parametr && i < gen_args.Count)
                    gen_args.RemoveRange(i, gen_args.Count - i);
            }
            instance.si = inferredParams ? new SymInfo(si) { name = Name } : si;
            if (inferredParams)
            {
                instance.parameters[0].param_kind = parametr_kind.params_parametr;
                instance.HasInferredSignature = true;
            }
            if (this.return_type != null)
            {
                bool exact = true;
                if (template_parameters != null && template_parameters.Count > 0)
                {
                    foreach (ElementScope parameter in this.parameters)
                    {
                        TypeScope ts = parameter.sc as TypeScope;
                        if (ts.IsGeneric && !ts.IsGenericParameter)
                        {
                            foreach (TypeScope inst_ts in ts.instances)
                            {
                                if (this.template_parameters != null && this.template_parameters.Contains(inst_ts.name))
                                {
                                    exact = false;
                                    if (ts.IsDelegate)
                                    {
                                        for (int j = 0; j < gen_args.Count; j++)
                                        {
                                            TypeScope gen_ts = gen_args[j];
                                            if (gen_ts is ProcType)
                                            {
                                                gen_args[j] = (gen_ts as ProcType).InvokeMethod.return_type;
                                            }
                                        }
                                    }
                                    /*for (int j = 0; j < gen_args.Count; j++)
                                    {
                                        TypeScope gen_ts = gen_args[j];
                                        if (gen_ts.IsGeneric && gen_ts.original_type != null)
                                        {
                                            int ind = gen_ts.original_type.generic_params.IndexOf(inst_ts.name);
                                            if (ind != -1)
                                            {
                                                gen_args[j] = gen_ts.instances[ind];
                                            }
                                        }
                                    }*/
                                    break;
                                }
                            }
                        }
                        else if (ts.GetElementType() != null && ts.GetElementType().IsGeneric)
                        {
                            foreach (TypeScope inst_ts in ts.GetElementType().instances)
                            {
                                if (this.template_parameters.Contains(inst_ts.name))
                                {
                                    exact = false;
                                    if (ts.IsDelegate)
                                    {
                                        for (int j = 0; j < gen_args.Count; j++)
                                        {
                                            TypeScope gen_ts = gen_args[j];
                                            if (gen_ts is ProcType)
                                            {
                                                gen_args[j] = (gen_ts as ProcType).InvokeMethod.return_type;
                                            }
                                        }
                                    }
                                    break;
                                }
                            }
                        }
                        /*else if (ts.GetElementType() != null && ts.GetElementType().IsGenericParameter)
                        {
                            if (this.template_parameters.Contains(ts.GetElementType().name))
                            {
                                exact = false;
                            }
                        }*/
                    }
                }
                if (this is CompiledMethodScope extension && IsExtension && gen_args.Count > 0 &&
                    extension.mi.ReturnType.IsGenericParameter &&
                    extension.mi.GetParameters().FirstOrDefault()?.ParameterType is Type receiver &&
                    receiver.IsGenericType && receiver.GetGenericTypeDefinition() == typeof(IEnumerable<>) &&
                    receiver.GetGenericArguments()[0] == extension.mi.ReturnType)
                    instance.return_type = gen_args[0];
                else
                    instance.return_type = this.return_type.GetInstance(gen_args, exact);
                if (projection != null)
                    instance.SetSelectorResult(projection);
            }

            return instance;
        }

        private static TypeScope GetGroupingType(TypeScope element, TypeScope key)
        {
            var grouping = TypeTable.get_compiled_type(typeof(IGrouping<,>)).GetInstance(
                new List<TypeScope> { key, element }, exact: true);
            grouping.elementType = element;
            return grouping;
        }

        private ProcScope InstantiateGroupBy(TypeScope element, TypeScope key)
        {
            key = key ?? TypeTable.obj_type;
            var source = TypeTable.get_compiled_type(typeof(IEnumerable<>)).GetInstance(
                new List<TypeScope> { element }, exact: true);
            var selector = TypeTable.get_compiled_type(typeof(Func<,>)).GetInstance(
                new List<TypeScope> { element, key }, exact: true);
            var grouping = GetGroupingType(element, key);
            return new ProcScope(name, topScope, is_constructor)
            {
                is_extension = is_extension,
                original_function = this,
                loc = loc,
                body_loc = body_loc,
                si = si,
                parameters = new List<ElementScope>
                {
                    new ElementScope(new SymInfo(parameters[0].si), source, parameters[0].topScope),
                    new ElementScope(new SymInfo(parameters[1].si), selector, parameters[1].topScope)
                },
                return_type = TypeTable.get_compiled_type(typeof(IEnumerable<>)).GetInstance(
                    new List<TypeScope> { grouping }, exact: true)
            };
        }

        public virtual int GetParametersCount()
        {
            if (parameters == null) return 0;
            return parameters.Count;
        }

        public virtual bool IsConstructor()
        {
            return is_constructor;
        }

        //zavershenie opisanija, vyzyvaetsja kogda parametry razobrany
        public void Complete()
        {
            if (documentation != null && documentation.Length > 0 && documentation[0] == '-') return;
            this.si.description = this.ToString();
            this.si.addit_name = CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetShortName(this);
            if (documentation != null) this.si.description += "\n" + this.documentation;
        }

        public override void BuildDescription()
        {
            if (documentation != null && documentation.Length > 0 && documentation[0] == '-') return;
            si.description = ToString();
            si.addit_name = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetShortName(this);
        }

        public void AddTemplateParameter(string name)
        {
            if (template_parameters == null) template_parameters = new List<string>();
            template_parameters.Add(name);
        }

        public override void AddName(string name, SymScope sc)
        {
            //ht[name] = sc;
            sc.si.name = name;
            members.Add(sc);
        }

        public virtual void AddParameter(ElementScope par)
        {
            parameters.Add(par);
        }

        public bool IsGeneric()
        {
            return template_parameters != null && template_parameters.Count > 0;
        }

        public override SymScope FindName(string name)
        {
            //SymScope sc = ht[name] as SymScope;
            SymScope sc = internal_find(name, true);
            if (sc != null) return sc;
            if (topScope != null) sc = topScope.FindName(name);
            if (sc != null) return sc;
            if (procRealization != null && procRealization.top_mod_scope != null)
                return procRealization.top_mod_scope.FindName(name);
            return null;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            List<SymScope> names = internal_find_overloads(name, true);
            if (topScope != null)
                names.AddRange(topScope.FindOverloadNames(name));
            if (procRealization != null && procRealization.top_mod_scope != null)
                names.AddRange(procRealization.top_mod_scope.FindOverloadNames(name));
            return names;
        }

        public override SymInfo[] GetNames()
        {
            List<SymInfo> lst = new List<SymInfo>();
            /*foreach (string s in ht.Keys)
            {
                SymScope sc = ht[s] as SymScope;
                lst.Add(sc.si);
            }*/
            foreach (SymScope ss in members)
                if (ss != this && !IsHiddenName(ss.si.name))
                {
                    if (ss.loc != null && loc != null)
                    {
                        if (string.Compare(ss.loc.file_name, loc.file_name, true) == 0)
                        {
                            if (IsAfterDefinition(ss.loc.begin_line_num, ss.loc.begin_column_num))
                            {
                                lst.Add(ss.WithRefreshedDescription().si);
                            }
                        }
                        else lst.Add(ss.WithRefreshedDescription().si);
                    }
                    else
                        lst.Add(ss.WithRefreshedDescription().si);
                    if (!ss.si.has_doc)
                        UnitDocCache.AddDescribeToComplete(ss);
                }
            lst.AddRange(this.topScope.GetNames());
            //if (proc_realization != null) lst.AddRange(proc_realization.top_mod_scope.GetNames());
            return lst.ToArray();
        }

        public override SymInfo[] GetNamesInAllTopScopes(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            List<SymInfo> lst = new List<SymInfo>();
            foreach (SymScope ss in members)
                if (ss != this && !IsHiddenName(ss.si.name))
                {
                    if (ss.loc != null && loc != null)
                    {
                        if (string.Compare(ss.loc.file_name, loc.file_name, true) == 0)
                        {
                            if (IsAfterDefinition(ss.loc.begin_line_num, ss.loc.begin_column_num))
                            {
                                lst.Add(ss.WithRefreshedDescription().si);
                            }
                        }
                        else lst.Add(ss.WithRefreshedDescription().si);
                    }
                    else
                        lst.Add(ss.WithRefreshedDescription().si);
                    if (!ss.si.has_doc)
                        UnitDocCache.AddDescribeToComplete(ss);
                }
            if (topScope != null)
                lst.AddRange(topScope.GetNamesInAllTopScopes(all_names, ev, this.is_static));
            if (procRealization != null)
                lst.AddRange(procRealization.GetNamesInAllTopScopes(all_names, ev, this.is_static));
            //if (proc_realization != null && proc_realization.top_mod_scope != null) lst.AddRange(proc_realization.top_mod_scope.GetNamesInAllTopScopes(all_names,ev,is_static));
            return lst.ToArray();
        }

        public virtual bool IsParamsEquals(ProcScope ps)
        {
            try
            {
                if (ps is CompiledMethodScope)
                {
                    return (ps as CompiledMethodScope).IsParamsEquals(this);
                }
                else if (ps is CompiledConstructorScope)
                {
                    return (ps as CompiledConstructorScope).IsParamsEquals(this);
                }
                else
                {
                    if (this.parameters == null || this.parameters.Count == 0)
                        if (ps.parameters == null || ps.parameters.Count == 0)
                        {
                            if (this.return_type == null)
                            {
                                if (ps.return_type == null)
                                    return true;
                                else
                                    return false;
                            }
                            else
                                return this.return_type.IsEqual(ps.return_type);
                        }
                        else
                            return false;
                    if (this.parameters.Count != ps.parameters.Count)
                        return false;
                    for (int i = 0; i < this.parameters.Count; i++)
                    {
                        if (this.parameters[i].param_kind != ps.parameters[i].param_kind)
                            return false;
                        if (!this.parameters[i].sc.IsEqual(ps.parameters[i].sc))
                            if (this.parameters[i].sc is UnknownScope)
                                return true;
                            else
                                return false;
                    }
                    if (this.return_type == null)
                        if (ps.return_type != null)
                            return false;
                        else
                            return true;
                    return this.return_type.IsEqual(ps.return_type);
                }
            }
            catch
            {
                return false;
            }
        }

        private bool equal_parameters_and_result(ProcScope ps)
        {
            if (this.parameters == null)
            {
                if (ps.parameters != null)
                    return false;
                else
                    if (this.return_type == null)
                    {
                        if (ps.return_type == null)
                            return true;
                        else
                            return false;
                    }
                return this.return_type.IsEqual(ps.return_type);
            }
            else
                if (ps.parameters == null)
                    return false;
            if (ps.parameters.Count != this.parameters.Count)
                return false;
            for (int i = 0; i < this.parameters.Count; i++)
            {
                if (!this.parameters[i].sc.IsEqual(ps.parameters[i].sc))
                    return false;
                if (this.parameters[i].param_kind != ps.parameters[i].param_kind)
                    return false;
            }

            if (this.return_type == null)
            {
                if (ps.return_type == null)
                    return true;
                else
                    return false;
            }
            return this.return_type.IsEqual(ps.return_type);
        }

        public override bool IsEqual(SymScope ts)
        {
            ProcScope ps = ts as ProcScope;
            if (ps == null) return false;
            if (ps is ProcRealization) ps = (ps as ProcRealization).def_proc;
            if (this == ps) return true;
            if (ps.nextProc != null) return IsEqual(ps.nextProc);
            if (this.nextProc != null) return this.nextProc.IsEqual(ts);
            return false;
        }

        private string simp_descr;

        public override string GetDescriptionWithoutDoc()
        {
            if (simp_descr == null) ToString();
            return simp_descr;
        }

        public override string ToString()
        {
            simp_descr = CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetSimpleDescription(this);
            return CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    //perechislenie
    public class EnumScope : TypeScope, IEnumScope
    {
        private List<string> enum_consts = new List<string>();//konstanty perechislenija

        public EnumScope(SymbolKind kind, SymScope topScope, SymScope baseScope)
            : base(kind, topScope, baseScope)
        {

        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.Enum;
            }
        }

        public string[] EnumConsts
        {
            get
            {
                return enum_consts.ToArray();
            }
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            return this;
        }

        public void AddEnumConstant(string name)
        {
            enum_consts.Add(name);
        }

        public override bool IsConvertable(TypeScope ts, bool strong = false)
        {
            if (IsEqual(ts))
                return true;
            return false;
        }

        public override bool IsEqual(SymScope ts)
        {
            EnumScope es = ts as EnumScope;
            if (es == null) return false;
            if (enum_consts.Count != es.enum_consts.Count) return false;
            for (int i = 0; i < es.enum_consts.Count; i++)
                if (string.Compare(enum_consts[i], this.enum_consts[i], true) != 0) return false;
            return true;
        }

        public override SymScope FindName(string name)
        {
            if (topScope != null) return topScope.FindName(name);
            return null;
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            if (topScope != null) return topScope.FindNameInAnyOrder(name);
            return null;
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            return base.GetNames(ev, keyword, true);
        }

        public override ProcScope GetConstructor()
        {
            return null;
        }

        public override List<ProcScope> GetConstructors(bool search_in_base)
        {
            return new List<ProcScope>(0);
        }

        public override string GetDescription()
        {
            return this.ToString();
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    //mnozhestvo
    public class SetScope : TypeScope, ISetScope
    {

        public SetScope(TypeScope elementType)
        {
            this.elementType = elementType;
            this.si = new SymInfo(this.ToString(), SymbolKind.Type, this.ToString());
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.Set;
            }
        }

        public override string GetDescription()
        {
            return this.ToString();
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            return this;
        }

        public override SymInfo[] GetNames()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return null;
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            return null;
        }

        public override ProcScope GetConstructor()
        {
            return null;
        }

        public override List<ProcScope> GetConstructors(bool search_in_base)
        {
            return new List<ProcScope>(0);
        }
        //		public override SymInfo[] GetNames(ExpressionVisitor ev)
        //		{
        //			//SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
        //			return new SymInfo[0];
        //		}

        public override SymInfo[] GetNamesAsInObject()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return new SymInfo[0];
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return new SymInfo[0];
        }

        public override SymScope FindName(string name)
        {
            if (topScope != null) return topScope.FindName(name);
            return null;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            List<SymScope> names = new List<SymScope>();
            if (topScope != null)
                names.AddRange(topScope.FindOverloadNames(name));
            return names;
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            if (topScope != null) return topScope.FindNameInAnyOrder(name);
            return null;
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return null;
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return new List<SymScope>(0);
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            return null;
        }

        public override bool IsConvertable(TypeScope ts, bool strong = false)
        {
            if (IsEqual(ts) || ts is TemplateParameterScope || ts.IsGenericParameter)
                return true;
            return false;
        }

        public override bool IsEqual(SymScope ts)
        {
            if (ts is SetScope)
                return elementType.IsEqual((ts as SetScope).elementType);
            return false;
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    //file [of type]
    public class FileScope : TypeScope, IFileScope
    {

        public FileScope(TypeScope elementType, SymScope topScope)
        {
            this.topScope = topScope;
            if (topScope != null)
            {
                if (elementType != null)
                    this.baseScope = topScope.FindName("TypedFile") as TypeScope;
                else
                    this.baseScope = topScope.FindName("BinaryFile") as TypeScope;
            }
            this.elementType = elementType;
            this.si = new SymInfo(this.ToString(), SymbolKind.Type, this.ToString());
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.File;
            }
        }

        public override string GetDescription()
        {
            return this.ToString();
        }

        public override SymInfo[] GetNames()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            if (this.baseScope != null)
                return this.baseScope.GetNames();
            return null;
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            if (this.baseScope != null)
                return this.baseScope.GetNames(ev, keyword, called_in_base);
            return null;
        }

        public override List<ProcScope> GetConstructors(bool search_in_base)
        {
            return new List<ProcScope>(0);
        }

        public override ProcScope GetConstructor()
        {
            return null;
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            if (this.baseScope != null)
                return this.baseScope.GetNamesAsInObject();
            return new SymInfo[0];
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            if (this.baseScope != null)
                return this.baseScope.GetNamesAsInObject(ev);
            return new SymInfo[0];
        }
        public override SymScope FindName(string name)
        {
            if (this.baseScope != null)
                return this.baseScope.FindName(name);
            return null;
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            if (this.baseScope != null)
                return this.baseScope.FindNameOnlyInType(name);
            return null;
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            if (this.baseScope != null)
                return this.baseScope.FindNameOnlyInThisType(name);
            return null;
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            if (this.baseScope != null)
                return this.baseScope.FindNameInAnyOrder(name);
            return null;
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            return new FileScope(gen_args[0], this.topScope);
        }

        public override bool IsConvertable(TypeScope ts, bool strong = false)
        {
            if (ts is FileScope)
            {
                if ((ts as FileScope).elementType == null && elementType == null)
                    return true;
                if ((ts as FileScope).elementType != null && elementType != null)
                    return elementType.IsEqual((ts as FileScope).elementType);
                return false;
            }
            else if (ts is TypeSynonim)
                return this.IsConvertable((ts as TypeSynonim).actType);
            return false;
        }

        public override bool IsEqual(SymScope ts)
        {
            if (ts is FileScope)
            {
                if ((ts as FileScope).elementType == null && elementType == null) return true;
                if ((ts as FileScope).elementType != null && elementType != null)
                    return elementType.IsEqual((ts as FileScope).elementType);
                return false;
            }
            return false;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            if (this.baseScope != null)
                return baseScope.FindOverloadNames(name);
            return null;
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            if (this.baseScope != null)
                return baseScope.FindOverloadNamesOnlyInType(name);
            return null;
        }

        public override SymInfo[] GetNamesAsInBaseClass(ExpressionVisitor ev, bool is_static)
        {
            if (this.baseScope != null)
                return baseScope.GetNamesAsInBaseClass(ev, is_static);
            return null;
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    public class TemplateParameterScope : TypeScope, ITemplateParameterScope
    {
        private SymScope declScope;
        private readonly string constraints;

        public TemplateParameterScope(string name, TypeScope baseType, SymScope declScope, string constraints = null)
            : base(SymbolKind.Type, null, baseType)
        {
            this.declScope = declScope;
            this.constraints = constraints;
            this.topScope = declScope;
            this.name = name;
            BuildDescription();
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            if (gen_args.Count > 0)
                return gen_args[0];
            return this;
        }

        public override bool IsGenericParameter
        {
            get
            {
                return true;
            }
        }

        public override void BuildDescription()
        {
            string owner = declScope.si.name ?? "";
            var parameters = declScope is ProcScope procedure ? procedure.TemplateParameters :
                (declScope as TypeScope)?.TemplateArguments;
            if (parameters != null && parameters.Length != 0)
            {
                int genericSuffix = owner.IndexOfAny(new[] { '<', '`' });
                if (genericSuffix >= 0) owner = owner.Substring(0, genericSuffix);
                owner += "<" + string.Join(", ", parameters) + ">";
            }
            const string resourceKey = "CODE_COMPLETION_TYPE_PARAMETER_IN";
            string format = PascalABCCompiler.StringResources.Get(resourceKey);
            if (format == resourceKey)
                format = CodeCompletionController.currentLanguageISO == "ru" ? "{0} в {1}" : "{0} in {1}";
            si.description = string.Format(format, name, owner);
            if (!string.IsNullOrEmpty(constraints))
                si.description += " where " + name + ": " + constraints;
        }
    }

    //sinonim type myreal = real;
    public class TypeSynonim : TypeScope, ITypeSynonimScope
    {
        public TypeScope actType;
        internal location GenericTargetNameLocation;

        internal TemplateParameterScope FindAliasParameter(string name)
        {
            return base.FindNameOnlyInThisType(name) as TemplateParameterScope;
        }

        public TypeSynonim(SymInfo si, SymScope actType, List<string> generic_params)
            : base(SymbolKind.Type, null, null)
        {
            this.actType = actType as TypeScope;
            this.si = si;
            this.generic_params = generic_params;
            if (actType.si != null && actType.si.description != null)
                BuildDescription();
            //this.si.describe = "type "+this.si.name + " = "+actType.si.name;
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.TypeSynonim;
            }
        }

        public ITypeScope ActType
        {
            get
            {
                return actType;
            }
        }

        public TypeScope GetLeafActType(int level=0)
        {
            if (actType is TypeSynonim && level < 10)
                return (actType as TypeSynonim).GetLeafActType(level+1);
            return actType;
        }

        public override SymInfo[] GetNames()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return actType.GetNames();
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            return actType.GetNames(ev, keyword, called_in_base);
        }

        public override TypeScope GetElementType()
        {
            return actType.GetElementType();
        }

        public override SymInfo[] GetNamesAsInBaseClass(ExpressionVisitor ev, bool is_static)
        {
            return actType.GetNamesAsInBaseClass(ev, is_static);
        }

        public override SymScope FindName(string name)
        {
            if (FindAliasParameter(name) is TemplateParameterScope parameter)
                return parameter;
            SymScope ss = actType.FindName(name);
            if (ss != null) return ss;
            if (topScope != null) return topScope.FindName(name);
            return null;
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            SymScope ss = actType.FindNameInAnyOrder(name);
            if (ss != null) return ss;
            if (topScope != null) return topScope.FindNameInAnyOrder(name);
            return null;
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            return actType.FindNameOnlyInThisType(name);
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            return actType.GetNamesAsInObject();
        }

        public override List<TypeScope> GetAllImplementedInterfaces()
        {
            return actType.GetAllImplementedInterfaces();
        }

        public override TypeScope[] GetIndexers()
        {
            return actType.GetIndexers();
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            TypeScope original_type = actType;
            if (actType.original_type != null)
                original_type = actType.original_type;
            TypeScope ts = original_type.GetInstance(gen_args, exact);
            ts.aliased = true;
            return ts;
        }

        public override ITypeScope ElementType
        {
            get
            {
                return actType.ElementType;
            }
        }

        public override bool IsDelegate
        {
            get
            {
                return actType.IsDelegate;
            }
        }

        public override void AddIndexer(TypeScope ts, bool is_static)
        {
            actType.AddIndexer(ts, is_static);
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return actType.FindNameOnlyInType(name);
        }

        public override ProcScope GetConstructor()
        {
            return actType.GetConstructor();
        }

        public override List<ProcScope> GetConstructors(bool search_in_base)
        {
            return actType.GetConstructors(search_in_base);
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            return actType.GetNamesAsInObject(ev);
        }

        public override SymInfo[] GetNamesInAllTopScopes(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            return actType.GetNamesInAllTopScopes(all_names, ev, is_static);
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            List<SymScope> names = actType.FindOverloadNames(name);
            if (names.Count > 0)
                return names;
            if (topScope != null) return topScope.FindOverloadNames(name);
            return names;
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return actType.FindOverloadNamesOnlyInType(name);
        }

        public override bool IsConvertable(TypeScope ts, bool strong = false)
        {
            if (ts is TypeSynonim)
                ts = (ts as TypeSynonim).actType;
            if (ts is TypeScope)
                return this.actType.IsConvertable(ts, strong);
            return false;
        }

        public override bool IsEqual(SymScope ts)
        {
            if (ts is TypeSynonim) return string.Compare(this.si.name, ts.si.name, true) == 0;
            if (ts is TypeScope)
                return this.actType.IsEqual(ts as TypeScope);
            return false;
            //if (ts is TypeSynonim) return actType.IsEqual((ts as TypeSynonim).actType);
            //return actType.IsEqual(ts);
        }

        public override string ToString()
        {
            return si.name;
        }
    }

    public class ShortStringScope : TypeScope, IShortStringScope
    {
        private CompiledScope actType;
        private object len;

        public ShortStringScope(CompiledScope actType, object len)
        {
            this.actType = actType;
            this.len = len;
            if (len != null)
            {
                this.si = new SymInfo("string", SymbolKind.Type, "string");
                BuildDescription();
            }
            else this.si = actType.si;
        }

        public object Length
        {
            get
            {
                return len;
            }
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.ShortString;
            }
        }

        public override SymInfo[] GetNames()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return actType.GetNames();
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            return actType.GetNames(ev, keyword, called_in_base);
        }

        public override ITypeScope[] Indexers
        {
            get { return actType.Indexers; }
        }

        public override ITypeScope ElementType
        {
            get { return actType.ElementType; }
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            return this;
        }

        public override TypeScope GetElementType()
        {
            return actType.GetElementType();
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            return actType.FindOverloadNames(name);
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return actType.FindOverloadNamesOnlyInType(name);
        }

        public override SymScope FindName(string name)
        {
            SymScope ss = actType.FindName(name);
            if (ss != null) return ss;
            if (topScope != null) return topScope.FindName(name);
            return null;
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            return actType.FindNameOnlyInThisType(name);
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            return actType.GetNamesAsInObject();
        }

        public override List<TypeScope> GetAllImplementedInterfaces()
        {
            return actType.GetAllImplementedInterfaces();
        }

        public override TypeScope[] GetIndexers()
        {
            return actType.GetIndexers();
        }

        public override void AddIndexer(TypeScope ts, bool is_static)
        {
            actType.AddIndexer(ts, is_static);
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return actType.FindNameOnlyInType(name);
        }

        public override ProcScope GetConstructor()
        {
            return actType.GetConstructor();
        }

        public override List<ProcScope> GetConstructors(bool search_in_base)
        {
            return actType.GetConstructors(search_in_base);
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            return actType.GetNamesAsInObject(ev);
        }

        public override SymInfo[] GetNamesInAllTopScopes(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            return actType.GetNamesInAllTopScopes(all_names, ev, is_static);
        }

        public override bool IsEqual(SymScope ts)
        {
            if (ts is TypeSynonim) return actType.IsEqual((ts as TypeSynonim).actType);
            if (ts is ShortStringScope) return this.len == (ts as ShortStringScope).len;
            return false;
        }

        public override bool IsConvertable(TypeScope ts, bool strong = false)
        {
            if (ts is TypeSynonim) return actType.IsConvertable((ts as TypeSynonim).actType, strong);
            if (ts is ShortStringScope) return true;
            return false;
        }

        public override string ToString()
        {
            return si.name;
        }
    }

    //massiv (dinamicheskij i staticheskij)
    public class ArrayScope : TypeScope, IArrayScope
    {
        public TypeScope[] indexes;
        private bool _is_dynamic_arr = false;
        private bool _is_multi_dyn_arr = false;
        internal TypeScope ilist;

        public ArrayScope()
        {
            _is_dynamic_arr = true;
            this.si = new SymInfo("$" + this.ToString(), SymbolKind.Type, this.ToString());
        }

        public ArrayScope(TypeScope elementType, TypeScope[] indexes)
        {
            this.elementType = elementType;
            this.indexes = indexes;
            if (indexes == null)
                _is_dynamic_arr = true;
            else
            {
                _is_multi_dyn_arr = true;
                foreach (TypeScope ind_ts in indexes)
                {
                    if (ind_ts != null)
                    {
                        _is_multi_dyn_arr = false;
                        break;
                    }
                }
            }
            Type tarr = typeof(Array);
            this.baseScope = TypeTable.get_compiled_type(new SymInfo(tarr.Name, SymbolKind.Type, tarr.FullName), tarr);
            //if (is_dynamic_arr || _is_multi_dyn_arr)
            {
                List<TypeScope> lst = new List<TypeScope>();
                lst.Add(elementType);
                this.implemented_interfaces = new List<TypeScope>();
                this.implemented_interfaces.Add(CompiledScope.get_type_instance(typeof(IEnumerable<>), lst));
                ilist = CompiledScope.get_type_instance(typeof(IList<>), lst);
                //this.implemented_interfaces.Add(CompiledScope.get_type_instance(typeof(IList<>), lst));
            }
            this.si = new SymInfo("$" + this.ToString(), SymbolKind.Type, this.ToString());
            this.members = new List<SymScope>();
        }

        public override int Rank
        {
            get
            {
                if (indexes == null)
                    return 1;
                return indexes.Length;
            }
        }
        public bool IsMultiDynArray
        {
            get
            {
                return _is_multi_dyn_arr;
            }
        }

        public bool is_multi_dyn_arr
        {
            get
            {
                return _is_multi_dyn_arr;
            }
        }

        public bool is_dynamic_arr
        {
            get
            {
                return _is_dynamic_arr;
            }
            set
            {
                _is_dynamic_arr = value;
            }
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.Array;
            }
        }

        public override ITypeScope[] Indexers
        {
            get
            {
                return indexes;
            }
        }

        public bool IsDynamic
        {
            get
            {
                return is_dynamic_arr;
            }
        }

        public override bool IsArray
        {
            get
            {
                return true;
            }
        }

        public override TypeScope[] GetIndexers()
        {
            return indexes;
        }

        public override string GetDescription()
        {
            return this.ToString();
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            lock (CodeCompletionController.ModelSyncRoot)
                return GetInstanceCore(gen_args, exact);
        }

        private TypeScope GetInstanceCore(List<TypeScope> gen_args, bool exact)
        {

            if ((elementType is UnknownScope || elementType is TemplateParameterScope) && gen_args.Count > 0)
            {
                InstanceCreationContext info = new InstanceCreationContext(this, gen_args, exact);

                if (instance_cache.TryGetValue(info, out var instance))
                {
                    return instance;
                }

                var arrayScope = new ArrayScope(gen_args[gen_args.Count - 1], Rank > 1 ? indexes : null);

                instance_cache[info] = arrayScope;

                return arrayScope;
            }
            
            return this;
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            if (is_dynamic_arr || IsMultiDynArray)
            {
                List<SymInfo> syms = new List<SymInfo>();
                syms.AddRange(base.GetNames(ev, keyword, called_in_base));
                if (!IsMultiDynArray && implemented_interfaces != null)
                {
                    foreach (TypeScope ts in implemented_interfaces)
                        syms.AddRange(ts.GetNamesAsInObject(ev));
                }
                return syms.ToArray();
            }
            return new SymInfo[0];
            //return new SymInfo[0];
            //return base.GetNames(ev, keyword, called_in_base);
        }

        //u staticheskogo massiva prinimaem, chto net metodov i sv-v, u dinam. est
        public override SymInfo[] GetNamesAsInObject()
        {
            if (is_dynamic_arr || IsMultiDynArray)
                return base.GetNamesAsInObject();
            return new SymInfo[0];
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            if (is_dynamic_arr || IsMultiDynArray)
            {
                List<SymInfo> syms = new List<SymInfo>();
                syms.AddRange(base.GetNamesAsInObject(ev));
#if PABCNET_MODERN
                syms.AddRange(GetDotNetExtensionMethods());
#endif
                if (!IsMultiDynArray && implemented_interfaces != null)
                {
                    foreach (TypeScope ts in implemented_interfaces)
                        syms.AddRange(ts.GetNamesAsInObject(ev));
                }
                return syms.ToArray();
            }
            return new SymInfo[0];
        }

#if PABCNET_MODERN
        private IEnumerable<SymInfo> GetDotNetExtensionMethods()
        {
            return GetDotNetExtensionMethodScopes().Select(scope => scope.GetExtensionCompletionInfo(this));
        }

        private IEnumerable<CompiledMethodScope> GetDotNetExtensionMethodScopes(string name = null)
        {
            TypeScope actualElementType = elementType;
            while (actualElementType is TypeSynonim synonym)
                actualElementType = synonym.actType;

            if (!(actualElementType is CompiledScope compiledElementType))
                return Enumerable.Empty<CompiledMethodScope>();

            Type arrayType = Rank == 1
                ? compiledElementType.CompiledType.MakeArrayType()
                : compiledElementType.CompiledType.MakeArrayType(Rank);

            return ExtensionMethodApplicability.Filter(TypeTable.get_compiled_type(arrayType),
                    PascalABCCompiler.NetHelper.NetHelper.GetExtensionMethods(arrayType, name))
                .Where(method => name == null ||
                    string.Equals(method.Name, name, StringComparison.OrdinalIgnoreCase))
                .Select(method => new CompiledMethodScope(
                    new SymInfo(null, SymbolKind.Method, null),
                    method,
                    this));
        }
#endif

        public override List<TypeScope> GetAllImplementedInterfaces()
        {
            if (!is_dynamic_arr && !IsMultiDynArray)
                return new List<TypeScope>();
            
            return base.GetAllImplementedInterfaces();
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            if (!is_dynamic_arr && !IsMultiDynArray)
                return new List<SymScope>();
            List<SymScope> syms = base.FindOverloadNamesOnlyInType(name);
#if PABCNET_MODERN
            syms.AddRange(GetDotNetExtensionMethodScopes(name));
#endif
            /*if (implemented_interfaces != null)
            {
                foreach (TypeScope ts in implemented_interfaces)
                    syms.AddRange(ts.FindOverloadNamesOnlyInType(name));
            }*/
            return syms;
        }

        public override SymScope FindName(string name)
        {
            if (string.Compare(si.name, name, true) == 0)
                return this;
            if (!is_dynamic_arr && !IsMultiDynArray)
                return null;
            SymScope sc = null;
            if (baseScope != null && is_dynamic_arr) sc = baseScope.FindNameOnlyInType(name);
            if (sc != null) return sc;
            if (topScope != null) return topScope.FindName(name);
            return null;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            List<SymScope> names = new List<SymScope>();
            if (!is_dynamic_arr && !IsMultiDynArray)
                return names;
            if (baseScope != null && is_dynamic_arr) names.AddRange(baseScope.FindOverloadNamesOnlyInType(name));
            if (topScope != null)
                names.AddRange(topScope.FindOverloadNames(name));
            return names;
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            if (!is_dynamic_arr && !IsMultiDynArray)
                return null;
            SymScope sc = null;
            if (baseScope != null && is_dynamic_arr) sc = baseScope.FindNameOnlyInType(name);
            if (sc != null) return sc;
            if (topScope != null) return topScope.FindNameInAnyOrder(name);
            return null;
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            if (is_dynamic_arr || IsMultiDynArray)
                return base.FindNameOnlyInType(name);
            return null;
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            if (is_dynamic_arr || IsMultiDynArray)
                return base.FindNameOnlyInThisType(name);
            return null;
        }

        public override void AddIndexer(TypeScope ts, bool is_static)
        {

        }

        public override bool IsConvertable(TypeScope ts, bool strong = false)
        {
            if (ts is NullTypeScope && is_dynamic_arr)
                return true;
            if (ts is TemplateParameterScope || ts.IsGenericParameter)
                return true;
            if (ts is CompiledScope && (ts as CompiledScope).ctn == PascalABCCompiler.NetHelper.NetHelper.ArrayType)
                return true;
            if (!is_dynamic_arr && !IsMultiDynArray)
                return base.IsConvertable(ts);
            ArrayScope arrs = ts as ArrayScope;
            if (ts is CompiledScope && (ts as CompiledScope).IsArray)
            {
                return this.elementType.IsEqual(ts.GetElementType());
            }
            if (arrs == null || !arrs.is_dynamic_arr && !arrs.IsMultiDynArray)
                if (ts is TypeSynonim) return this.IsConvertable((ts as TypeSynonim).actType);
                else return false;
            if (arrs.elementType == null || arrs.elementType is TemplateParameterScope)
                return true;
            if (!this.elementType.IsEqual(arrs.elementType)) return false;
            if (this.IsMultiDynArray && arrs.IsMultiDynArray)
            {
                return this.indexes.Length == arrs.indexes.Length;
            }
            return true;
        }

        public override bool IsEqual(SymScope ts)
        {
            if (!is_dynamic_arr && !is_multi_dyn_arr) return base.IsEqual(ts);
            if (ts is NullTypeScope && is_dynamic_arr)
                return true;
            ArrayScope arrs = ts as ArrayScope;
            if (ts is CompiledScope && (ts as CompiledScope).IsArray)
            {
                return this.elementType.IsEqual(ts.GetElementType());
            }
            if (arrs == null || !arrs.is_dynamic_arr && !arrs.is_multi_dyn_arr)
                if (ts is TypeSynonim)
                    return this.IsEqual((ts as TypeSynonim).actType);
                else
                    return false;
            if (arrs.elementType == null || arrs.elementType is TemplateParameterScope) 
                return true;
            if (!this.elementType.IsEqual(arrs.elementType))
                return false;
            if (is_multi_dyn_arr && !arrs.is_multi_dyn_arr)
                return false;
            if (!is_multi_dyn_arr && arrs.is_multi_dyn_arr)
                return false;
            if (is_multi_dyn_arr && arrs.is_multi_dyn_arr)
                return this.indexes.Length == arrs.indexes.Length;
            return true;
            
        }

        public override ProcScope GetConstructor()
        {
            return null;
        }

        public override List<ProcScope> GetConstructors(bool search_in_base)
        {
            return new List<ProcScope>(0);
        }

        public override TypeScope GetElementType()
        {
            return elementType;
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    //diapason
    public class DiapasonScope : TypeScope, IDiapasonScope
    {
        public object left;
        public object right;

        public DiapasonScope(object left, object right)
        {
            this.left = left;
            this.right = right;
            this.si = new SymInfo(this.ToString(), SymbolKind.Type, this.ToString());
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.Diapason;
            }
        }

        public object Left
        {
            get
            {
                return left;
            }
        }

        public object Right
        {
            get
            {
                return right;
            }
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            return this;
        }

        public override SymInfo[] GetNames()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return new SymInfo[0];
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            return new SymInfo[0];
        }

        public override ProcScope GetConstructor()
        {
            return null;
        }

        public override List<ProcScope> GetConstructors(bool search_in_base)
        {
            return new List<ProcScope>(0);
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return new SymInfo[0];
        }


        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return new SymInfo[0];
        }

        public override SymScope FindName(string name)
        {
            if (topScope != null) return topScope.FindName(name);
            return null;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            if (topScope != null) return topScope.FindOverloadNames(name);
            return new List<SymScope>(0);
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            if (topScope != null) return topScope.FindNameInAnyOrder(name);
            return null;
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return null;
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return new List<SymScope>(0);
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            return null;
        }

        public override string GetDescription()
        {
            return this.ToString();
        }

        public override string ToString()
        {
            //return left.ToString() + ".." + right.ToString();
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    //obsolete
    public class RecordScope : TypeScope
    {
        public RecordScope()
        {
            //ht = new Hashtable();
            baseScope = TypeTable.get_compiled_type(new SymInfo(typeof(ValueType).Name, SymbolKind.Struct, typeof(ValueType).FullName), typeof(ValueType));
            si = new SymInfo("record", SymbolKind.Struct, "record");
            this.members = new List<SymScope>();
        }

        public override string ToString()
        {
            return "record";
        }

    }

    public class NullTypeScope : TypeScope
    {
        public NullTypeScope()
        {

        }

        public override bool IsConvertable(TypeScope ts, bool strong = false)
        {
            if (ts is NullTypeScope)
                return false;
            return ts.IsConvertable(this);
        }

        public override SymScope FindName(string name)
        {
            return null;
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            return null;
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            return null;
        }

        public override SymInfo[] GetNames()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return new SymInfo[0];
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            return new SymInfo[0];
        }

        public override ProcScope GetConstructor()
        {
            return null;
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return new SymInfo[0];
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return new SymInfo[0];
        }
    }

    //tip-ukazatel
    public class PointerScope : TypeScope, IPointerScope
    {
        public TypeScope ref_type;

        public PointerScope()
        {
            this.si = new SymInfo("", SymbolKind.Type, "");
        }

        public PointerScope(TypeScope ref_type)
        {
            this.ref_type = ref_type;
            this.si = new SymInfo(this.ToString(), SymbolKind.Type, this.ToString());
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.Pointer;
            }
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            return this;
        }

        public override ITypeScope ElementType
        {
            get { return ref_type; }
        }

        public override bool IsConvertable(TypeScope ts, bool strong = false)
        {
            if (IsEqual(ts))
                return true;
            return false;
        }

        public override bool IsEqual(SymScope ts)
        {
            if (ts is NullTypeScope)
                return true;
            if (!(ts is PointerScope))
                return false;
            if (ts is PointerScope)
                if ((ts as PointerScope).ref_type == null)
                    return true;
            
            return ref_type == (ts as PointerScope).ref_type;
        }

        public override string GetDescription()
        {
            return this.ToString();
        }

        public override SymInfo[] GetNames()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return new SymInfo[0];
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            return new SymInfo[0];
        }

        public override List<ProcScope> GetConstructors(bool search_in_base)
        {
            return new List<ProcScope>(0);
        }

        public override ProcScope GetConstructor()
        {
            return null;
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            return new SymInfo[0];
        }

        public override SymScope FindName(string name)
        {
            if (topScope != null) return topScope.FindName(name);
            return null;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            return new List<SymScope>(0);
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            if (topScope != null) return topScope.FindNameInAnyOrder(name);
            return null;
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return null;
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return new List<SymScope>(0);
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            return null;
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    // Cache identity must be independent of type compatibility and display text.
    internal readonly struct InstanceCreationContext : IEquatable<InstanceCreationContext>
    {
        private readonly TypeScope originalType;
        private readonly TypeScope[] genericArguments;
        private readonly bool exact;
        private readonly int hashCode;

        public InstanceCreationContext(TypeScope originalType, List<TypeScope> genericArguments, bool exact)
        {
            this.originalType = originalType;
            this.genericArguments = genericArguments.ToArray();
            this.exact = exact;
            unchecked
            {
                int hash = IdentityHash(originalType) * 397 ^ (exact ? 1 : 0);
                foreach (var argument in this.genericArguments)
                    hash = hash * 397 ^ IdentityHash(argument);
                hashCode = hash;
            }
        }

        private static int IdentityHash(TypeScope scope) =>
            scope == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(scope);

        public bool Equals(InstanceCreationContext other)
        {
            if (!ReferenceEquals(originalType, other.originalType) || exact != other.exact ||
                genericArguments?.Length != other.genericArguments?.Length)
                return false;
            if (genericArguments == null) return true;
            for (int i = 0; i < genericArguments.Length; i++)
                if (!ReferenceEquals(genericArguments[i], other.genericArguments[i]))
                    return false;
            return true;
        }

        public override bool Equals(object obj) => obj is InstanceCreationContext other && Equals(other);
        public override int GetHashCode() => hashCode;
    }

    //opisanie tipa (klassa, zapisi) ot nego est nasledniki. sdelal ih dlja udobstva.
    public class TypeScope : SymScope, ITypeScope
    {
        public SymbolKind kind;
        public TypeScope baseScope;
        public location real_body_loc;
        public location predef_loc;
        public string name;
        //public List<SymScope> members;
        public TypeScope elementType;
        public TypeScope original_type;
        private List<TypeScope> indexers;
        private List<TypeScope> static_indexers;
        public List<TypeScope> implemented_interfaces;
        public List<TypeScope> instances;
        public List<TypeScope> other_partials;
        public List<string> generic_params;
        public bool is_final;
        public bool aliased = false;
        internal bool lazy_instance = false;
        internal static readonly Dictionary<InstanceCreationContext, TypeScope> instance_cache =
            new Dictionary<InstanceCreationContext, TypeScope>();

        public TypeScope() { }
        public TypeScope(SymbolKind kind, SymScope topScope, SymScope baseScope)
        {
            this.kind = kind;
            this.baseScope = baseScope as TypeScope;
            this.topScope = topScope;
            if (baseScope == null)
            {
                if (CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IncludeDotNetEntities)
                    switch (kind)
                    {
                        case SymbolKind.Struct: this.baseScope = TypeTable.get_compiled_type(new SymInfo(typeof(ValueType).Name, SymbolKind.Struct, typeof(ValueType).FullName), typeof(ValueType)); break;
                        case SymbolKind.Interface:
                        case SymbolKind.Class: this.baseScope = TypeTable.get_compiled_type(new SymInfo(typeof(object).Name, SymbolKind.Class, typeof(object).FullName), typeof(object)); break;
                        case SymbolKind.Enum: this.baseScope = TypeTable.get_compiled_type(new SymInfo(typeof(Enum).Name, SymbolKind.Enum, typeof(Enum).FullName), typeof(Enum)); break;
                    }
            }
            this.members = new List<SymScope>();
            //this.indexers = new List<TypeScope>();
            this.instances = new List<TypeScope>();
            //this.static_indexers = new List<TypeScope>();
            si = new SymInfo("type", kind, "type");
            switch (kind)
            {
                case SymbolKind.Struct: si.description = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetKeyword(SymbolKind.Struct); break;
                case SymbolKind.Class: si.description = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetKeyword(SymbolKind.Class); break;
                case SymbolKind.Interface: si.description = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetKeyword(SymbolKind.Interface); break;
                case SymbolKind.Enum: si.description = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetKeyword(SymbolKind.Enum); break;
            }

        }

        public virtual bool IsStatic
        {
            get
            {
                return is_static;
            }
        }

        public virtual int Rank
        {
            get
            {
                return 0;
            }
        }

        public override void Clear()
        {
            base.Clear();
            if (generic_params != null)
                generic_params.Clear();
        }

        public bool HasPartial(TypeScope ts)
        {
            if (other_partials == null)
                return false;
            return other_partials.Contains(ts);
        }

        public void AddPartial(TypeScope ts)
        {
            if (other_partials == null)
                other_partials = new List<TypeScope>();
            if (!other_partials.Contains(ts))
                other_partials.Add(ts);
        }

        public virtual List<TypeScope> GetInstances()
        {
            return this.instances;
        }

        public virtual TypeScope GenericTypeDefinition
        {
            get
            {
                return this;
            }
        }

        public virtual bool IsGenericParameter
        {
            get
            {
                return false;
            }
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.Type;
            }
        }

        public bool Aliased
        {
            get
            {
                return aliased;
            }
        }

        public virtual bool IsDelegate
        {
            get
            {
                return false;
            }
        }

        public virtual bool IsArray
        {
            get
            {
                return false;
            }
        }

        public virtual ITypeScope[] Indexers
        {
            get
            {
                return this.GetIndexers();
            }
        }

        public virtual ITypeScope[] StaticIndexers
        {
            get
            {
                return this.GetStaticIndexers();
            }
        }

        public virtual bool IsFinal
        {
            get
            {
                return is_final;
            }
        }

        public virtual bool IsAbstract
        {
            get
            {
                return is_abstract;
            }
        }

        public virtual ITypeScope[] GenericInstances
        {
            get
            {
                return instances?.ToArray() ?? Array.Empty<TypeScope>();
            }
        }

        public virtual string[] TemplateArguments
        {
            get
            {
                if (generic_params != null && generic_params.Count > 0)
                {
                    return generic_params.ToArray();
                }
                return null;
            }
        }

        public IBaseScope BaseType
        {
            get
            {
                return baseScope;
            }
        }

        public virtual ITypeScope ElementType
        {
            get
            {
                return elementType;
            }
        }

        public virtual void AddGenericInstanciation(TypeScope ts)
        {
            instances.Add(ts);
        }

        public void AddDefaultConstructorIfNeed()
        {
            if (members != null && !is_static)
            {
                foreach (SymScope ss in GetMergedMembers())
                {
                    ProcScope ps = ss as ProcScope;
                    if (ps != null && ps.is_constructor && (ps.parameters == null || ps.parameters.Count == 0) && !ps.is_static)
                    {
                        return;
                    }
                }

                ProcScope other_constr = this.FindNameOnlyInType(StringConstants.default_constructor_name) as ProcScope;
                ProcScope constr = new ProcScope(StringConstants.default_constructor_name, this, true);
                if (other_constr != null && other_constr.declaringType == this)
                    constr.si.acc_mod = access_modifer.protected_modifer;
                else
                    constr.si.acc_mod = access_modifer.public_modifer;
                //constr.head_loc = this.loc;
                //constr.loc = this.loc;
                constr.is_constructor = true;

                constr.Complete();
                constr.nextProc = other_constr;
                members.Insert(0, constr);
            }
        }

        public override bool IsChildScopeOf(SymScope ss)
        {
            if (ss == null || !(ss is TypeScope))
                return false;
            TypeScope ts = this;
            while (ts.baseScope != null)
                if (ts.baseScope == ss)
                    return true;
                else ts = ts.baseScope;
            return false;
        }

        public virtual List<ProcScope> GetOverridableMethods()
        {
            List<ProcScope> procs = new List<ProcScope>();
            if (members != null)
                foreach (SymScope ss in members)
                    if (ss is ProcScope && ss.is_virtual)
                        procs.Add(ss.WithRefreshedDescription() as ProcScope);
            if (baseScope != null)
                procs.AddRange(baseScope.GetOverridableMethods());
            return procs;
        }

        public virtual List<ProcScope> GetAbstractMethods()
        {
            List<ProcScope> procs = new List<ProcScope>();
            if (members != null)
                foreach (SymScope ss in members)
                    if (ss is ProcScope && (ss.is_abstract || this.si.kind == SymbolKind.Interface))
                        procs.Add(ss.WithRefreshedDescription() as ProcScope);
            if (si.kind == SymbolKind.Interface && implemented_interfaces != null)
                foreach (TypeScope t in implemented_interfaces)
                    procs.AddRange(t.GetAbstractMethods());
            return procs;
        }

        /// <summary>
        /// Возвращает все реализуемые интерфейсы (включая интерфейсы, реализуемые классами предками и базовые интерфейсы для реализуемых интерфейсов).
        /// Если реализуемых интерфейсов нет, то возвращается пустой список
        /// </summary>
        public virtual List<TypeScope> GetAllImplementedInterfaces()
        {
            var implementedInterfaces = new List<TypeScope>();

            if (implemented_interfaces != null)
                implementedInterfaces.AddRange(implemented_interfaces);

            if (baseScope != null)
            {
                var recursiveInterfaces = baseScope.GetAllImplementedInterfaces();

                foreach (var _interface in recursiveInterfaces)
                {
                    if (!implementedInterfaces.Contains(_interface))
                        implementedInterfaces.Add(_interface);
                }
            }

            if (implemented_interfaces != null)
            {
                foreach (var _interface in implemented_interfaces)
                {
                    var recursiveInterfaces = _interface.GetAllImplementedInterfaces();

                    foreach (var interface2 in recursiveInterfaces)
                    {
                        if (!implementedInterfaces.Contains(interface2))
                            implementedInterfaces.Add(interface2);
                    }
                }
            }

            return implementedInterfaces;
        }

        public virtual List<ProcScope> GetMethods()
        {
            List<ProcScope> procs = new List<ProcScope>();
            if (members != null)
                foreach (SymScope ss in members)
                    if (ss is ProcScope)
                        procs.Add(ss as ProcScope);
            return procs;
        }

        private TypeScope internalInstance(TypeScope ts, List<TypeScope> gen_args)
        {
            if (ts is TemplateParameterScope || ts is UnknownScope)
            {
                if (ts is TemplateParameterScope && ts.topScope is ProcScope)
                    return ts;
                if (this.generic_params == null)
                    return ts;
                int ind = this.generic_params.IndexOf(ts.Name);
                if (ind != -1)
                {
                    return gen_args[ind];
                }
                else
                    return ts;
            }
            else if (ts is ArrayScope)
            {
                ArrayScope arr = null;
                if ((ts as ArrayScope).is_dynamic_arr)
                {
                    arr = new ArrayScope(internalInstance(ts.elementType, gen_args), (ts as ArrayScope).indexes);
                    arr.is_dynamic_arr = true;
                }
                else
                    arr = new ArrayScope(internalInstance(ts.elementType, gen_args), (ts as ArrayScope).indexes);
                return arr;
            }
            else if (ts is TypeScope && ts.instances != null && ts.instances.Count > 0)
            {
                // Bind the arguments of the member type individually: (T,U) may
                // contain both a class parameter and an open method parameter.
                if (ts is CompiledScope compiledMember)
                {
                    var arguments = ts.instances.Select(arg => internalInstance(arg, gen_args)).ToList();
                    return compiledMember.GenericTypeDefinition.GetInstance(arguments, exact: true);
                }
                return ts.simpleGetInstance(gen_args);
            }
            else
                return ts;
        }

        public virtual bool IsGeneric
        {
            get
            {
                return generic_params != null && generic_params.Count > 0;
            }
        }

        protected virtual TypeScope simpleGetInstance(List<TypeScope> gen_args)
        {
            TypeScope ts = new TypeScope(this.kind, this.topScope, this.baseScope);
            ts.original_type = this;
            ts.lazy_instance = true;
            ts.other_partials = this.other_partials;
            ts.loc = this.loc;
            for (int i = 0; i < gen_args.Count; i++)
            {
                TypeScope gen_arg = gen_args[i];
                if (gen_arg.instances != null && gen_arg.original_type != null)
                {
                    if (gen_arg.original_type.generic_params != null && this.generic_params != null)
                        for (int j = 0; j < gen_arg.original_type.generic_params.Count; j++)
                        {
                            if (string.Compare(gen_arg.original_type.generic_params[j], this.generic_params[j], true) == 0)
                            {
                                ts.AddGenericInstanceParameter(gen_arg.instances[j].si.name);
                                ts.AddGenericInstanciation(gen_arg.instances[j]);
                            }
                        }
                }
                else
                {
                    ts.AddGenericInstanceParameter(gen_args[i].si.name);
                    ts.AddGenericInstanciation(gen_args[i]);
                }
                    
            }
            ts.si.name = this.si.name;
            ts.documentation = this.documentation;
            ts.si.description = ts.GetDescription();
            return ts;
        }

        public virtual TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            lock (CodeCompletionController.ModelSyncRoot)
                return GetInstanceCore(gen_args, exact);
        }

        private TypeScope GetInstanceCore(List<TypeScope> gen_args, bool exact)
        {

            InstanceCreationContext info = new InstanceCreationContext(this, gen_args, exact);

            if (instance_cache.TryGetValue(info, out var instance))
            {
                return instance;
            }

            TypeScope ts = new TypeScope(this.kind, this.topScope, this.baseScope);

            ts.original_type = this;
            ts.loc = this.loc;
            ts.other_partials = this.other_partials;
            List<TypeScope> new_gen_args = new List<TypeScope>();
            for (int i = 0; i < gen_args.Count; i++)
            {
                TypeScope gen_arg = gen_args[i];
                if (gen_arg.instances != null && gen_arg.original_type != null && !exact)
                {
                    if (gen_arg.original_type.generic_params != null && this.generic_params != null)
                        for (int j = 0; j < gen_arg.original_type.generic_params.Count; j++)
                        {
                            if (string.Compare(gen_arg.original_type.generic_params[j], this.generic_params[j], true) == 0)
                            {
                                new_gen_args.Add(gen_arg.instances[j]);
                                ts.AddGenericInstanceParameter(gen_arg.instances[j].si.name);
                                ts.AddGenericInstanciation(gen_arg.instances[j]);
                            }
                        }
                }
                else
                {
                    ts.AddGenericInstanceParameter(gen_args[i].si.name);
                    ts.AddGenericInstanciation(gen_args[i]);
                    new_gen_args.Add(gen_args[i]);
                }
            }
            gen_args = new_gen_args;
            ts.si.name = this.si.name;
            ts.documentation = this.documentation;
            ts.si.description = ts.GetDescription();
            if (this.elementType != null)
            {
                ts.elementType = internalInstance(this.elementType, gen_args);
            }
            if (implemented_interfaces != null)
            {
                ts.implemented_interfaces = new List<TypeScope>();
                for (int j = 0; j < this.implemented_interfaces.Count; j++)
                    ts.implemented_interfaces.Add(internalInstance(this.implemented_interfaces[j], gen_args));
            }
            if (this.indexers != null && this.indexers.Count > 0)
            {
                ts.indexers = new List<TypeScope>();
                for (int j = 0; j < this.indexers.Count; j++)
                    ts.indexers.Add(internalInstance(this.indexers[j], gen_args));
            }
            Hashtable procs = new Hashtable();
            for (int i = 0; i < members.Count; i++)
            {
                SymScope ss = members[i];
                ts.members.Add(ss);
                if (ss is ElementScope)
                {
                    ElementScope es = ss as ElementScope;
                    ElementScope new_es = new ElementScope(new SymInfo(es.si.name, es.si.kind, es.si.name), es.sc, ts);
                    ts.members[ts.members.IndexOf(ss)] = new_es;
                    new_es.loc = es.loc;
                    new_es.documentation = es.documentation;
                    new_es.si.acc_mod = es.si.acc_mod;
                    new_es.si.has_doc = es.si.has_doc;
                    if (es.indexers != null && es.indexers.Count > 0)
                    {
                        new_es.indexers = new List<TypeScope>();
                        for (int j = 0; j < es.indexers.Count; j++)
                            new_es.indexers.Add(internalInstance(es.indexers[j], gen_args));
                    }
                    if (es.elementType != null)
                    {
                        new_es.elementType = internalInstance(es.elementType, gen_args);
                    }
                    new_es.sc = internalInstance(es.sc as TypeScope, gen_args);
                    new_es.MakeDescription();
                }
                else if (ss is ProcScope)
                {
                    ProcScope ps = ss as ProcScope;
                    ProcScope new_proc = new ProcScope(ps.si.name, ts, ps.is_constructor);
                    if (ps.template_parameters != null)
                        new_proc.template_parameters = new List<string>(ps.template_parameters);
                    procs[ps] = new_proc;
                    new_proc.loc = ps.loc;
                    new_proc.documentation = ps.documentation;
                    new_proc.si.acc_mod = ps.si.acc_mod;
                    new_proc.si.description = ps.si.description;
                    new_proc.is_static = ps.is_static;
                    new_proc.is_virtual = ps.is_virtual;
                    new_proc.is_abstract = ps.is_abstract;
                    new_proc.is_override = ps.is_override;
                    new_proc.is_reintroduce = ps.is_reintroduce;
                    ts.members[ts.members.IndexOf(ss)] = new_proc;
                    if (ps.parameters != null)
                        for (int j = 0; j < ps.parameters.Count; j++)
                        {
                            ElementScope es = ps.parameters[j];
                            ElementScope es2 = new ElementScope(new SymInfo(es.si.name, es.si.kind, es.si.name), es.sc, new_proc);
                            es2.loc = es.loc;
                            es2.cnst_val = es.cnst_val;
                            es2.si.acc_mod = es.si.acc_mod;
                            es2.param_kind = es.param_kind;
                            es2.sc = internalInstance(es.sc as TypeScope, gen_args);
                            es2.MakeDescription();
                            new_proc.AddParameter(es2);
                        }
                    new_proc.return_type = internalInstance(ps.return_type, gen_args);
                    new_proc.Complete();
                }
            }
            foreach (ProcScope ps in procs.Keys)
            {
                ProcScope new_ps = procs[ps] as ProcScope;
                if (ps.nextProc != null && procs[ps.nextProc] != null)
                {
                    new_ps.nextProc = procs[ps.nextProc] as ProcScope;
                }
            }

            instance_cache[info] = ts;

            return ts;
        }

        public virtual void ClearInstances()
        {
            if (instances != null)
                instances.Clear();
        }

        public virtual void AddGenericParameter(string name, location loc, string constraints = null)
        {
            if (generic_params == null) generic_params = new List<string>();
            generic_params.Add(name);
            var ts = new TemplateParameterScope(name, TypeTable.obj_type, this, constraints);
            ts.loc = loc;
            AddName(name, ts);
        }

        public virtual void AddGenericInstanceParameter(string name)
        {
            if (generic_params == null) generic_params = new List<string>();
            generic_params.Add(name);
        }

        public virtual void AddImplementedInterface(TypeScope type)
        {
            if (implemented_interfaces == null) implemented_interfaces = new List<TypeScope>();
            implemented_interfaces.Add(type);
        }

        public virtual bool IsConvertable(TypeScope ts, bool strong = false)
        {
            if (IsEqual(ts))
                return true;
            if (this is UnknownScope && ts is CompiledScope && (ts as CompiledScope).CompiledType.IsGenericParameter
                || ts is UnknownScope && this is CompiledScope && (this as CompiledScope).CompiledType.IsGenericParameter)
                return true;
            if (this.IsGenericParameter && ts.IsGenericParameter && this.Name == ts.Name)
                return true;
            if (ts is TemplateParameterScope || ts.IsGenericParameter)
                return true;
            TypeScope tmp = this.baseScope;
            while (tmp != null)
                if (tmp.IsEqual(ts))
                    return true;
                else
                    tmp = tmp.baseScope;
            SymScope ss = this.FindNameOnlyInType("operator implicit");
            if (ss is ProcScope && (ss as ProcScope).return_type == ts)
                return true;
            return false;
        }

        //dlja sravnivanija tipov
        public override bool IsEqual(SymScope ts)
        {
            bool eq = this == ts as TypeScope;
            if (ts == null)
                return false;
            if (ts is NullTypeScope && this.kind == SymbolKind.Class)
                return true;
            if (eq)
                return true;
            TypeScope typ = ts as TypeScope;
            if ((typ is TemplateParameterScope || typ is UnknownScope) && this is TemplateParameterScope)
                return string.Compare(this.si.name, typ.si.name, true) == 0;
            if (typ != null && this.original_type != null && typ.original_type != null)
            {
                if (this.original_type.IsEqual(typ.original_type) && this.instances != null &&
                    typ.instances != null && this.instances.Count == typ.instances.Count)
                {
                    for (int i = 0; i < this.instances.Count; i++)
                    {
                        if (!this.instances[i].IsEqual(typ.instances[i]))
                            return false;
                    }
                    return true;
                }
                else
                    return false;
            }
            else
                return false;
        }

        public virtual bool IsTypeStrictEqual(TypeScope ts)
        {
            // A resolved formal parameter must replace an unresolved placeholder
            // during type correction; ordinary compatibility still accepts both.
            if ((this is TemplateParameterScope) != (ts is TemplateParameterScope) ||
                (this is UnknownScope) != (ts is UnknownScope))
                return false;
            var eq = this.IsEqual(ts);
            if (!eq)
                return false;
            if (this.instances == null || ts.instances == null)
                return this.instances == ts.instances;
            if (this.instances.Count != ts.instances.Count)
                return false;
            for (int i = 0; i < this.instances.Count; i++)
            {
                if (!this.instances[i].IsTypeStrictEqual(ts.instances[i]))
                    return false;
            }
            return true;
        }

        public virtual ProcScope GetConstructor()
        {
            foreach (SymScope ss in GetMergedMembers())
                if (ss is ProcScope && (ss as ProcScope).IsConstructor()) return ss as ProcScope;
            if (baseScope != null)
                return baseScope.GetConstructor();
            return null;
        }

        IProcScope ITypeScope.GetConstructor()
        {
            return this.GetConstructor();
        }

        public virtual List<ProcScope> GetConstructors(bool search_in_base)
        {
            List<ProcScope> constrs = new List<ProcScope>();
            bool must_inherite = true;
            foreach (SymScope ss in GetMergedMembers())
                if (ss is ProcScope && (ss as ProcScope).IsConstructor() && !ss.is_static)
                {
                    if (ss.loc != null)
                        must_inherite = false;
                    constrs.Add(ss as ProcScope);
                }
            if (baseScope != null && (must_inherite || search_in_base))
            {
                List<ProcScope> lst = baseScope.GetConstructors(true);
                for (int i = 0; i < lst.Count; i++)
                {
                    if (lst[i].parameters != null && lst[i].parameters.Count > 0)
                        constrs.Add(lst[i]);
                }
            }
            return constrs;
        }

        public override void BuildDescription()
        {
            si.description = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);

            // Случай делегата
            if (aliased && this is ProcType)
                si.description = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetSynonimDescription(this);  
        }

        //opisanie, vysvechivaetsja v zheltkom okoshke
        public override string GetDescription()
        {
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }

        //dubl?????
        public override SymInfo[] GetNames()
        {
            List<SymInfo> lst = new List<SymInfo>();
            /*foreach (string s in ht.Keys)
            {
                SymScope sc = ht[s] as SymScope;
                lst.Add(sc.si);
            }*/
            foreach (SymScope ss in GetMergedMembers())
            {
                if (!IsHiddenName(ss.si.name))
                {
                    lst.Add(ss.WithRefreshedDescription().si);
                    if (!ss.si.has_doc)
                        UnitDocCache.AddDescribeToComplete(ss);
                }
            }
            if (baseScope != null)
                lst.AddRange(baseScope.GetNames());
            /*if (topScope != null)
                lst.AddRange(topScope.GetNames());*/
            return lst.ToArray();
        }

        //eto 
        public override SymInfo[] GetNamesAsInBaseClass(ExpressionVisitor ev, bool is_static)
        {
            List<SymInfo> lst = new List<SymInfo>();
            foreach (SymScope ss in GetMergedMembers())
            {
                //if (ss is ProcScope && (ss as ProcScope).IsConstructor())
                //    continue;
                if (!IsHiddenName(ss.si.name))
                {
                    if (ss.si.acc_mod == access_modifer.private_modifer)
                    {
                        if (ev.CheckPrivateForBaseAccess(ev.entry_scope, this))
                            AddSymInfo();
                    }
                    else if (ss.si.acc_mod == access_modifer.protected_modifer)
                    {
                        if (ev.CheckForBaseAccess(ev.entry_scope, this))
                            AddSymInfo();
                    }
                    else
                        AddSymInfo();
                    if (!ss.si.has_doc)
                        UnitDocCache.AddDescribeToComplete(ss);
                }

                void AddSymInfo()
                {
                    if (!is_static) lst.Add(ss.WithRefreshedDescription().si);
                    else if (ss.is_static) lst.Add(ss.WithRefreshedDescription().si);
                }
            }
            if (baseScope != null)
                lst.AddRange(baseScope.GetNamesAsInBaseClass(ev, is_static));
            return lst.ToArray();
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            //SortedDictionary<string,SymInfo> dict = new SortedDictionary<string,SymInfo>();
            List<SymInfo> lst = new List<SymInfo>();
            /*foreach (string s in ht.Keys)
            {
                SymScope sc = ht[s] as SymScope;
                lst.Add(sc.si);
            }*/
            foreach (SymScope ss in GetMergedMembers())
            {
                if (!IsHiddenName(ss.si.name) && !ss.is_static)
                    if (!(ss is ProcScope) && !(ss is TemplateParameterScope))
                    {
                        lst.Add(ss.WithRefreshedDescription().si);
                        if (!ss.si.has_doc)
                            UnitDocCache.AddDescribeToComplete(ss);
                    }
                    else if (!(ss as ProcScope).IsConstructor())
                    {
                        lst.Add(ss.WithRefreshedDescription().si);
                        if (!ss.si.has_doc)
                            UnitDocCache.AddDescribeToComplete(ss);
                    }
            }
            if (baseScope != null) lst.AddRange(baseScope.GetNamesAsInObject());
            return lst.ToArray();
        }

        public override TypeScope GetElementType()
        {
            if (elementType != null) return elementType;
            TypeScope elem_ts = null;
            if (baseScope != null)
            {
                elem_ts = baseScope.GetElementType();
                if (elem_ts != null)
                    return elem_ts;
            }
                
            if (implemented_interfaces != null)
                foreach (TypeScope ts in implemented_interfaces)
                {
                    elem_ts = ts.GetElementType();
                    if (elem_ts != null)
                        return elem_ts;
                }
            return null;
        }

        protected List<SymScope> GetMergedMembers()
        {
            if (other_partials == null)
                return members;
            List<SymScope> merged_members = new List<SymScope>();
            merged_members.AddRange(members);
            foreach (var ts in other_partials)
                merged_members.AddRange(ts.members);
            return merged_members;
        }

        //esli naprimer nazhali ctrl-probel(all_name = treu) ili shift-probel (all_names = false)
        //visitor vsegda nuzhen tak kak hranit scope, gde my nazhali
        public override SymInfo[] GetNamesInAllTopScopes(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            List<SymInfo> lst = new List<SymInfo>();
            foreach (SymScope ss in GetMergedMembers())
            {
                if (ss is ProcScope && (ss as ProcScope).IsConstructor())
                    continue;
                if (!IsHiddenName(ss.si.name))
                {
                    if (ss.si.acc_mod == access_modifer.private_modifer)
                    {
                        if (ev.CheckPrivateForBaseAccess(ev.entry_scope, this))
                            AddSymInfo();
                    }
                    else if (ss.si.acc_mod == access_modifer.protected_modifer)
                    {
                        if (ev.CheckForBaseAccess(ev.entry_scope, this))
                            AddSymInfo();
                    }
                    else
                        AddSymInfo();
                    if (!ss.si.has_doc)
                        UnitDocCache.AddDescribeToComplete(ss);
                }

                void AddSymInfo()
                {
                    if (!is_static) lst.Add(ss.WithRefreshedDescription().si);
                    else if (ss.is_static) lst.Add(ss.WithRefreshedDescription().si);
                }
            }
            if (baseScope != null)
                lst.AddRange(baseScope.GetNamesAsInBaseClass(ev, is_static));
            if (topScope != null)
                lst.AddRange(topScope.GetNamesInAllTopScopes(all_names, ev, is_static));

            return lst.ToArray();
        }

        //poluchit imena s klassa s kluchevym slovom
        //vyzyvaetsja, kogda procedure TClass. tut vse ekzemplarnye i staticheskie
        public virtual SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            List<SymInfo> lst = new List<SymInfo>();
            foreach (SymScope ss in GetMergedMembers())
            {
                if (!IsHiddenName(ss.si.name))
                {
                    if (keyword != KeywordKind.Function && keyword != KeywordKind.Constructor && keyword != KeywordKind.Destructor/*!(ev.entry_scope is InterfaceUnitScope) && !(ev.entry_scope is ImplementationUnitScope)*/)
                    {
                        if (ss.si.acc_mod == access_modifer.private_modifer)
                        {
                            if (ss.is_static && ev.CheckPrivateForBaseAccess(ev.entry_scope, this))
                                lst.Add(ss.WithRefreshedDescription().si);
                        }
                        else if (ss.si.acc_mod == access_modifer.protected_modifer)
                        {
                            if (ss.is_static && ev.CheckForBaseAccess(ev.entry_scope, this))
                                lst.Add(ss.WithRefreshedDescription().si);
                        }
                        else if (ss.is_static)
                        {
                            if (!((ss is ProcScope) && (ss as ProcScope).IsConstructor()))
                                lst.Add(ss.WithRefreshedDescription().si);
                        }

                        else if ((ss is ProcScope) && (ss as ProcScope).IsConstructor())
                            if (!((ss as ProcScope).parameters == null || (ss as ProcScope).parameters.Count == 0) || !called_in_base)
                                lst.Add(ss.WithRefreshedDescription().si);
                    }
                    else
                    {
                        if (ss is ProcScope && !(ss as ProcScope).already_defined)
                        {
                            if (keyword == KeywordKind.Function || keyword == KeywordKind.Destructor)
                                lst.Add(ss.WithRefreshedDescription().si);
                            else if ((ss as ProcScope).IsConstructor())
                                lst.Add(ss.WithRefreshedDescription().si);
                        }
                    }
                    if (!ss.si.has_doc)
                        UnitDocCache.AddDescribeToComplete(ss);
                }
            }
            // SSM 10/07/24 добавил это чтобы не показывались статические члены базового класса
            if (this.documentation != null && this.documentation.Contains("!#") && baseScope is CompiledScope)
                return lst.ToArray();

            if (baseScope != null && keyword != KeywordKind.Constructor && keyword != KeywordKind.Destructor)
                lst.AddRange(baseScope.GetNames(ev, keyword, true));
            /*if (topScope != null)
                lst.AddRange(topScope.GetNames());*/
            return lst.ToArray();
        }

        //poluchit vse imena kak po tochke iz objektnoj peremennoj, sootv. ekzemplarnye chleny klassa i nadklassov
        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            //if (original_type != null)
            //	return original_type.GetNamesAsInObject(ev);
            List<SymInfo> lst = new List<SymInfo>();
            foreach (SymScope ss in GetMergedMembers())
            {
                if (ss is ProcScope && (ss as ProcScope).IsConstructor()) continue;
                if (!IsHiddenName(ss.si.name) && !ss.is_static && !(ss is TemplateParameterScope))
                {
                    if (ss.si.acc_mod == access_modifer.private_modifer)
                    {
                        if (ev.CheckPrivateForBaseAccess(ev.entry_scope, this))
                            lst.Add(ss.WithRefreshedDescription().si);
                    }
                    else if (ss.si.acc_mod == access_modifer.protected_modifer)
                    {
                        if (ev.CheckForBaseAccess(ev.entry_scope, this))
                            lst.Add(ss.WithRefreshedDescription().si);
                    }
                    else
                        lst.Add(ss.WithRefreshedDescription().si);
                    if (!ss.si.has_doc)
                        UnitDocCache.AddDescribeToComplete(ss);
                }
            }
            if (this.documentation != null && this.documentation.Contains("!#") && baseScope is CompiledScope)
                return lst.ToArray();
            if (baseScope != null)
            {
                lst.AddRange(baseScope.GetNamesAsInObject(ev));
            }
            if (implemented_interfaces != null && !(this is ArrayScope && (this as ArrayScope).IsMultiDynArray))
                foreach (TypeScope ts in implemented_interfaces)
                    lst.AddRange(ts.GetNamesAsInObject(ev));
            return lst.ToArray();
        }

        public virtual TypeScope[] GetIndexers()
        {
            if (indexers == null)
                return new TypeScope[0];
            if (indexers.Count > 0)
                return indexers.ToArray();
            if (baseScope != null) return baseScope.GetIndexers();
            else return indexers.ToArray();
        }

        public virtual TypeScope[] GetStaticIndexers()
        {
            if (static_indexers == null)
                return new TypeScope[0];
            if (static_indexers.Count > 0)
                return static_indexers.ToArray();
            if (baseScope != null) return baseScope.GetStaticIndexers();
            else return static_indexers.ToArray();
        }

        public virtual void AddIndexer(TypeScope ts, bool is_static)
        {
            if (indexers == null)
                indexers = new List<TypeScope>();
            if (static_indexers == null)
                static_indexers = new List<TypeScope>();
            if (!is_static)
                indexers.Add(ts);
            else
                static_indexers.Add(ts);
        }

        //poisk v classe, nadklassah i scope v kotorom klass opisan a takzhe vo vseh uses
        public override SymScope FindName(string name)
        {
            //SymScope sc = ht[name] as SymScope;
            SymScope sc = internal_find(name, true);
            if (sc != null) return sc;
            if (other_partials != null)
                foreach (TypeScope part in other_partials)
                {
                    sc = part.internal_find(name, true);
                    if (sc != null)
                        return sc;
                }
            if (baseScope != null) sc = baseScope.FindNameOnlyInType(name);
            if (sc != null) return sc;
            if (topScope != null) return topScope.FindName(name);
            return null;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            List<SymScope> names = internal_find_overloads(name, true);
            if (other_partials != null)
                foreach (TypeScope part in other_partials)
                {
                    names.AddRange(part.internal_find_overloads(name, true));
                }
            if (baseScope != null)
                names.AddRange(baseScope.FindOverloadNamesOnlyInType(name));
            if (topScope != null)
                names.AddRange(topScope.FindOverloadNames(name));
            return names;
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            //SymScope sc = ht[name] as SymScope;
            SymScope sc = internal_find(name, false);
            if (sc != null) return sc;
            if (other_partials != null)
                foreach (TypeScope part in other_partials)
                {
                    sc = part.internal_find(name, true);
                    if (sc != null)
                        return sc;
                }
            if (baseScope != null) sc = baseScope.FindNameOnlyInType(name);
            if (sc != null) return sc;
            if (topScope != null) return topScope.FindNameInAnyOrder(name);
            return null;
        }

        //poisk tolko v etom klasse
        public override SymScope FindNameOnlyInThisType(string name)
        {
            SymScope sc = null;
            if (original_type != null)
                return original_type.FindNameOnlyInThisType(name);
            if (name != null) 
                sc = internal_find(name, false);
            if (sc != null)
                return sc;
            if (other_partials != null)
                foreach (TypeScope part in other_partials)
                {
                    sc = part.internal_find(name, false);
                    if (sc != null)
                        return sc;
                }
            return null;
        }

        //poisk tolko v klasse i nadklassah
        public override SymScope FindNameOnlyInType(string name)
        {
            SymScope sc = null;
            if (name != null)
                sc = internal_find(name, false);
            if (sc != null)
                return sc;
            if (other_partials != null)
                foreach (TypeScope part in other_partials)
                {
                    sc = part.internal_find(name, false);
                    if (sc != null)
                        return sc;
                }
            if (sc == null && baseScope != null)
                sc = baseScope.FindNameOnlyInType(name);
            if (sc == null && implemented_interfaces != null)
                foreach (TypeScope ts in implemented_interfaces)
                {
                    if (ts != this)
                    sc = ts.FindNameOnlyInType(name);
                    if (sc != null)
                        break;
                }
            if (sc == null && original_type != null)
                return original_type.FindNameOnlyInType(name);
            if (sc != null && is_static && sc is ProcScope && (sc as ProcScope).IsConstructor())
                return null;
            return sc;
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            List<SymScope> names = internal_find_overloads(name, false);
            if (other_partials != null)
                foreach (TypeScope part in other_partials)
                {
                    names.AddRange(part.internal_find_overloads(name, false));
                }
            if (baseScope != null)
                names.AddRange(baseScope.FindOverloadNamesOnlyInType(name));
            if (implemented_interfaces != null)
                foreach (TypeScope ts in implemented_interfaces)
                {
                    names.AddRange(ts.FindOverloadNamesOnlyInType(name));
                }
            // Ranges inherit both IEnumerable and IEnumerable<T> through ICollection<T>.
            if (string.Equals(name, nameof(ParallelEnumerable.AsParallel), StringComparison.OrdinalIgnoreCase) &&
                names.Count > 1 && GetElementType() != null &&
                names.Any(n => n is CompiledMethodScope m && m.mi.DeclaringType == typeof(ParallelEnumerable) && m.mi.IsGenericMethod))
                names.RemoveAll(n => n is CompiledMethodScope m && m.mi.DeclaringType == typeof(ParallelEnumerable) && !m.mi.IsGenericMethod);
            return names;
        }

        public override void AddName(string name, SymScope sc)
        {
            /*if (name != null)
            ht[name] = sc;*/
            sc.si.name = name;
            if (members == null)
                members = new List<SymScope>();
            members.Add(sc);
        }

        public override string ToString()
        {
            return si.name;
        }

        public IProcScope FindExtensionMethod(string name)
        {
            List<ProcScope> meths = null;
            if (original_type != null)
                meths = original_type.GetExtensionMethods(name, original_type);
            else
                meths = GetExtensionMethods(name, this);
            if (meths != null && meths.Count > 0)
                return meths[0];
            return null;
        }
    }

    //	public class GenericInstanceScope : TypeScope, IGenericInstanceScope
    //	{
    //		public TypeScope actType;
    //		public List<TypeScope> gen_args;
    //		
    //		public GenericInstanceScope(TypeScope actType, List<TypeScope> gen_args)
    //		{
    //			this.actType = actType;
    //			this.gen_args = gen_args;
    //			CopyType();
    //		}
    //		
    //		private void CopyType()
    //		{
    //			actType = actType.GetInstance(List<TypeScope> gen_args);
    //		}
    //		
    //	}

    /*public class NamespaceTypeScope : SymScope, INamespaceTypeScope
    {
        private CompiledScope entry_type;

        public NamespaceTypeScope(CompiledScope entry_type)
        {
            this.entry_type = entry_type;
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.NamespaceTypeScope;
            }
        }

        public override SymScope FindName(string s)
        {
            return entry_type.FindName(s);
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            return entry_type.FindOverloadNames(name);
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return entry_type.FindOverloadNamesOnlyInType(name);
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return entry_type.FindNameOnlyInType(name);
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            return entry_type.FindName(name);
        }

        public override SymInfo[] GetNames()
        {
            return entry_type.GetStaticNames();
        }
    }*/

    public class NamespaceScope : SymScope, INamespaceScope
    {
        public string name;
        public CompiledScope entry_type;

        public NamespaceScope(string name)
        {
            this.name = name;
            this.si = new SymInfo(name, SymbolKind.Namespace, name);
            BuildDescription();
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.Namespace;
            }
        }

        public override void BuildDescription()
        {
            si.description = CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetDescription(this);
        }

#if PABCNET_MODERN
        private void AddIndexedTypes(List<SymInfo> syms)
        {
            foreach (var type in PascalABCCompiler.NetHelper.WpfTypeIndex.GetTypeNames(name))
            {
                if (IsHiddenName(type.Name)) continue;
                var (kind, prefix) = type.BaseName switch
                {
                    "Enum" => (SymbolKind.Enum, "enum "),
                    "ValueType" => (SymbolKind.Struct, "record "),
                    "MulticastDelegate" => (SymbolKind.Delegate, "sealed class "),
                    _ when type.Attributes.HasFlag(TypeAttributes.Interface) => (SymbolKind.Interface, "interface "),
                    _ when type.Attributes.HasFlag(TypeAttributes.Abstract | TypeAttributes.Sealed) =>
                        (SymbolKind.Class, "static class "),
                    _ when type.Attributes.HasFlag(TypeAttributes.Abstract) => (SymbolKind.Class, "abstract class "),
                    _ when type.Attributes.HasFlag(TypeAttributes.Sealed) => (SymbolKind.Class, "sealed class "),
                    _ => (SymbolKind.Class, "class ")
                };
                string label = type.Name, detail = prefix + label;
                if (type.Parameters != null)
                {
                    label += "<>";
                    detail += "<" + type.Parameters + ">";
                }
                syms.Add(new SymInfo(label, kind, detail));
            }
        }
#endif

        private SymInfo convertToDefaultNETNames(Type t, SymInfo si)
        {
            if (!t.IsPrimitive)
                return si;
            SymInfo new_si = new SymInfo(si);
            new_si.name = t.Name;
            return new_si;
        }

        public SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword)
        {
            List<SymInfo> syms = new List<SymInfo>();
            Type[] types = PascalABCCompiler.NetHelper.NetHelper.FindTypesInNamespace(name);
            string[] ns = PascalABCCompiler.NetHelper.NetHelper.FindSubNamespaces(name);
#if PABCNET_MODERN
            if (keyword != KeywordKind.Uses) AddIndexedTypes(syms);
#endif
            Hashtable ht = new Hashtable();
            if (keyword != KeywordKind.Uses)
                if (types != null)
                    foreach (Type t in types)
                    {
                        if (!t.IsNotPublic && !t.IsSpecialName && t.IsVisible && !IsHiddenName(t.Name) && !t.IsNested)
                        {
                            if (t.IsArray)
                                continue;
                            if (t.BaseType == typeof(MulticastDelegate))
                                //syms.Add(new CompiledScope(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Delegate, "delegate "+TypeUtility.GetTypeName(t) + "\n" + AssemblyDocCache.GetDocumentation(t)),t));
                                syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Delegate, null), t).WithRefreshedDescription().si);
                            else
                                if (t.IsClass)
                                    //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Type, "class "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                    syms.Add(convertToDefaultNETNames(t, TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Class, null), t).WithRefreshedDescription().si));
                                else if (t.IsInterface)
                                    //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Interface, "interface "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                    syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Interface, null), t).WithRefreshedDescription().si);
                                else if (t.IsEnum)
                                    //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Enum, "enum "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                    syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Enum, null), t).WithRefreshedDescription().si);
                                else if (t.IsValueType)
                                    //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Struct, "record "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                    syms.Add(convertToDefaultNETNames(t, TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Struct, null), t).WithRefreshedDescription().si));
                        }
                    }

            if (ns != null)
                foreach (string s in ns)
                {
                    if (!s.Contains(".") && !IsHiddenName(s))
                        syms.Add(new SymInfo(s, SymbolKind.Namespace, ""));
                }
            if (syms.Count != 0) return syms.ToArray();
            return null;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            List<SymScope> names = new List<SymScope>(0);
            SymScope ss = FindName(name);
            if (ss != null)
                names.Add(ss);
            return names;
        }

        public override SymScope FindName(string s)
        {
            string full_name = name + "." + s;
            bool is_ns = PascalABCCompiler.NetHelper.NetHelper.IsNetNamespace(full_name);
            if (is_ns)
            {
                return new NamespaceScope(full_name);
            }
            else
            {
                Type t = PascalABCCompiler.NetHelper.NetHelper.FindType(full_name);
                if (t == null) t = PascalABCCompiler.NetHelper.NetHelper.FindType(full_name + StringConstants.generic_params_infix + "1");
                if (t == null) t = PascalABCCompiler.NetHelper.NetHelper.FindType(full_name + StringConstants.generic_params_infix + "2");
                if (t != null)
                {
                    return TypeTable.get_compiled_type(new SymInfo(s, SymbolKind.Type, full_name), t);
                }
                else
                {
                    List<PascalABCCompiler.TreeConverter.SymbolInfo> sil = null;
                    if (entry_type != null)
                    {
                        t = PascalABCCompiler.NetHelper.NetHelper.FindType(entry_type.ctn.Namespace + "." + s);
                        if (t != null) return TypeTable.get_compiled_type(new SymInfo(s, SymbolKind.Type, entry_type.ctn.Namespace + "." + s), t);
                        else
                        {
                            object[] attrs = entry_type.ctn.GetCustomAttributes(false);
                            for (int j = 0; j < attrs.Length; j++)
                                if (attrs[j].GetType().Name == "$GlobAttr")
                                {
                                    sil = PascalABCCompiler.NetHelper.NetHelper.FindName(entry_type.ctn, s);
                                    if (sil != null) break;
                                }
                        }
                    }
                    if (sil != null)
                        switch (sil.FirstOrDefault().sym_info.semantic_node_type)
                        {
                            case semantic_node_type.compiled_function_node:
                                {
                                    CompiledMethodScope cms = new CompiledMethodScope(new SymInfo(s, SymbolKind.Method, s), (sil.FirstOrDefault().sym_info as compiled_function_node).method_info, entry_type, true);
                                    sil.RemoveAt(0);
                                    if (sil.Count() == 0)
                                        sil = null;
                                    CompiledMethodScope tmp = cms;
                                    SortedDictionary<int, List<CompiledMethodScope>> meths = new SortedDictionary<int, List<CompiledMethodScope>>();
                                    if (cms.acc_mod != access_modifer.internal_modifer && cms.acc_mod != access_modifer.private_modifer)
                                    {
                                        int par_num = cms.mi.GetParameters().Length;
                                        meths[par_num] = new List<CompiledMethodScope>();
                                        meths[par_num].Add(cms);
                                    }
                                    if (sil != null)
                                    {
                                        foreach(var si in sil)
                                        {
                                            if (si.access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && si.access_level != PascalABCCompiler.TreeConverter.access_level.al_private && si.sym_info.semantic_node_type == semantic_node_type.compiled_function_node)
                                            {
                                                tmp = new CompiledMethodScope(new SymInfo(s, SymbolKind.Method, s), (si.sym_info as compiled_function_node).method_info, entry_type);
                                                tmp.is_global = true;
                                                //tmp.nextProc = cms;
                                                //cms = tmp;
                                                int par_num = tmp.mi.GetParameters().Length;
                                                if (!meths.ContainsKey(par_num))
                                                    meths[par_num] = new List<CompiledMethodScope>();
                                                meths[par_num].Add(tmp);
                                            }
                                        }
                                    }
                                    bool beg = false;
                                    tmp = null;
                                    cms = null;
                                    foreach (List<CompiledMethodScope> lst in meths.Values)
                                    {
                                        foreach (CompiledMethodScope m in lst)
                                        {
                                            if (beg == false)
                                            {
                                                tmp = m;
                                                cms = tmp;
                                                beg = true;
                                            }
                                            else
                                            {
                                                tmp.nextProc = m;
                                                tmp = tmp.nextProc as CompiledMethodScope;
                                            }
                                        }
                                    }
                                    return cms;
                                }
                            case semantic_node_type.compiled_variable_definition:
                                if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private)
                                {
                                    CompiledFieldScope fld = new CompiledFieldScope(new SymInfo(s, SymbolKind.Field, s), (sil.FirstOrDefault().sym_info as compiled_variable_definition).compiled_field, entry_type, true);
                                    return fld;
                                }
                                break;
                            case semantic_node_type.compiled_class_constant_definition:
                                if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private)
                                {
                                    CompiledFieldScope fld = new CompiledFieldScope(new SymInfo(s, SymbolKind.Constant, s), (sil.FirstOrDefault().sym_info as compiled_class_constant_definition).field, entry_type, true);
                                    return fld;
                                }
                                break;
                        }
                }
                return null;
            }
        }

        public override bool IsEqual(SymScope ts)
        {
            if (ts is NamespaceScope)
                return string.Compare(this.name, (ts as NamespaceScope).name, true) == 0;
            return false;
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return FindName(name);
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return FindOverloadNames(name);
        }

        public override SymInfo[] GetNames()
        {
            List<SymInfo> syms = new List<SymInfo>();
            Type[] types = PascalABCCompiler.NetHelper.NetHelper.FindTypesInNamespace(name);
            string[] ns = PascalABCCompiler.NetHelper.NetHelper.FindSubNamespaces(name);
#if PABCNET_MODERN
            AddIndexedTypes(syms);
#endif
            Hashtable ht = new Hashtable();
            if (types != null)
                foreach (Type t in types)
                {
                    if (!t.IsNotPublic && !t.IsSpecialName && t.IsVisible && !IsHiddenName(t.Name) && !t.IsNested)
                    {
                        if (t.BaseType == typeof(MulticastDelegate))
                            //syms.Add(new CompiledScope(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Delegate, "delegate "+TypeUtility.GetTypeName(t) + "\n" + AssemblyDocCache.GetDocumentation(t)),t));
                            syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Delegate, null), t).WithRefreshedDescription().si);
                        else
                            if (t.IsClass)
                                //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Class, "class "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Class, null), t).WithRefreshedDescription().si);
                            else if (t.IsInterface)
                                //	syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Interface, "interface "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Interface, null), t).WithRefreshedDescription().si);
                            else if (t.IsEnum)
                                //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Enum, "enum "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Enum, null), t).WithRefreshedDescription().si);
                            else if (t.IsValueType)
                                //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Struct, "record "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Struct, null), t).WithRefreshedDescription().si);
                    }
                }

            if (ns != null)
                foreach (string s in ns)
                {
                    syms.Add(new SymInfo(s, SymbolKind.Namespace, ""));
                }
            return syms.ToArray();
            //return null;
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            List<SymInfo> syms = new List<SymInfo>();
            Type[] types = PascalABCCompiler.NetHelper.NetHelper.FindTypesInNamespace(name);
            string[] ns = PascalABCCompiler.NetHelper.NetHelper.FindSubNamespaces(name);
#if PABCNET_MODERN
            AddIndexedTypes(syms);
#endif
            Hashtable ht = new Hashtable();
            if (types != null)
                foreach (Type t in types)
                {
                    if (!t.IsNotPublic && !t.IsSpecialName && t.IsVisible && !IsHiddenName(t.Name))
                    {
                        if (t.BaseType == typeof(MulticastDelegate))
                            //syms.Add(new CompiledScope(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Delegate, "delegate "+TypeUtility.GetTypeName(t) + "\n" + AssemblyDocCache.GetDocumentation(t)),t));
                            syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Delegate, null), t).si);
                        else
                            if (t.IsClass)
                                //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Class, "class "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Class, null), t).si);
                            else if (t.IsInterface)
                                //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Interface, "interface "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Interface, null), t).si);
                            else if (t.IsEnum)
                                //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Enum, "enum "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Enum, null), t).si);
                            else if (t.IsValueType)
                                //syms.Add(new SymInfo(TypeUtility.GetShortTypeName(t), SymbolKind.Struct, "record "+TypeUtility.GetTypeName(t)+ "\n" +AssemblyDocCache.GetDocumentation(t)));
                                syms.Add(TypeTable.get_compiled_type(new SymInfo(null, SymbolKind.Struct, null), t).si);
                    }
                }

            return syms.ToArray();
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            return GetNames();
        }
    }

    public class CompiledScope : TypeScope, ICompiledTypeScope
    {
        public Type ctn;
        private TypeScope[] indices;
        private PropertyInfo default_property;
        private bool is_def_prop_searched = false;

        public CompiledScope(SymInfo si, Type ctn)
        {
            this.ctn = ctn;
            this.si = si;
            this.instances = new List<TypeScope>();
            if (ctn == null)
            {

            }
            if (ctn.BaseType != null)
                baseScope = TypeTable.get_compiled_type(ctn.BaseType);
            Type t = ctn.GetElementType();
            if (t == null && ctn == typeof(string))
                t = typeof(char);
            if (t != null)
            {
                elementType = TypeTable.get_compiled_type(t);
                is_def_prop_searched = true;
            }
            if (si.name == null)
                AssemblyDocCache.AddDescribeToComplete(this.si, ctn);
            this.si.name = CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetShortName(this);
            this.si.kind = get_kind();
            this.si.description = GetDescription();
            
            if (ctn.IsGenericType && !ctn.IsGenericTypeDefinition)
            {
                this.original_type = TypeTable.get_compiled_type(ctn.GetGenericTypeDefinition());
            }

            if (ctn.IsGenericType /*&& ctn.IsGenericTypeDefinition*/)
            {
                generic_params = new List<string>();
                foreach (Type gen_t in ctn.GetGenericArguments())
                {
                    generic_params.Add(gen_t.Name);
                }
            }
            if (ctn.GetInterfaces().Length > 0)
            {
                this.implemented_interfaces = new List<TypeScope>();
                foreach (Type intf in ctn.GetInterfaces())
                {
                    this.implemented_interfaces.Add(TypeTable.get_compiled_type(intf));
                }
            }
        }

        public ICompiledTypeScope[] GetCompiledGenericArguments()
        {
            List<ICompiledTypeScope> types = new List<ICompiledTypeScope>();
            foreach (Type t in ctn.GetGenericArguments())
                types.Add(TypeTable.get_compiled_type(t));
            return types.ToArray();
        }
       
        internal static TypeScope get_type_instance(Type t, List<TypeScope> generic_args)
        {
            if (t.IsGenericParameter)
            {
                if (t.GenericParameterPosition < generic_args.Count)
                    return generic_args[t.GenericParameterPosition];
                else if (generic_args.Count > 0)
                    return generic_args[0];
                else
                    return TypeTable.get_compiled_type(null, t);
            }
            if (t.IsArray)
                return new ArrayScope(get_type_instance(t.GetElementType(), generic_args),
                    t.GetArrayRank() > 1 ? new TypeScope[t.GetArrayRank()] : null);
            if (t.ContainsGenericParameters)
            {
                CompiledScope typ = new CompiledScope(new SymInfo(t.Name, SymbolKind.Type, t.Name), t);
                typ.generic_params = new List<string>();
                typ.original_type = TypeTable.get_compiled_type(new SymInfo(t.Name, SymbolKind.Type, t.Name), t);
                Type[] args = t.GetGenericArguments();
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i].IsGenericParameter)
                    {
                        if (args[i].GenericParameterPosition < generic_args.Count)
                        {
                            typ.generic_params.Add(generic_args[args[i].GenericParameterPosition].si.name);
                            typ.AddGenericInstanciation(generic_args[args[i].GenericParameterPosition]);
                        }
                        else if (i<generic_args.Count)
                        {
                            typ.generic_params.Add(generic_args[i].si.name);
                            typ.AddGenericInstanciation(generic_args[i]);
                        }
                    }
                    else
                    {
                        TypeScope ts = get_type_instance(args[i], generic_args);
                        typ.generic_params.Add(ts.si.name);
                        typ.AddGenericInstanciation(ts);
                    }
                }
                typ.si.description = typ.GetDescription();
                return typ;
            }
            return TypeTable.get_compiled_type(t);
        }

        /*public override ITypeScope ElementType
        {
            get
            {
                return GetElementType();
            }
        }*/

        public override bool IsStatic
        {
            get
            {
                return ctn.IsSealed && ctn.IsAbstract;
            }
        }

        public override bool IsGeneric
        {
            get
            {
                return original_type != null;
            }
        }

        public override bool IsDelegate
        {
            get
            {
                return ctn == PascalABCCompiler.NetHelper.NetHelper.MulticastDelegateType || ctn.BaseType == PascalABCCompiler.NetHelper.NetHelper.MulticastDelegateType;
            }
        }

        public override int Rank
        {
            get
            {
                return this.ctn.GetArrayRank();
            }
        }

        public override List<TypeScope> GetInstances()
        {
            if (this.instances.Count == 0 && ctn.IsGenericType && !ctn.IsGenericTypeDefinition)
            {
                foreach (Type inst_t in ctn.GetGenericArguments())
                    this.instances.Add(TypeTable.get_compiled_type(inst_t));
            }
            return base.GetInstances();
        }

        private SymbolKind get_kind()
        {
            if (ctn.BaseType == typeof(MulticastDelegate)) return SymbolKind.Delegate;
            if (ctn.IsClass) return SymbolKind.Class;
            if (ctn.IsInterface) return SymbolKind.Interface;
            if (ctn.IsEnum) return SymbolKind.Enum;
            if (ctn.IsValueType) return SymbolKind.Struct;
            return SymbolKind.Type;
        }

        public override TypeScope GenericTypeDefinition
        {
            get
            {
                if (this.ctn.IsGenericType)
                    return TypeTable.get_compiled_type(this.ctn.GetGenericTypeDefinition());
                return this;
            }
        }

        public override bool IsGenericParameter
        {
            get
            {
                return this.ctn.IsGenericParameter;
            }
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.CompiledType;
            }
        }

        public override bool IsArray
        {
            get
            {
                return ctn.IsArray;
            }
        }

        public override SymbolKind ElemKind
        {
            get
            {
                if (TypeUtility.IsStandType(ctn)) return SymbolKind.Type;
                if (ctn.IsClass) return SymbolKind.Class;
                if (ctn.IsEnum) return SymbolKind.Enum;
                if (ctn.IsValueType) return SymbolKind.Struct;
                if (ctn.IsInterface) return SymbolKind.Interface;
                return SymbolKind.Type;
            }
        }

        public override bool IsFinal
        {
            get
            {
                return ctn.IsSealed;
            }
        }

        public override bool IsAbstract
        {
            get
            {
                return ctn.IsAbstract;
            }
        }

        public Type CompiledType
        {
            get
            {
                return ctn;
            }
        }

        protected override TypeScope simpleGetInstance(List<TypeScope> gen_args)
        {
            return this.GetInstance(gen_args);
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            lock (CodeCompletionController.ModelSyncRoot)
                return GetInstanceCore(gen_args, exact);
        }

        private TypeScope GetInstanceCore(List<TypeScope> gen_args, bool exact)
        {
            if (!ctn.IsGenericType)
                return this;

            InstanceCreationContext info = new InstanceCreationContext(this, gen_args, exact);

            if (instance_cache.TryGetValue(info, out var instance))
            {
                return instance;
            }

            Type t = this.ctn;
            if (!ctn.IsGenericTypeDefinition)
                t = ctn.GetGenericTypeDefinition();
            else if (this.instances != null && this.instances.Count > 0)
            {
                if (this.instances.Count != ctn.GetGenericArguments().Length)
                {
                    Type t2 = PascalABCCompiler.NetHelper.NetHelper.FindType(this.ctn.Namespace + "." + this.ctn.Name.Substring(0, this.ctn.Name.IndexOf('`')) + "`" + this.instances.Count);
                    if (t2 != null)
                        t = t2;
                }
                
            }
            else if (gen_args.Count != ctn.GetGenericArguments().Length)
            {
                Type t2 = PascalABCCompiler.NetHelper.NetHelper.FindType(this.ctn.Namespace + "." + this.ctn.Name.Substring(0, this.ctn.Name.IndexOf('`')) + "`" + gen_args.Count);
                if (t2 != null)
                    t = t2;
            }
            CompiledScope sc = new CompiledScope(new SymInfo(si.name, si.kind, si.description), t);
            sc.generic_params = new List<string>();
            sc.instances = new List<TypeScope>();
            sc.original_type = this;
            if (this.instances != null && this.instances.Count > 0)
                for (int i = 0; i < this.instances.Count; i++)
                {
                    if (this.instances[i] is UnknownScope || this.instances[i] is TemplateParameterScope)
                    {
                        List<TypeScope> lst = new List<TypeScope>();
                        TypeScope ts = gen_args[Math.Min(i, gen_args.Count - 1)];
                        if (ts.instances != null && ts.instances.Count > 0 && !exact)
                        {
                            List<string> template_args = ts.original_type.generic_params;
                            int ind = template_args.IndexOf(this.instances[i].name);
                            if (ind != -1)
                            {
                                sc.instances.Add(ts.instances[ind]);
                                sc.generic_params.Add(ts.generic_params[ind]);
                                continue;
                            }
                        }
                        lst.Add(gen_args[Math.Min(i, gen_args.Count - 1)]);
                        if (lst[0].instances != null && lst[0].instances.Count > 0)
                            lst[0] = lst[0].instances[Math.Min(i, lst[0].instances.Count - 1)];
                        if (exact)
                            sc.instances.Add(gen_args[Math.Min(i, gen_args.Count - 1)]);
                        else
                            sc.instances.Add(this.instances[i].GetInstance(lst));
                        if (i < gen_args.Count)
                            sc.generic_params.Add(gen_args[i].si.name);
                    }
                    else
                    {
                        if (this.instances[i].instances != null && this.instances[i].instances.Count > 0 && i < gen_args.Count && gen_args[i].elementType != null)
                        {
                            List<TypeScope> lst = new List<TypeScope>();
                            lst.Add(gen_args[i].elementType);
                            sc.instances.Add(this.instances[i].GetInstance(lst));
                            if (i < gen_args.Count)
                                sc.generic_params.Add(gen_args[i].elementType.si.name);
                        }
                        else
                        {
                            if (i < gen_args.Count && gen_args[i] != null)
                                sc.generic_params.Add(gen_args[i].si.name);
                            if (this.instances[i].original_type == null && !(this.instances[i].elementType is TemplateParameterScope))
                            {
                                if (exact)
                                    sc.instances.Add(gen_args[Math.Min(i, gen_args.Count - 1)]);
                                else
                                    sc.instances.Add(this.instances[i]);
                            }
                                
                            else
                                sc.instances.Add(this.instances[i].GetInstance(gen_args));
                        }

                    }
                }
            else
                for (int i = 0; i < gen_args.Count; i++)
                {
                    if (gen_args[i] == null)
                        continue;
                    if (i < gen_args.Count)
                        sc.generic_params.Add(gen_args[i].si.name);
                    sc.instances.Add(gen_args[i]);
                }
            sc.implemented_interfaces = new List<TypeScope>();
            if (this.implemented_interfaces != null)
                for (int i = 0; i < this.implemented_interfaces.Count; i++)
                    sc.implemented_interfaces.Add(this.implemented_interfaces[i].GetInstance(gen_args));
            sc.si.description = sc.GetDescription();

            instance_cache[info] = sc;

            return sc;
        }

        private void get_default_property()
        {
            PropertyInfo[] pis = ctn.GetProperties();
            is_def_prop_searched = true;
            for (int i = 0; i < pis.Length; i++)
            {
                ParameterInfo[] prms = pis[i].GetIndexParameters();
                if (prms.Length > 0)
                {
                    default_property = pis[i];
                    if (generic_params != null && default_property.PropertyType.IsGenericParameter)
                    {
                        elementType = instances[default_property.PropertyType.GenericParameterPosition];
                    }
                    else
                        elementType = TypeTable.get_compiled_type(pis[i].PropertyType);
                    break;
                }
            }
        }

        public override string GetFullName()
        {
            //return ctn.FullName;
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetSimpleDescription(this);
        }

        public override List<ProcScope> GetOverridableMethods()
        {
            List<ProcScope> syms = new List<ProcScope>();
            MemberInfo[] mis = ctn.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
            if (ctn.IsInterface)
            {
                List<MemberInfo> mems = new List<MemberInfo>();
                mems.AddRange(mis);
                Type[] tt = ctn.GetInterfaces();
                foreach (Type t in tt)
                    mems.AddRange(t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy));
                mis = mems.ToArray();
            }
            foreach (MemberInfo mi in mis)
                if (!IsHiddenName(mi.Name))
                    switch (mi.MemberType)
                    {
                        case MemberTypes.Method: if (!(mi as MethodInfo).IsStatic)
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);
                                CompiledMethodScope member = new CompiledMethodScope(si2, mi as MethodInfo, this);
                                si2 = member.si;
                                if ((mi as MethodInfo).IsVirtual && !(mi as MethodInfo).IsFinal)
                                {
                                    if (si2.acc_mod == access_modifer.protected_modifer)
                                    {
                                        syms.Add((ProcScope)member.WithRefreshedDescription());
                                    }
                                    else if (si2.acc_mod != access_modifer.private_modifer && si2.acc_mod != access_modifer.internal_modifer)
                                        syms.Add((ProcScope)member.WithRefreshedDescription());
                                }
                            }
                            break;
                    }
            return syms;
        }

        public override List<ProcScope> GetAbstractMethods()
        {
            List<ProcScope> syms = new List<ProcScope>();
            MemberInfo[] mis = ctn.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
            if (ctn.IsInterface)
            {
                List<MemberInfo> mems = new List<MemberInfo>();
                mems.AddRange(mis);
                Type[] tt = ctn.GetInterfaces();
                foreach (Type t in tt)
                    mems.AddRange(t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy));
                mis = mems.ToArray();
            }
            foreach (MemberInfo mi in mis)
                if (!IsHiddenName(mi.Name))
                    switch (mi.MemberType)
                    {
                        case MemberTypes.Method: if (!(mi as MethodInfo).IsStatic)
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);
                                CompiledMethodScope member = new CompiledMethodScope(si2, mi as MethodInfo, this);
                                si2 = member.si;
                                if ((mi as MethodInfo).IsAbstract || (ctn.IsInterface && (mi as MethodInfo).DeclaringType == ctn))
                                {
                                    if (si2.acc_mod == access_modifer.protected_modifer)
                                    {
                                        syms.Add((ProcScope)member.WithRefreshedDescription());
                                    }
                                    else if (si2.acc_mod != access_modifer.private_modifer && si2.acc_mod != access_modifer.internal_modifer)
                                        syms.Add((ProcScope)member.WithRefreshedDescription());
                                }
                            }
                            break;
                    }
            return syms;
        }

        public override List<TypeScope> GetAllImplementedInterfaces()
        {
            // Здесь все сразу записаны в поле, поскольку так работает GetInterfaces() из .NET
            if (implemented_interfaces != null)
                return implemented_interfaces.ToList();
            
            return new List<TypeScope>();
        }

        private void AddIndexers()
        {
            List<TypeScope> indexers = new List<TypeScope>();
            if (ctn.IsArray)
            {
                /*Type t = ctn.GetElementType();
                while (t != null)
                {
                    indexers.Add(new CompiledScope(new SymInfo(t.Name, SymbolKind.Type,t.FullName),t));
                    t = t.GetElementType();
                }*/
                Type t = typeof(int);
                indexers.Add(TypeTable.get_compiled_type(t));
            }
            else
            {
                if (!is_def_prop_searched) get_default_property();
                if (default_property != null)
                {
                    ParameterInfo[] pis = default_property.GetIndexParameters();
                    for (int i = 0; i < pis.Length; i++)
                    {
                        if (generic_params != null && pis[i].ParameterType.IsGenericParameter)
                        {
                            indexers.Add(instances[pis[i].ParameterType.GenericParameterPosition]);
                        }
                        else
                            indexers.Add(TypeTable.get_compiled_type(pis[i].ParameterType));
                    }
                }
            }
            indices = indexers.ToArray();
        }

        public override TypeScope[] GetIndexers()
        {
            if (indices == null) AddIndexers();
            return indices;
        }

        public override void ClearInstances()
        {
            if (instances != null)
                instances.Clear();
        }

        public override bool IsConvertable(TypeScope ts, bool strong = false)
        {
            CompiledScope cs = ts as CompiledScope;
            if (ts == null)
                return true;
            if (ts is NullTypeScope && !ctn.IsValueType)
                return true;
            if (cs == null)
                if (ts is TypeSynonim)
                    return this.IsConvertable((ts as TypeSynonim).actType, strong);
                else
                    if (ts is ShortStringScope && ctn == typeof(string))
                    return true;
                else
                {
                    if (ts is UnknownScope)
                        return true;
                    else if (ts is TemplateParameterScope)
                        return true;
                    else if (ts is ProcType)
                    {
                        ProcType pt = ts as ProcType;
                        MethodInfo invoke_meth = this.ctn.GetMethod("Invoke");
                        if (invoke_meth == null)
                        {
                            if (this.ctn == typeof(Delegate))
                                return true;
                            return false;
                        }
                        if (pt.target.parameters == null)
                            if (invoke_meth.GetParameters().Length > 0)
                                return false;
                        if (pt.target.parameters != null && pt.target.parameters.Count != invoke_meth.GetParameters().Length)
                            return false;
                        ParameterInfo[] parameters = invoke_meth.GetParameters();
                        for (int i = 0; i < parameters.Length; i++)
                        {
                            CompiledScope param_cs = TypeTable.get_compiled_type(null, parameters[i].ParameterType);
                            if (!(pt.target.parameters[i].sc is TypeScope) || !param_cs.IsConvertable(pt.target.parameters[i].sc as TypeScope, strong))
                                return false;
                        }
                        return CompiledScope.get_type_instance(invoke_meth.ReturnType, new List<TypeScope>()).IsConvertable(pt.target.return_type);
                    }
                    else
                        return false;
                }
            if (this.ctn == cs.ctn)
                return true;
            if (cs.ctn.IsByRef && this.ctn == cs.ctn.GetElementType())
                return true;
            if (this.ctn.IsSubclassOf(cs.ctn))
                return true;
            if (implemented_interfaces != null)
                foreach (TypeScope interf in implemented_interfaces)
                    if (interf.IsEqual(ts))
                        return true;
            TypeCode code1 = Type.GetTypeCode(this.ctn);
            TypeCode code2 = Type.GetTypeCode(cs.ctn);
            bool left = false;
            bool right = false;
            switch (code1)
            {
                case TypeCode.Boolean:
                case TypeCode.Byte:
                case TypeCode.Char:
                case TypeCode.Double:
                case TypeCode.Int16:
                case TypeCode.Int32:
                case TypeCode.Int64:
                case TypeCode.Object:
                case TypeCode.SByte:
                case TypeCode.Single:
                case TypeCode.String:
                case TypeCode.UInt16:
                case TypeCode.UInt32:
                case TypeCode.UInt64:
                    left = true;
                    break;
            }
            switch (code2)
            {
                case TypeCode.Boolean:
                case TypeCode.Byte:
                case TypeCode.Char:
                case TypeCode.Double:
                case TypeCode.Int16:
                case TypeCode.Int32:
                case TypeCode.Int64:
                case TypeCode.Object:
                case TypeCode.SByte:
                case TypeCode.Single:
                case TypeCode.String:
                case TypeCode.UInt16:
                case TypeCode.UInt32:
                case TypeCode.UInt64:
                    right = true;
                    break;
            }
            if (left && right)
            {
                type_compare tc = PascalABCCompiler.TreeRealization.type_table.compare_types(
                    compiled_type_node.get_type_node(this.ctn),
                    compiled_type_node.get_type_node(cs.ctn));
                if (tc == type_compare.less_type)
                {
                    if (code1 != TypeCode.String && code1 != TypeCode.Object)
                        if (code1 == TypeCode.Double && code2 != TypeCode.Single)
                            return false;
                        else if (strong && code1 == TypeCode.Char && code2 != TypeCode.Char && code2 != TypeCode.String)
                            return false;
                        else
                            return true;
                }
                if (cs.ctn.IsGenericParameter || this.ctn.IsGenericParameter)
                    return true;
                if (!strong && tc == type_compare.greater_type && this.ctn.IsPrimitive && cs.ctn.IsPrimitive)
                {
                    if (code1 != TypeCode.Double && code2 != TypeCode.Single)
                        return true;
                }
                return tc == type_compare.less_type;
            }
            else
            {
                List<SymScope> conv1 = this.FindOverloadNamesOnlyInType("op_Implicit");
                List<SymScope> conv2 = cs.FindOverloadNamesOnlyInType("op_Implicit");
                if (conv1.Count > 0)
                {
                    for (int i = 0; i < conv1.Count; i++)
                        if (conv1[i] is ProcScope)
                        {
                            ProcScope ps = conv1[i] as ProcScope;
                            if (ps.parameters != null && ps.parameters.Count > 0 && ps.parameters[0].sc == cs)
                                return true;
                        }
                }
                else if (conv2.Count > 0)
                {
                    for (int i = 0; i < conv2.Count; i++)
                        if (conv2[i] is ProcScope)
                        {
                            ProcScope ps = conv2[i] as ProcScope;
                            if (ps.parameters != null && ps.parameters.Count > 0 && ps.parameters[0].sc == cs)
                                return true;
                        }
                }
            }
            return false;
        }

        public override bool IsEqual(SymScope ts)
        {
            CompiledScope cs = ts as CompiledScope;
            if (cs == null)
                if (ts is TypeSynonim) return this.IsEqual((ts as TypeSynonim).actType);
                else return false;
            return this.ctn == cs.ctn;
        }

        public override void AddIndexer(TypeScope ts, bool is_static)
        {

        }

        public override string GetDescription()
        {
            return CodeCompletionController.CurrentLanguage?.LanguageIntellisenseSupport.GetDescription(this);
        }

        public override SymInfo[] GetNames(ExpressionVisitor ev, KeywordKind keyword, bool called_in_base)
        {
            List<SymInfo> syms = new List<SymInfo>();
            if (!CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IncludeDotNetEntities)
                return syms.ToArray();
            MemberInfo[] mis = ctn.GetMembers(BindingFlags.Public | BindingFlags.NonPublic |/*BindingFlags.Instance|*/BindingFlags.Static | BindingFlags.FlattenHierarchy);
            List<MemberInfo> constrs = new List<MemberInfo>();
            //constrs.AddRange(ctn.GetNestedTypes(BindingFlags.Public));
            //if (ctn != typeof(object))
            ConstructorInfo[] cis = ctn.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (ConstructorInfo ci in cis)
                if (!called_in_base)
                    constrs.Add(ci);
                else if (ci.GetParameters().Length > 0)
                    constrs.Add(ci);
            constrs.AddRange(mis);
            //constrs.AddRange(PascalABCCompiler.NetHelper.NetHelper.GetExtensionMethods(ctn));
            mis = constrs.ToArray();
            if (ctn.IsInterface)
            {
                return syms.ToArray();
            }
            foreach (MemberInfo mi in mis)
                if (!IsHiddenName(mi.Name))
                    switch (mi.MemberType)
                    {
                        case MemberTypes.Method: if (!(mi as MethodInfo).IsSpecialName && (mi as MethodInfo).IsStatic)
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);

                                AddSymInfoWithAccessCheck(syms, new CompiledMethodScope(si2, mi as MethodInfo, this).si, ev);
                            }
                            break;
                        case MemberTypes.Field:
                            {
                                if (!(mi as FieldInfo).IsSpecialName && (mi as FieldInfo).IsStatic)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Field, null);
                                    if ((mi as FieldInfo).IsLiteral) si2.kind = SymbolKind.Constant;

                                    AddSymInfoWithAccessCheck(syms, new CompiledFieldScope(si2, mi as FieldInfo, this).si, ev);
                                }
                            }
                            break;
                        case MemberTypes.Constructor:
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);

                                AddSymInfoWithAccessCheck(syms, new CompiledConstructorScope(si2, mi as ConstructorInfo, this).si, ev);
                            }
                            break;
                        case MemberTypes.Property:
                            {
                                PropertyInfo pi = mi as PropertyInfo;
                                if (pi.GetGetMethod(true) != null && pi.GetGetMethod(true).IsStatic)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Property, null);

                                    AddSymInfoWithAccessCheck(syms, new CompiledPropertyScope(si2, mi as PropertyInfo, this).si, ev);
                                }
                            }
                            break;
                        case MemberTypes.Event:
                            {
                                MethodInfo acc_mi = (mi as EventInfo).GetAddMethod(true);
                                if (acc_mi != null && acc_mi.IsStatic)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Event, null);

                                    AddSymInfoWithAccessCheck(syms, new CompiledEventScope(si2, mi as EventInfo, this).si, ev);
                                }
                            }
                            break;
                        case MemberTypes.NestedType:
                            {
                                if ((mi as Type).IsNestedPublic)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Type, null);

                                    AddSymInfoWithAccessCheck(syms, TypeTable.get_compiled_type(si2, mi as Type).si, ev);
                                }
                            }
                            break;
                    }
            return syms.ToArray();
        }

        public override ProcScope GetConstructor()
        {
            ConstructorInfo[] constrs = ctn.GetConstructors();
            ProcScope ps = null;
            ProcScope tmp = null;
            if (constrs.Length > 0)
            {
                ps = new CompiledConstructorScope(new SymInfo("constructor", SymbolKind.Method, "constructor"), constrs[0], this);
                tmp = ps;
            }
            for (int i = 1; i < constrs.Length; i++)
            {
                tmp.nextProc = new CompiledConstructorScope(new SymInfo("constructor", SymbolKind.Method, "constructor"), constrs[i], this);
                tmp = tmp.nextProc;
            }
            return ps;
        }

        public override List<ProcScope> GetConstructors(bool search_in_base)
        {
            ConstructorInfo[] constrs = ctn.GetConstructors();
            ProcScope ps = null;
            ProcScope tmp = null;
            List<ProcScope> names = new List<ProcScope>();
            if (constrs.Length > 0)
            {
                ps = new CompiledConstructorScope(new SymInfo("constructor", SymbolKind.Method, "constructor"), constrs[0], this);
                names.Add(ps);
                tmp = ps;
            }
            for (int i = 1; i < constrs.Length; i++)
            {
                tmp.nextProc = new CompiledConstructorScope(new SymInfo("constructor", SymbolKind.Method, "constructor"), constrs[i], this);
                names.Add(tmp.nextProc);
                tmp = tmp.nextProc;
            }
            return names;
        }

        public SymInfo[] GetStaticNames()
        {
            List<SymInfo> syms = new List<SymInfo>();
            if (!CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IncludeDotNetEntities)
                return syms.ToArray();
            MemberInfo[] mis = ctn.GetMembers(BindingFlags.Public | BindingFlags.NonPublic |/*BindingFlags.Instance|*/BindingFlags.Static | BindingFlags.FlattenHierarchy);

            if (ctn.IsInterface)
            {
                return syms.ToArray();
            }
            foreach (MemberInfo mi in mis)
                if (!IsHiddenName(mi.Name))
                    switch (mi.MemberType)
                    {
                        case MemberTypes.Method: if (!(mi as MethodInfo).IsSpecialName && (mi as MethodInfo).IsStatic)
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);
                                CompiledMethodScope member = new CompiledMethodScope(si2, mi as MethodInfo, this);
                                si2 = member.si;
                                if (si2.acc_mod != access_modifer.private_modifer && si2.acc_mod != access_modifer.internal_modifer)
                                    syms.Add(si2);
                            }
                            break;
                        case MemberTypes.Field:
                            {
                                if (!(mi as FieldInfo).IsSpecialName && (mi as FieldInfo).IsStatic)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Field, null);
                                    if ((mi as FieldInfo).IsLiteral) si2.kind = SymbolKind.Constant;
                                    si2 = new CompiledFieldScope(si2, mi as FieldInfo, this).si;
                                    if (si2.acc_mod != access_modifer.private_modifer && si2.acc_mod != access_modifer.internal_modifer)
                                        syms.Add(si2);
                                }
                            }
                            break;
                        case MemberTypes.Constructor:
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);
                                CompiledConstructorScope member = new CompiledConstructorScope(si2, mi as ConstructorInfo, this);
                                si2 = member.si;
                                if (si2.acc_mod != access_modifer.private_modifer && si2.acc_mod != access_modifer.internal_modifer)
                                    syms.Add(si2);
                            }
                            break;
                        case MemberTypes.Property:
                            {
                                PropertyInfo pi = mi as PropertyInfo;
                                if (pi.GetGetMethod(true) != null && pi.GetGetMethod(true).IsStatic)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Property, null);
                                    si2 = new CompiledPropertyScope(si2, mi as PropertyInfo, this).si;
                                    if (si2.acc_mod != access_modifer.private_modifer && si2.acc_mod != access_modifer.internal_modifer)
                                        syms.Add(si2);
                                }
                            }
                            break;
                        case MemberTypes.Event:
                            {
                                MethodInfo acc_mi = (mi as EventInfo).GetAddMethod(true);
                                if (acc_mi != null && acc_mi.IsStatic)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Event, null);
                                    si2 = new CompiledEventScope(si2, mi as EventInfo, this).si;
                                    syms.Add(si2);
                                    if (si2.acc_mod != access_modifer.private_modifer && si2.acc_mod != access_modifer.internal_modifer)
                                        syms.Add(si2);
                                }
                            }
                            break;
                        case MemberTypes.NestedType:
                            {
                                if ((mi as Type).IsNestedPublic)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Type, null);
                                    CompiledScope member = TypeTable.get_compiled_type(si2, mi as Type);
                                    si2 = member.si;
                                    syms.Add(si2);
                                }
                            }
                            break;
                    }
            return syms.ToArray();
        }

        // IEnumerator<T>.Current hides IEnumerator.Current.
        internal PropertyInfo HidingInterfaceProperty(PropertyInfo property)
        {
            if (!ctn.IsInterface || property.DeclaringType == ctn || property.GetIndexParameters().Length != 0)
                return null;
            return ctn.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .FirstOrDefault(p => p.Name == property.Name && p.GetIndexParameters().Length == 0);
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            List<SymInfo> syms = new List<SymInfo>();
            if (!CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IncludeDotNetEntities)
                return syms.ToArray();
            MemberInfo[] mis = ctn.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
            List<MemberInfo> members = new List<MemberInfo>();
            members.AddRange(mis);
            IEnumerable<MemberInfo> en = PascalABCCompiler.NetHelper.NetHelper.GetExtensionMethods(ctn);
            members.AddRange(ExtensionMethodApplicability.Filter(this, en));
            mis = members.ToArray();
            if (ctn.IsInterface)
            {
                List<MemberInfo> mems = new List<MemberInfo>();
                mems.AddRange(mis);
                mems.AddRange(typeof(object).GetMembers(BindingFlags.Public | BindingFlags.Instance));
                Type[] types = ctn.GetInterfaces();
                foreach (Type t in types)
                    mems.AddRange(t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy));
                mis = mems.ToArray();
            }
            foreach (MemberInfo mi in mis)
                if (!IsHiddenName(mi.Name))
                {
                    switch (mi.MemberType)
                    {
                        case MemberTypes.Method:
                            if (!(mi as MethodInfo).IsSpecialName)
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);

                                var method = new CompiledMethodScope(si2, mi as MethodInfo, this);
                                AddSymInfoWithAccessCheck(syms,
                                    method.IsExtension ? method.GetExtensionCompletionInfo(this) : method.si, ev);
                            }
                            break;
                        case MemberTypes.Field:
                            {
                                if (!(mi as FieldInfo).IsSpecialName)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Field, null);
                                    if ((mi as FieldInfo).IsLiteral) si2.kind = SymbolKind.Constant;
                                    AddSymInfoWithAccessCheck(syms, new CompiledFieldScope(si2, mi as FieldInfo, this).si, ev);
                                }
                            }
                            break;
                        case MemberTypes.Property:
                            {
                                if (HidingInterfaceProperty((PropertyInfo)mi) != null)
                                    break;
                                SymInfo si2 = new SymInfo(null, SymbolKind.Property, null);

                                AddSymInfoWithAccessCheck(syms, new CompiledPropertyScope(si2, mi as PropertyInfo, this).si, ev);
                            }
                            break;
                        case MemberTypes.Event:
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Event, null);

                                AddSymInfoWithAccessCheck(syms, new CompiledEventScope(si2, mi as EventInfo, this).si, ev);
                            }
                            break;
                    }

                    
                }
                    
            if (implemented_interfaces != null && false)
            {
                foreach (TypeScope ts in implemented_interfaces)
                    syms.AddRange(ts.GetNamesAsInObject(ev));
            }
            return syms.ToArray();
        }

        private void AddSymInfoWithAccessCheck(List<SymInfo> syms, SymInfo si, ExpressionVisitor ev)
        {
            if (si.acc_mod == access_modifer.protected_modifer)
            {
                if (ev.CheckForBaseAccess(ev.entry_scope, this))
                    syms.Add(si);
            }
            else if (si.acc_mod != access_modifer.private_modifer && si.acc_mod != access_modifer.internal_modifer)
                syms.Add(si);
        }

        public override SymInfo[] GetNamesAsInBaseClass(ExpressionVisitor ev, bool is_static)
        {
            List<SymInfo> syms = new List<SymInfo>();
            if (!CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IncludeDotNetEntities)
                return syms.ToArray();
            MemberInfo[] mis = ctn.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy);
            if (ctn.IsInterface)
            {
                List<MemberInfo> mems = new List<MemberInfo>();
                mems.AddRange(mis);
                mems.AddRange(typeof(object).GetMembers());
                Type[] types = ctn.GetInterfaces();
                foreach (Type t in types)
                    mems.AddRange(t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy));
                mis = mems.ToArray();
            }
            if (!is_static)
            {
                foreach (MemberInfo mi in mis)
                    if (!IsHiddenName(mi.Name))
                    {
                        switch (mi.MemberType)
                        {
                            case MemberTypes.Method: if (!(mi as MethodInfo).IsSpecialName && ((mi as MethodInfo).IsPublic || (mi as MethodInfo).IsFamily))
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);
                                    si2 = new CompiledMethodScope(si2, mi as MethodInfo, this).si;
                                    syms.Add(si2);
                                }
                                break;
                            case MemberTypes.Field:
                                {
                                    if (!(mi as FieldInfo).IsSpecialName && ((mi as FieldInfo).IsPublic || (mi as FieldInfo).IsFamily))
                                    {
                                        SymInfo si2 = new SymInfo(null, SymbolKind.Field, null);
                                        if ((mi as FieldInfo).IsLiteral) si2.kind = SymbolKind.Constant;
                                        si2 = new CompiledFieldScope(si2, mi as FieldInfo, this).si;
                                        syms.Add(si2);
                                    }
                                    //syms.Add(new SymInfo(mi.Name,SymbolKind.Field,mi.Name)); break;
                                }
                                break;
                            case MemberTypes.Property:
                                {
                                    PropertyInfo pi = mi as PropertyInfo;
                                    MethodInfo acc_mi = pi.GetGetMethod(true);
                                    if (acc_mi != null && (acc_mi.IsPublic || acc_mi.IsFamily))
                                    {
                                        SymInfo si2 = new SymInfo(null, SymbolKind.Property, null);
                                        si2 = new CompiledPropertyScope(si2, mi as PropertyInfo, this).si;
                                        syms.Add(si2);
                                    }
                                    //syms.Add(new SymInfo(mi.Name,SymbolKind.Property,mi.Name));
                                }
                                break;
                            case MemberTypes.Event:
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Event, null);
                                    si2 = new CompiledEventScope(si2, mi as EventInfo, this).si;
                                    syms.Add(si2);
                                    //syms.Add(new SymInfo(mi.Name,SymbolKind.Event,mi.Name));
                                }
                                break;
                            case MemberTypes.Constructor:
                                if (((mi as ConstructorInfo).IsPublic || (mi as ConstructorInfo).IsFamily))
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);
                                    si2 = new CompiledConstructorScope(si2, mi as ConstructorInfo, this).si;
                                    syms.Add(si2);
                                }
                                break;
                        }
                    }
            }
            else
                foreach (MemberInfo mi in mis)
                    switch (mi.MemberType)
                    {
                        case MemberTypes.Method: if (!((mi as MethodInfo).IsSpecialName) && (mi as MethodInfo).IsStatic && (mi as MethodInfo).IsPublic || (mi as MethodInfo).IsFamily)
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);
                                si2 = new CompiledMethodScope(si2, mi as MethodInfo, this).si;
                                syms.Add(si2);
                            }
                            break;
                        case MemberTypes.Field:
                            {
                                if ((mi as FieldInfo).IsStatic && !(mi as FieldInfo).IsSpecialName && (mi as FieldInfo).IsPublic || (mi as FieldInfo).IsFamily)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Field, null);
                                    if ((mi as FieldInfo).IsLiteral) si2.kind = SymbolKind.Constant;
                                    si2 = new CompiledFieldScope(si2, mi as FieldInfo, this).si;
                                    syms.Add(si2);
                                }
                                //syms.Add(new SymInfo(mi.Name,SymbolKind.Field,mi.Name)); break;
                            }
                            break;
                        case MemberTypes.Property:
                            {
                                PropertyInfo pi = mi as PropertyInfo;
                                MethodInfo acc_mi = pi.GetGetMethod(true);
                                if (acc_mi != null && acc_mi.IsStatic && (acc_mi.IsFamily || acc_mi.IsPublic))
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Property, null);
                                    si2 = new CompiledPropertyScope(si2, mi as PropertyInfo, this).si;
                                    syms.Add(si2);
                                }
                                //syms.Add(new SymInfo(mi.Name,SymbolKind.Property,mi.Name));
                            }
                            break;
                        case MemberTypes.Event:
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Event, null);
                                si2 = new CompiledEventScope(si2, mi as EventInfo, this).si;
                                syms.Add(si2);
                                //syms.Add(new SymInfo(mi.Name,SymbolKind.Event,mi.Name));
                            }
                            break;
                    }
            return syms.ToArray();
        }

        public override SymInfo[] GetNames()
        {
            List<SymInfo> syms = new List<SymInfo>();
            if (!CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IncludeDotNetEntities)
                return syms.ToArray();
            MemberInfo[] mis = ctn.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy);
            if (ctn.IsInterface)
            {
                List<MemberInfo> mems = new List<MemberInfo>();
                mems.AddRange(mis);
                mems.AddRange(typeof(object).GetMembers());
                Type[] types = ctn.GetInterfaces();
                foreach (Type t in types)
                    mems.AddRange(t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy));
                mis = mems.ToArray();
            }
            if (si.kind != SymbolKind.Type)
            {
                foreach (MemberInfo mi in mis)
                    if (!IsHiddenName(mi.Name))
                        switch (mi.MemberType)
                        {
                            case MemberTypes.Method: if (!(mi as MethodInfo).IsSpecialName)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);
                                    si2 = new CompiledMethodScope(si2, mi as MethodInfo, this).si;
                                    syms.Add(si2);
                                }
                                break;
                            case MemberTypes.Field:
                                {
                                    if (!(mi as FieldInfo).IsSpecialName)
                                    {
                                        SymInfo si2 = new SymInfo(null, SymbolKind.Field, null);
                                        if ((mi as FieldInfo).IsLiteral) si2.kind = SymbolKind.Constant;
                                        si2 = new CompiledFieldScope(si2, mi as FieldInfo, this).si;
                                        syms.Add(si2);
                                    }
                                    //syms.Add(new SymInfo(mi.Name,SymbolKind.Field,mi.Name)); break;
                                }
                                break;
                            case MemberTypes.Property:
                                {
                                    PropertyInfo pi = mi as PropertyInfo;
                                    MethodInfo acc_mi = pi.GetGetMethod(true);
                                    if (acc_mi != null && !acc_mi.IsStatic)
                                    {
                                        SymInfo si2 = new SymInfo(null, SymbolKind.Property, null);
                                        si2 = new CompiledPropertyScope(si2, mi as PropertyInfo, this).si;
                                        syms.Add(si2);
                                    }
                                    //syms.Add(new SymInfo(mi.Name,SymbolKind.Property,mi.Name));
                                }
                                break;
                            case MemberTypes.Event:
                                {
                                    MethodInfo acc_mi = (mi as EventInfo).GetAddMethod(true);
                                    if (acc_mi.IsPublic && !acc_mi.IsStatic)
                                    {
                                        SymInfo si2 = new SymInfo(null, SymbolKind.Event, null);
                                        si2 = new CompiledEventScope(si2, mi as EventInfo, this).si;
                                        syms.Add(si2);
                                    }
                                    //syms.Add(new SymInfo(mi.Name,SymbolKind.Event,mi.Name));
                                }
                                break;
                        }
            }
            else
                foreach (MemberInfo mi in mis)
                    switch (mi.MemberType)
                    {
                        case MemberTypes.Method: if (!((mi as MethodInfo).IsSpecialName) && (mi as MethodInfo).IsStatic)
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);
                                si2 = new CompiledMethodScope(si2, mi as MethodInfo, this).si;
                                syms.Add(si2);
                            }
                            break;
                        case MemberTypes.Field:
                            {
                                if ((mi as FieldInfo).IsStatic && !(mi as FieldInfo).IsSpecialName)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Field, null);
                                    if ((mi as FieldInfo).IsLiteral) si2.kind = SymbolKind.Constant;
                                    si2 = new CompiledFieldScope(si2, mi as FieldInfo, this).si;
                                    syms.Add(si2);
                                }
                            }
                            break;
                        case MemberTypes.Property:
                            {
                                PropertyInfo pi = mi as PropertyInfo;
                                MethodInfo acc_mi = pi.GetGetMethod(true);
                                if (acc_mi != null && acc_mi.IsStatic)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Property, null);
                                    si2 = new CompiledPropertyScope(si2, mi as PropertyInfo, this).si;
                                    syms.Add(si2);
                                }
                            }
                            break;
                        case MemberTypes.Event:
                            {
                                MethodInfo acc_mi = (mi as EventInfo).GetAddMethod(true);
                                if (acc_mi.IsPublic && acc_mi.IsStatic)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Event, null);
                                    si2 = new CompiledEventScope(si2, mi as EventInfo, this).si;
                                    syms.Add(si2);
                                }
                                //syms.Add(new SymInfo(mi.Name,SymbolKind.Event,mi.Name));
                            }
                            break;
                    }

            return syms.ToArray();
        }

        public override SymInfo[] GetNamesAsInObject()
        {
            List<SymInfo> syms = new List<SymInfo>();
            if (!CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IncludeDotNetEntities)
                return syms.ToArray();
            MemberInfo[] mis = ctn.GetMembers(BindingFlags.Public | BindingFlags.Instance);
            foreach (MemberInfo mi in mis)
                if (!IsHiddenName(mi.Name))
                    switch (mi.MemberType)
                    {
                        case MemberTypes.Method: if (!(mi as MethodInfo).IsSpecialName)
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Method, null);
                                si2 = new CompiledMethodScope(si2, mi as MethodInfo, this).si;
                                syms.Add(si2);
                            }
                            break;
                        case MemberTypes.Field:
                            {
                                if (!(mi as FieldInfo).IsSpecialName)
                                {
                                    SymInfo si2 = new SymInfo(null, SymbolKind.Field, null);
                                    if ((mi as FieldInfo).IsLiteral) si2.kind = SymbolKind.Constant;
                                    si2 = new CompiledFieldScope(si2, mi as FieldInfo, this).si;
                                    syms.Add(si2);
                                }
                                //syms.Add(new SymInfo(mi.Name,SymbolKind.Field,mi.Name)); break;
                            }
                            break;
                        case MemberTypes.Property:
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Property, null);
                                si2 = new CompiledPropertyScope(si2, mi as PropertyInfo, this).si;
                                syms.Add(si2);
                                //syms.Add(new SymInfo(mi.Name,SymbolKind.Property,mi.Name));
                            }
                            break;
                        case MemberTypes.Event:
                            {
                                SymInfo si2 = new SymInfo(null, SymbolKind.Event, null);
                                si2 = new CompiledEventScope(si2, mi as EventInfo, this).si;
                                syms.Add(si2);
                                //syms.Add(new SymInfo(mi.Name,SymbolKind.Event,mi.Name));
                            }
                            break;
                    }
            return syms.ToArray();
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return FindName(name);
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return FindOverloadNames(name);
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            return FindName(name);
        }

        private bool HasEnumerable()
        {
            if (ctn == typeof(IEnumerable<>))
                return true;
            if (ctn.IsGenericType && ctn.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                return true;
            if (implemented_interfaces != null)
                foreach (TypeScope t in implemented_interfaces)
                    if (t is CompiledScope && (t as CompiledScope).HasEnumerable())
                        return true;
            return false;
        }
        public override TypeScope GetElementType()
        {
            if (!is_def_prop_searched)
                get_default_property();
            if (elementType != null)
                return elementType;
            if (HasEnumerable())
            {
                if (instances.Count > 0)
                    return instances[0];
                else if (ctn.GetGenericArguments().Length > 0)
                    return CompiledScope.get_type_instance(ctn.GetGenericArguments()[0], new List<TypeScope>());
                return elementType;
            }
            return elementType;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            StringComparison comparison = CodeCompletionController.CurrentLanguage.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

            List<SymScope> names = new List<SymScope>();
            List<PascalABCCompiler.TreeConverter.SymbolInfo> sil = PascalABCCompiler.NetHelper.NetHelper.FindNameIncludeProtected(ctn, name, CodeCompletionController.CurrentLanguage.CaseSensitive);
            //IEnumerable<MemberInfo> ext_meths = PascalABCCompiler.NetHelper.NetHelper.GetExtensionMethods(ctn);
            List<ProcScope> pascal_ext_meths = this.GetExtensionMethods(name, this);
            if (sil != null && sil.Count > 1 && sil.FirstOrDefault().sym_info.semantic_node_type == semantic_node_type.basic_property_node)
            {
                sil.Add(sil.FirstOrDefault());
                sil.RemoveAt(0);
            }
            if (sil == null && names.Count == 0)
            {
                if (name.Equals(StringConstants.default_constructor_name, comparison) && this.ctn != typeof(object))
                    sil = PascalABCCompiler.NetHelper.NetHelper.GetConstructor(ctn);
                if (sil == null)
                {
                    if (pascal_ext_meths.Count > 0)
                    {
                        foreach (SymScope ss in pascal_ext_meths)
                            names.Add(ss);
                        return names;
                    }
                    if (members != null)
                    {
                        return base.FindOverloadNames(name);
                    }
                    else
                        return names;
                }
            }
            if (sil.Count > 1 && sil[0].sym_info.semantic_node_type != semantic_node_type.compiled_function_node && sil[0].sym_info.semantic_node_type != semantic_node_type.compiled_constructor_node)
            {
                var si = sil[0];
                sil.Remove(sil[0]);
                sil.Add(si);
            }
            switch (sil.FirstOrDefault().sym_info.semantic_node_type)
            {
                case semantic_node_type.compiled_function_node:
                    {
                        CompiledMethodScope cms = new CompiledMethodScope(new SymInfo(name, SymbolKind.Method, name), (sil.FirstOrDefault().sym_info as compiled_function_node).method_info, this);
                        names.Insert(0, cms);
                        sil.RemoveAt(0);
                        if (sil.Count() == 0)
                            sil = null;
                        CompiledMethodScope tmp = cms;
                        SortedDictionary<int, List<CompiledMethodScope>> meths = new SortedDictionary<int, List<CompiledMethodScope>>();
                        if (cms.acc_mod != access_modifer.internal_modifer && cms.acc_mod != access_modifer.private_modifer)
                        {
                            int par_num = cms.mi.GetParameters().Length;
                            meths[par_num] = new List<CompiledMethodScope>();
                            meths[par_num].Add(cms);
                        }
                        if (sil != null) {
                            foreach (var si in sil)
                            {
                                if (si.access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && si.access_level != PascalABCCompiler.TreeConverter.access_level.al_private && si.sym_info.semantic_node_type == semantic_node_type.compiled_function_node)
                                {
                                    tmp = new CompiledMethodScope(new SymInfo(name, SymbolKind.Method, name), (si.sym_info as compiled_function_node).method_info, this);
                                    names.Insert(0, tmp);
                                    //tmp.nextProc = cms;
                                    //cms = tmp;
                                    int par_num = tmp.mi.GetParameters().Length;
                                    if (!meths.ContainsKey(par_num)) meths[par_num] = new List<CompiledMethodScope>();
                                    meths[par_num].Add(tmp);
                                }
                            }
                        }
                        bool beg = false;
                        tmp = null;
                        cms = null;
                        foreach (List<CompiledMethodScope> lst in meths.Values)
                        {
                            foreach (CompiledMethodScope m in lst)
                            {
                                if (beg == false)
                                {
                                    tmp = m;
                                    cms = tmp;
                                    beg = true;
                                }
                                else
                                {
                                    tmp.nextProc = m;
                                    tmp = tmp.nextProc as CompiledMethodScope;
                                }
                            }
                        }
                    }
                    break;
                case semantic_node_type.compiled_constructor_node:
                    {
                        CompiledConstructorScope cms = new CompiledConstructorScope(new SymInfo(StringConstants.default_constructor_name, SymbolKind.Method, StringConstants.default_constructor_name), (sil.FirstOrDefault().sym_info as compiled_constructor_node).constructor_info, this);
                        names.Insert(0, cms);
						sil.RemoveAt(0);
                        if(sil.Count() == 0)
                            sil = null;
                        CompiledConstructorScope tmp = cms;
                        SortedDictionary<int, List<CompiledConstructorScope>> meths = new SortedDictionary<int, List<CompiledConstructorScope>>();
                        if (cms.acc_mod != access_modifer.internal_modifer && cms.acc_mod != access_modifer.private_modifer)
                        {
                            int par_num = cms.mi.GetParameters().Length;
                            meths[par_num] = new List<CompiledConstructorScope>();
                            meths[par_num].Add(cms);
                        }
                        if (sil != null)
                        {
                            foreach (var si in sil)
                            {
                                if (si.access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && si.access_level != PascalABCCompiler.TreeConverter.access_level.al_private && si.sym_info.semantic_node_type == semantic_node_type.compiled_constructor_node)
                                {
                                    tmp = new CompiledConstructorScope(new SymInfo(StringConstants.default_constructor_name, SymbolKind.Method, StringConstants.default_constructor_name), (si.sym_info as compiled_constructor_node).constructor_info, this);
                                    //tmp.nextProc = cms;
                                    //cms = tmp;
                                    names.Insert(0, tmp);
                                    int par_num = tmp.mi.GetParameters().Length;
                                    if (!meths.ContainsKey(par_num)) meths[par_num] = new List<CompiledConstructorScope>();
                                    meths[par_num].Add(tmp);
                                }
                            }
                        }
                        bool beg = false;
                        tmp = null;
                        cms = null;
                        foreach (List<CompiledConstructorScope> lst in meths.Values)
                        {
                            foreach (CompiledConstructorScope m in lst)
                            {
                                if (beg == false)
                                {
                                    tmp = m;
                                    cms = tmp;
                                    beg = true;
                                }
                                else
                                {
                                    tmp.nextProc = m;
                                    tmp = tmp.nextProc as CompiledConstructorScope;
                                }
                            }
                        }
                    }
                    break;
                case semantic_node_type.compiled_variable_definition:
                    if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private)
                        names.Add(new CompiledFieldScope(new SymInfo(name, SymbolKind.Field, name), (sil.FirstOrDefault().sym_info as compiled_variable_definition).compiled_field, this));
                    break;
                case semantic_node_type.basic_property_node:
                    if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private)
                        names.Add(new CompiledPropertyScope(new SymInfo(name, SymbolKind.Property, name), (sil.FirstOrDefault().sym_info as compiled_property_node).property_info, this));
                    break;
                case semantic_node_type.compiled_class_constant_definition:
                    if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private)
                        names.Add(new CompiledFieldScope(new SymInfo(name, SymbolKind.Constant, name), (sil.FirstOrDefault().sym_info as compiled_class_constant_definition).field, this));
                    break;
                case semantic_node_type.compiled_event:
                    if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private)
                        names.Add(new CompiledEventScope(new SymInfo(name, SymbolKind.Constant, name), (sil.FirstOrDefault().sym_info as compiled_event).event_info, this));
                    break;
                //case semantic_node_type.compiled_event: return new CompiledScope(null,(si.sym_info as compiled_event).event_info.);
                //case semantic_node_type.compiled_event: return new CompiledScope(null,(si.sym_info as compiled_event).
            }
            
            // ParallelQuery<T> also implements IEnumerable<T>. Prefer its own Where overloads.
            if (ctn.IsGenericType && ctn.GetGenericTypeDefinition() == typeof(ParallelQuery<>) &&
                string.Equals(name, nameof(ParallelEnumerable.Where), StringComparison.OrdinalIgnoreCase))
                return names.OrderByDescending(n => n is CompiledMethodScope m && m.mi.DeclaringType == typeof(ParallelEnumerable)).ToList();
            return names;
        }

        public override SymScope FindName(string name)
        {
            StringComparison comparison = CodeCompletionController.CurrentLanguage.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

            List<PascalABCCompiler.TreeConverter.SymbolInfo> sil = PascalABCCompiler.NetHelper.NetHelper.FindNameIncludeProtected(ctn, name, CodeCompletionController.CurrentLanguage.CaseSensitive);
            if (!CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IncludeDotNetEntities)
                return null;
            if (sil == null)
            {
                if (name.Equals(StringConstants.default_constructor_name, comparison))
                    sil = PascalABCCompiler.NetHelper.NetHelper.GetConstructor(ctn);
                if (sil == null)
                {
                    return null;
                }  
            }
            switch (sil.FirstOrDefault().sym_info.semantic_node_type)
            {
                case semantic_node_type.compiled_function_node:
                    {
                        CompiledMethodScope cms = new CompiledMethodScope(new SymInfo(name, SymbolKind.Method, name), (sil.FirstOrDefault().sym_info as compiled_function_node).method_info, this);
                        sil.RemoveAt(0);
                        if (sil.Count() == 0)
                            sil = null;
                        CompiledMethodScope tmp = cms;
                        SortedDictionary<int, List<CompiledMethodScope>> meths = new SortedDictionary<int, List<CompiledMethodScope>>();
                        if (cms.acc_mod != access_modifer.internal_modifer && cms.acc_mod != access_modifer.private_modifer)
                        {
                            int par_num = cms.mi.GetParameters().Length;
                            meths[par_num] = new List<CompiledMethodScope>();
                            meths[par_num].Add(cms);
                        }
                        if (sil != null)
                        {
                            foreach (var si in sil)
                            {
                                if (si.access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && si.access_level != PascalABCCompiler.TreeConverter.access_level.al_private && si.sym_info.semantic_node_type == semantic_node_type.compiled_function_node)
                                {
                                    tmp = new CompiledMethodScope(new SymInfo(name, SymbolKind.Method, name), (si.sym_info as compiled_function_node).method_info, this);
                                    //tmp.nextProc = cms;
                                    //cms = tmp;
                                    int par_num = tmp.mi.GetParameters().Length;
                                    if (!meths.ContainsKey(par_num)) meths[par_num] = new List<CompiledMethodScope>();
                                    meths[par_num].Add(tmp);
                                }
                                else if (si.access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && si.access_level != PascalABCCompiler.TreeConverter.access_level.al_private && si.sym_info is compiled_property_node)
                                {
                                    return new CompiledPropertyScope(new SymInfo(name, SymbolKind.Property, name), (si.sym_info as compiled_property_node).property_info, this);
                                }
                            }
                        }
                        bool beg = false;
                        tmp = null;
                        cms = null;
                        foreach (List<CompiledMethodScope> lst in meths.Values)
                        {
                            foreach (CompiledMethodScope m in lst)
                            {
                                if (beg == false)
                                {
                                    tmp = m;
                                    cms = tmp;
                                    beg = true;
                                }
                                else
                                {
                                    tmp.nextProc = m;
                                    tmp = tmp.nextProc as CompiledMethodScope;
                                }
                            }
                        }
                        return cms;
                    }
                case semantic_node_type.compiled_constructor_node:
                    {
                        CompiledConstructorScope cms = new CompiledConstructorScope(new SymInfo(StringConstants.default_constructor_name, SymbolKind.Method, StringConstants.default_constructor_name), (sil.FirstOrDefault().sym_info as compiled_constructor_node).constructor_info, this);
                        sil.RemoveAt(0);
                        if (sil.Count() == 0)
                            sil = null;
                        CompiledConstructorScope tmp = cms;
                        SortedDictionary<int, List<CompiledConstructorScope>> meths = new SortedDictionary<int, List<CompiledConstructorScope>>();
                        if (cms.acc_mod != access_modifer.internal_modifer && cms.acc_mod != access_modifer.private_modifer)
                        {
                            int par_num = cms.mi.GetParameters().Length;
                            meths[par_num] = new List<CompiledConstructorScope>();
                            meths[par_num].Add(cms);
                        }
                        if (sil != null)
                        {
                            foreach (var si in sil)
                            {
                                if (si.access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && si.access_level != PascalABCCompiler.TreeConverter.access_level.al_private && si.sym_info.semantic_node_type == semantic_node_type.compiled_constructor_node)
                                {
                                    tmp = new CompiledConstructorScope(new SymInfo(StringConstants.default_constructor_name, SymbolKind.Method, StringConstants.default_constructor_name), (si.sym_info as compiled_constructor_node).constructor_info, this);
                                    //tmp.nextProc = cms;
                                    //cms = tmp;
                                    int par_num = tmp.mi.GetParameters().Length;
                                    if (!meths.ContainsKey(par_num)) meths[par_num] = new List<CompiledConstructorScope>();
                                    meths[par_num].Add(tmp);
                                }
                            }
                        }
                        bool beg = false;
                        tmp = null;
                        cms = null;
                        foreach (List<CompiledConstructorScope> lst in meths.Values)
                        {
                            foreach (CompiledConstructorScope m in lst)
                            {
                                if (beg == false)
                                {
                                    tmp = m;
                                    cms = tmp;
                                    beg = true;
                                }
                                else
                                {
                                    tmp.nextProc = m;
                                    tmp = tmp.nextProc as CompiledConstructorScope;
                                }
                            }
                        }
                        return cms;
                    }
                case semantic_node_type.compiled_variable_definition:
                    if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private)
                        return new CompiledFieldScope(new SymInfo(name, SymbolKind.Field, name), (sil.FirstOrDefault().sym_info as compiled_variable_definition).compiled_field, this);
                    break;
                case semantic_node_type.basic_property_node:
                    if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private)
                        return new CompiledPropertyScope(new SymInfo(name, SymbolKind.Property, name), (sil.FirstOrDefault().sym_info as compiled_property_node).property_info, this);
                    break;
                case semantic_node_type.compiled_class_constant_definition:
                    if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private)
                        return new CompiledFieldScope(new SymInfo(name, SymbolKind.Constant, name), (sil.FirstOrDefault().sym_info as compiled_class_constant_definition).field, this);
                    break;
                case semantic_node_type.compiled_event:
                    if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private)
                        return new CompiledEventScope(new SymInfo(name, SymbolKind.Constant, name), (sil.FirstOrDefault().sym_info as compiled_event).event_info, this);
                    break;
                case semantic_node_type.compiled_type_node:
                    if (sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_internal && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_private && sil.FirstOrDefault().access_level != PascalABCCompiler.TreeConverter.access_level.al_protected)
                        return TypeTable.get_compiled_type(new SymInfo(name, SymbolKind.Type, name), (sil.FirstOrDefault().sym_info as compiled_type_node).compiled_type);
                    break;
                //case semantic_node_type.compiled_event: return new CompiledScope(null,(si.sym_info as compiled_event).event_info.);
                //case semantic_node_type.compiled_event: return new CompiledScope(null,(si.sym_info as compiled_event).
            }
            return null;
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetFullTypeName(this);
        }
    }

    public class CompiledFieldScope : ElementScope, ICompiledFieldScope
    {
        public FieldInfo fi;
        public bool is_global;
        public List<string> generic_args;

        public CompiledFieldScope(SymInfo si, FieldInfo fi, CompiledScope declaringType)
        {
            this.si = si;
            this.fi = fi;
            string[] args = declaringType.TemplateArguments;
            if (args != null)
            {
                generic_args = new List<string>();
                generic_args.AddRange(args);
            }
            if (generic_args != null)
            {
                //TypeScope ts = declaringType.instances[fi.FieldType.GenericParameterPosition];
                this.sc = CompiledScope.get_type_instance(fi.FieldType, declaringType.instances);
            }
            else
                this.sc = TypeTable.get_compiled_type(fi.FieldType);
            if (fi.IsLiteral)
                this.cnst_val = fi.GetRawConstantValue();
            if (si.name == null)
                AssemblyDocCache.AddDescribeToComplete(this.si, fi);
            this.si.name = fi.Name;
            this.topScope = declaringType;
            this.si.description = this.ToString();
            //this.si.describe += "\n"+AssemblyDocCache.GetDocumentation(fi.DeclaringType.Assembly,"F:"+fi.DeclaringType.FullName+"."+fi.Name);
            if (fi.IsPrivate)
            {
                this.acc_mod = access_modifer.private_modifer;
                this.si.acc_mod = access_modifer.private_modifer;
            }
            else if (fi.IsFamily || fi.IsFamilyOrAssembly)
            {
                this.acc_mod = access_modifer.protected_modifer;
                this.si.acc_mod = access_modifer.protected_modifer;
            }
            else if (fi.IsFamilyAndAssembly || fi.IsAssembly)
            {
                this.acc_mod = access_modifer.internal_modifer;
                this.si.acc_mod = access_modifer.internal_modifer;
            }
        }

        public CompiledFieldScope(SymInfo si, FieldInfo fi, CompiledScope declaringType, bool is_global)
        {
            this.si = si;
            this.fi = fi;
            string[] args = declaringType.TemplateArguments;
            if (args != null)
            {
                generic_args = new List<string>();
                generic_args.AddRange(args);
            }
            if (generic_args != null)
            {
                //TypeScope ts = declaringType.instances[fi.FieldType.GenericParameterPosition];
                this.sc = CompiledScope.get_type_instance(fi.FieldType, declaringType.instances);
            }
            else
                this.sc = TypeTable.get_compiled_type(fi.FieldType);
            if (fi.IsLiteral)
                this.cnst_val = fi.GetRawConstantValue();
            if (si.name == null)
                AssemblyDocCache.AddDescribeToComplete(this.si, fi);
            this.si.name = fi.Name;
            this.is_global = is_global;
            this.topScope = declaringType;
            this.si.description = this.ToString();
            //this.si.describe += "\n"+AssemblyDocCache.GetDocumentation(fi.DeclaringType.Assembly,"F:"+fi.DeclaringType.FullName+"."+fi.Name);
            if (fi.IsPrivate)
            {
                this.acc_mod = access_modifer.private_modifer;
                this.si.acc_mod = access_modifer.private_modifer;
            }
            else if (fi.IsFamily || fi.IsFamilyOrAssembly)
            {
                this.acc_mod = access_modifer.protected_modifer;
                this.si.acc_mod = access_modifer.protected_modifer;
            }
            else if (fi.IsFamilyAndAssembly || fi.IsAssembly)
            {
                this.acc_mod = access_modifer.internal_modifer;
                this.si.acc_mod = access_modifer.internal_modifer;
            }
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.CompiledField;
            }
        }

        public bool IsGlobal
        {
            get
            {
                return is_global;
            }
        }

        public List<string> GenericArgs
        {
            get
            {
                return generic_args;
            }
        }

        public FieldInfo CompiledField
        {
            get
            {
                return fi;
            }
        }

        public override bool IsReadOnly
        {
            get { return fi.IsInitOnly; }
        }

        public override bool IsEqual(SymScope ts)
        {
            if (ts is CompiledFieldScope && (ts as CompiledFieldScope).fi == this.fi) return true;
            return false;
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    public class CompiledEventScope : ElementScope, ICompiledEventScope
    {
        public EventInfo ei;
        public List<string> generic_args;

        public CompiledEventScope(SymInfo si, EventInfo ei, CompiledScope declaringType)
        {
            this.si = si;
            this.ei = ei;
            string[] args = declaringType.TemplateArguments;
            if (args != null)
            {
                generic_args = new List<string>();
                generic_args.AddRange(args);
            }
            if (generic_args != null)
            {
                //TypeScope ts = declaringType.instances[ei.EventHandlerType.GenericParameterPosition];
                this.sc = CompiledScope.get_type_instance(ei.EventHandlerType, declaringType.instances);
            }
            else
                this.sc = TypeTable.get_compiled_type(ei.EventHandlerType);
            if (si.name == null)
                AssemblyDocCache.AddDescribeToComplete(this.si, ei);
            this.si.name = ei.Name;
            this.topScope = declaringType;
            MethodInfo acc_mi = ei.GetAddMethod(true);
            is_static = acc_mi.IsStatic;
            this.si.description = this.ToString();
            if (acc_mi.IsPrivate)
            {
                this.acc_mod = access_modifer.private_modifer;
                this.si.acc_mod = access_modifer.private_modifer;
            }
            else if (acc_mi.IsFamily || acc_mi.IsFamilyOrAssembly)
            {
                this.acc_mod = access_modifer.protected_modifer;
                this.si.acc_mod = access_modifer.protected_modifer;
            }
            else if (acc_mi.IsFamilyAndAssembly || acc_mi.IsAssembly)
            {
                this.acc_mod = access_modifer.internal_modifer;
                this.si.acc_mod = access_modifer.internal_modifer;
            }
            //this.si.describe += "\n"+AssemblyDocCache.GetDocumentation(ei.DeclaringType.Assembly,"E:"+ei.DeclaringType.FullName+"."+ei.Name);
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.CompiledEvent;
            }
        }

        public List<string> GenericArgs
        {
            get
            {
                return generic_args;
            }
        }

        public override bool IsStatic
        {
            get
            {
                return is_static;
            }
        }

        public EventInfo CompiledEvent
        {
            get
            {
                return ei;
            }
        }

        public override bool IsEqual(SymScope ts)
        {
            if (ts is CompiledEventScope && (ts as CompiledEventScope).ei == this.ei) return true;
            return false;
        }

        public override string ToString()
        {
            //return "event "+ TypeUtility.GetShortTypeName(ei.DeclaringType) +"."+ ei.Name + ": "+sc.ToString();
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    public class CompiledPropertyScope : ElementScope, ICompiledPropertyScope
    {
        public PropertyInfo pi;
        public List<string> generic_args;

        public CompiledPropertyScope(SymInfo si, PropertyInfo pi, CompiledScope declaringType)
        {
            this.si = si;
            pi = declaringType.HidingInterfaceProperty(pi) ?? pi;
            this.pi = pi;
            string[] args = declaringType.TemplateArguments;
            if (args != null)
            {
                generic_args = new List<string>();
                generic_args.AddRange(args);
            }
            if (generic_args != null || declaringType.instances != null )
            {
                //TypeScope ts = declaringType.instances[pi.PropertyType.GenericParameterPosition];
                this.sc = CompiledScope.get_type_instance(pi.PropertyType, declaringType.instances);
            }
            else
                this.sc = TypeTable.get_compiled_type(pi.PropertyType);
            if (si.name == null)
                AssemblyDocCache.AddDescribeToComplete(this.si, pi);
            this.si.name = pi.Name;
            this.topScope = declaringType;
            //this.si.describe += "\n"+AssemblyDocCache.GetDocumentation(pi.DeclaringType.Assembly,"P:"+pi.DeclaringType.FullName+"."+pi.Name);
            MethodInfo acc_mi = PascalABCCompiler.NetHelper.NetHelper.GetAnyAccessor(pi);
            if (acc_mi != null && acc_mi == pi.GetGetMethod(true))
            {
                ParameterInfo[] prms = acc_mi.GetParameters();
                if (prms.Length > 0)
                {
                    indexers = new List<TypeScope>();
                    foreach (ParameterInfo p in prms)
                    {
                        indexers.Add(TypeTable.get_compiled_type(p.ParameterType));
                    }
                    Type ret_type = acc_mi.ReturnType;
                    elementType = TypeTable.get_compiled_type(ret_type);
                }
            }
            if (acc_mi != null)
                if (acc_mi.IsPrivate)
                {
                    this.acc_mod = access_modifer.private_modifer;
                    this.si.acc_mod = access_modifer.private_modifer;
                }
                else if (acc_mi.IsFamily || acc_mi.IsFamilyOrAssembly)
                {
                    this.acc_mod = access_modifer.protected_modifer;
                    this.si.acc_mod = access_modifer.protected_modifer;
                }
                else if (acc_mi.IsFamilyAndAssembly || acc_mi.IsAssembly)
                {
                    this.acc_mod = access_modifer.internal_modifer;
                    this.si.acc_mod = access_modifer.internal_modifer;
                }
            this.si.description = this.ToString();
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.CompiledProperty;
            }
        }

        public List<string> GenericArgs
        {
            get
            {
                return generic_args;
            }
        }

        public PropertyInfo CompiledProperty
        {
            get
            {
                return pi;
            }
        }

        public override bool IsReadOnly
        {
            get { return pi.GetSetMethod(true) == null; }
        }

        public override bool IsEqual(SymScope ts)
        {
            if (ts is CompiledPropertyScope && (ts as CompiledPropertyScope).pi == this.pi) return true;
            return false;
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    public class CompiledParameterScope : ElementScope
    {
        private ParameterInfo pi;

        public CompiledParameterScope(SymInfo si, ParameterInfo pi)
        {
            this.si = si;
            this.pi = pi;
            this.sc = TypeTable.get_compiled_type(pi.ParameterType);
            if (pi.ParameterType.IsByRef)
                this.param_kind = parametr_kind.var_parametr;
            else if (is_params(pi))
                this.param_kind = parametr_kind.params_parametr;
            if (pi.IsOptional)
                this.cnst_val = pi.DefaultValue;
            //MakeDescription();
        }

        private bool is_params(ParameterInfo _par)
        {
            object[] objarr = _par.GetCustomAttributes(typeof(ParamArrayAttribute), true);
            if ((objarr == null) || (objarr.Length == 0))
            {
                return false;
            }
            return true;
        }
    }

    public class CompiledMethodScope : ProcScope, ICompiledMethodScope
    {
        public MethodInfo mi;
        internal bool IsLinqGroupBy => mi.DeclaringType == typeof(Enumerable) && mi.Name == nameof(Enumerable.GroupBy) && parameters.Count == 2;
        internal bool IsLinqOrdering => mi.DeclaringType == typeof(Enumerable) && parameters.Count == 2 &&
            (mi.Name == nameof(Enumerable.OrderBy) || mi.Name == nameof(Enumerable.OrderByDescending) ||
             mi.Name == "MaxBy" || mi.Name == "MinBy");
        internal bool IsLinqSelect => mi.DeclaringType == typeof(Enumerable) && mi.Name == nameof(Enumerable.Select);
        public bool is_global;
        //private CompiledScope ret_type;
        

        public CompiledMethodScope(SymInfo si, MethodInfo mi, TypeScope declaringType)
        {
            this.si = si;
            this.mi = mi;
            // Bind IEnumerable<T> for strings and CLR vectors such as String.Split results.
            if (declaringType is CompiledScope receiver &&
                (receiver.ctn == typeof(string) || receiver.ctn.IsArray && receiver.ctn.GetArrayRank() == 1) &&
                mi.GetParameters().FirstOrDefault()?.ParameterType is Type receiverType && receiverType.IsGenericType &&
                receiverType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                var element = receiver.ctn == typeof(string) ? TypeTable.char_type
                    : TypeTable.get_compiled_type(receiver.ctn.GetElementType());
                declaringType = TypeTable.get_compiled_type(typeof(IEnumerable<>)).GetInstance(new List<TypeScope> { element });
            }
            string[] args = declaringType.TemplateArguments;
            this.declaringType = declaringType;
            if (args != null)
            {
                generic_args = new List<string>();
                generic_args.AddRange(args);
            }
            if (mi.GetGenericArguments().Length > 0)
            {
                this.template_parameters = new List<string>();
                foreach (Type t in mi.GetGenericArguments())
                    this.template_parameters.Add(t.Name);
            }
            is_extension = PascalABCCompiler.NetHelper.NetHelper.IsExtensionMethod(mi);
            if (mi.ReturnType != typeof(void))
            {
                if (mi.IsGenericMethodDefinition && !is_extension)
                    this.return_type = ResolveMethodType(mi.ReturnType, declaringType, null);
                else if (generic_args != null)
                {
                    this.return_type = CompiledScope.get_type_instance(mi.ReturnType, declaringType.instances);
                }
                else
                    return_type = TypeTable.get_compiled_type(mi.ReturnType);
            }
            parameters = new List<ElementScope>();
            int i = 0;
            foreach (ParameterInfo pi in mi.GetParameters())
            {
                parameters.Add(new CompiledParameterScope(new SymInfo(pi.Name, SymbolKind.Parameter, pi.Name), pi));
            }
            if (si.name == null)
                AssemblyDocCache.AddDescribeToComplete(this.si, mi);
            this.si.name = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetShortName(this);
            this.si.description = this.ToString();
            //this.si.describe += "\n"+AssemblyDocCache.GetDocumentation(mi.DeclaringType.Assembly,"M:"+mi.DeclaringType.FullName+"."+mi.Name+GetParamNames());
            this.topScope = declaringType;
            if (mi.IsPrivate)
            {
                this.si.acc_mod = access_modifer.private_modifer;
                this.acc_mod = access_modifer.private_modifer;
            }
            else if (mi.IsFamily || mi.IsFamilyOrAssembly)
            {
                this.acc_mod = access_modifer.protected_modifer;
                this.si.acc_mod = access_modifer.protected_modifer;
            }
            else if (mi.IsFamilyAndAssembly || mi.IsAssembly)
            {
                this.acc_mod = access_modifer.internal_modifer;
                this.si.acc_mod = access_modifer.internal_modifer;
            }
            is_constructor = mi.IsConstructor;
        }

        public CompiledMethodScope(SymInfo si, MethodInfo mi, CompiledScope declaringType, bool is_global)
        {
            this.si = si;
            this.mi = mi;
            this.declaringType = declaringType;
            string[] args = declaringType.TemplateArguments;
            if (args != null)
            {
                generic_args = new List<string>();
                generic_args.AddRange(args);
            }
            if (mi.ReturnType != typeof(void))
                return_type = TypeTable.get_compiled_type(mi.ReturnType);
            parameters = new List<ElementScope>();
            int i = 0;
            is_extension = PascalABCCompiler.NetHelper.NetHelper.IsExtensionMethod(mi);
            foreach (ParameterInfo pi in mi.GetParameters())
            {
                parameters.Add(new CompiledParameterScope(new SymInfo(pi.Name, SymbolKind.Parameter, pi.Name), pi));
            }
            this.is_global = is_global;
            if (si.name == null)
                AssemblyDocCache.AddDescribeToComplete(this.si, mi);
            this.si.name = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetShortName(this);
            this.si.description = this.ToString();
            //this.si.describe += "\n"+AssemblyDocCache.GetDocumentation(mi.DeclaringType.Assembly,"M:"+mi.DeclaringType.FullName+"."+mi.Name+GetParamNames());
            this.topScope = declaringType;
            if (mi.IsPrivate)
            {
                this.si.acc_mod = access_modifer.private_modifer;
                this.acc_mod = access_modifer.private_modifer;
            }
            else if (mi.IsFamily || mi.IsFamilyOrAssembly)
            {
                this.acc_mod = access_modifer.protected_modifer;
                this.si.acc_mod = access_modifer.protected_modifer;
            }
            else if (mi.IsFamilyAndAssembly || mi.IsAssembly)
            {
                this.acc_mod = access_modifer.internal_modifer;
                this.si.acc_mod = access_modifer.internal_modifer;
            }
            is_constructor = mi.IsConstructor;
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.CompiledMethod;
            }
        }

        public List<string> GenericArgs
        {
            get
            {
                return generic_args;
            }
        }

        public bool IsGlobal
        {
            get
            {
                return is_global;
            }
        }

        public override string Name
        {
            get { return mi.Name; }
        }

        public MethodInfo CompiledMethod
        {
            get
            {
                return mi;
            }
        }

        public override bool IsAbstract
        {
            get { return mi.IsAbstract && !mi.DeclaringType.IsInterface; }
        }

        public override bool IsStatic
        {
            get { return mi.IsStatic && !is_extension; }
        }

        public override bool IsVirtual
        {
            get { return mi.IsVirtual && !mi.IsFinal; }
        }

        public override bool IsConstructor()
        {
            return mi.IsConstructor;
        }

        public override int GetParametersCount()
        {
            return mi.GetParameters().Length;
        }

        public override SymInfo[] GetNames()
        {
            if (return_type != null)
                return return_type.GetNames();
            else
                return new SymInfo[0];
        }

        //		public override SymInfo[] GetNames(ExpressionVisitor ev)
        //		{
        //			return return_type.GetNames();
        //		}

        public override SymScope FindName(string name)
        {
            if (return_type != null)
                return return_type.FindName(name);
            else
                return null;
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return FindName(name);
        }

        public override bool IsEqual(SymScope ts)
        {
            CompiledMethodScope cms = ts as CompiledMethodScope;
            if (cms == null) return false;
            if (cms.mi == this.mi) return true;
            if (cms.nextProc != null) return IsEqual(cms.nextProc);
            return false;
        }

        public override bool IsParamsEquals(ProcScope ps)
        {
            if (ps is CompiledMethodScope || ps is CompiledConstructorScope)
                return false;
            try
            {
                ParameterInfo[] prms = this.mi.GetParameters();
                if (ps.parameters == null)
                {
                    if (prms.Length != 0) return false;
                    if (ps.return_type == null)
                    {
                        if (this.mi.ReturnType == typeof(void))
                            return true;
                        else
                            return false;
                    }
                    if (this.mi.ReturnType == null)
                        return false;
                    return ps.return_type.IsEqual(TypeTable.get_compiled_type(this.mi.ReturnType));
                }
                if (prms.Length != ps.parameters.Count)
                    return false;
                for (int i = 0; i < prms.Length; i++)
                {
                    if (!ps.parameters[i].sc.IsEqual(TypeTable.get_compiled_type(prms[i].ParameterType)))
                        return false;
                }
                if (ps.return_type == null)
                {
                    if (this.mi.ReturnType == typeof(void))
                        return true;
                    else
                        return false;
                }
                if (this.mi.ReturnType == null)
                    return false;
                return ps.return_type.IsEqual(TypeTable.get_compiled_type(this.mi.ReturnType));
            }
            catch
            {
                return false;
            }
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    public class CompiledConstructorScope : ProcScope, ICompiledConstructorScope
    {
        public ConstructorInfo mi;
        //private CompiledScope ret_type;

        public override bool IsConstructor()
        {
            return true;
        }

        public CompiledConstructorScope(SymInfo si, ConstructorInfo mi, CompiledScope declaringType)
        {
            this.si = si;
            this.mi = mi;
            //if (mi.ReturnType != typeof(void))
            return_type = TypeTable.get_compiled_type(mi.DeclaringType);
            if (si.name == null)
                AssemblyDocCache.AddDescribeToComplete(this.si, mi);

            parameters = new List<ElementScope>();
            foreach (ParameterInfo pi in mi.GetParameters())
                parameters.Add(new CompiledParameterScope(new SymInfo(pi.Name, SymbolKind.Parameter, pi.Name), pi));

            this.topScope = declaringType;
            this.si.name = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetShortName(this);
            this.si.description = this.ToString();//+"\n"+AssemblyDocCache.GetDocumentation(mi.DeclaringType.Assembly,"M:"+mi.DeclaringType.FullName+".#ctor"+GetParamNames());
            if (mi.IsPrivate)
            {
                this.si.acc_mod = access_modifer.private_modifer;
                this.acc_mod = access_modifer.private_modifer;
            }
            else if (mi.IsFamily || mi.IsFamilyOrAssembly)
            {
                this.acc_mod = access_modifer.protected_modifer;
                this.si.acc_mod = access_modifer.protected_modifer;
            }
            else if (mi.IsFamilyAndAssembly || mi.IsAssembly)
            {
                this.acc_mod = access_modifer.internal_modifer;
                this.si.acc_mod = access_modifer.internal_modifer;
            }
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.CompiledConstructor;
            }
        }

        public ConstructorInfo CompiledConstructor
        {
            get
            {
                return mi;
            }
        }

        public IBaseScope Type
        {
            get
            {
                throw new NotImplementedException();
            }
        }

        public override int GetParametersCount()
        {
            return mi.GetParameters().Length;
        }

        public override SymInfo[] GetNames()
        {
            return return_type.GetNames();
        }

        //		public override SymInfo[] GetNames(ExpressionVisitor ev)
        //		{
        //			return return_type.GetNames();
        //		}

        public override SymScope FindName(string name)
        {
            return return_type.FindName(name);
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return FindName(name);
        }

        public override bool IsEqual(SymScope ts)
        {
            CompiledConstructorScope cms = ts as CompiledConstructorScope;
            if (cms == null) return false;
            if (cms.mi == this.mi) return true;
            if (cms.nextProc != null) return IsEqual(cms.nextProc);
            return false;
        }

        public override bool IsParamsEquals(ProcScope ps)
        {
            if (ps is CompiledMethodScope || ps is CompiledConstructorScope)
                return false;
            if ((ps.parameters == null || ps.parameters.Count == 0) && this.mi.GetParameters().Length == 0)
                return true;
            return false;
        }

        public override string ToString()
        {
            return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetDescription(this);
        }
    }

    public class WithScope : SymScope
    {
        class TypeScopeDesc
        {
            public SymScope ss;
            public bool is_type;

            public TypeScopeDesc(SymScope ss, bool is_type)
            {
                this.ss = ss;
                this.is_type = is_type;
            }
        }

        private List<TypeScopeDesc> with_scopes = new List<TypeScopeDesc>();

        public WithScope(SymScope topScope)
        {
            this.topScope = topScope;
            this.si = new SymInfo("$with_block", SymbolKind.Block, "$with_block");
        }

        public void AddWithScope(SymScope ss, bool is_type)
        {
            with_scopes.Add(new TypeScopeDesc(ss, is_type));
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            for (int i = 0; i < with_scopes.Count; i++)
            {
                SymScope ss = with_scopes[i].ss.FindNameOnlyInType(name);
                if (ss != null) return ss;
            }
            return topScope.FindNameInAnyOrder(name);
        }

        public override SymInfo[] GetNames()
        {
            List<SymInfo> lst = new List<SymInfo>();
            for (int i = 0; i < with_scopes.Count; i++)
            {
                lst.AddRange(with_scopes[i].ss.GetNamesAsInObject());
            }
            lst.AddRange(topScope.GetNames());
            return lst.ToArray();
        }

        //		public override SymInfo[] GetNames(ExpressionVisitor ev)
        //		{
        //			List<SymInfo> lst = new List<SymInfo>();
        //			for (int i=0; i<with_scopes.Count; i++)
        //			{
        //				if (!with_scopes[i].is_type)
        //				lst.AddRange(with_scopes[i].ss.GetNamesAsInObject(ev));
        //				else
        //				lst.AddRange((with_scopes[i].ss as TypeScope).GetNames(ev,KeywordKind.None));
        //			}
        //			lst.AddRange(topScope.GetNames(ev));
        //			return lst.ToArray();
        //		}


        public override SymInfo[] GetNamesInAllTopScopes(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            List<SymInfo> lst = new List<SymInfo>();
            for (int i = 0; i < with_scopes.Count; i++)
            {
                if (!with_scopes[i].is_type)
                    lst.AddRange(with_scopes[i].ss.GetNamesAsInObject(ev));
                else
                    lst.AddRange((with_scopes[i].ss as TypeScope).GetNames(ev, KeywordKind.None, false));
            }
            lst.AddRange(topScope.GetNamesInAllTopScopes(all_names, ev, is_static));
            return lst.ToArray();
        }

        public override SymScope FindName(string name)
        {
            for (int i = 0; i < with_scopes.Count; i++)
            {
                SymScope ss = with_scopes[i].ss.FindNameOnlyInType(name);
                if (ss != null) return ss;
            }
            return topScope.FindName(name);
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            List<SymScope> names = new List<SymScope>();
            for (int i = 0; i < with_scopes.Count; i++)
            {
                names.AddRange(with_scopes[i].ss.FindOverloadNamesOnlyInType(name));
            }
            names.AddRange(topScope.FindOverloadNames(name));
            return names;
        }

        public override void AddName(string name, SymScope sc)
        {
            if (members == null) members = new List<SymScope>();
            base.AddName(name, sc);
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return FindName(name);
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return FindOverloadNames(name);
        }
    }

    public class BlockScope : SymScope, IBlockScope
    {
        public BlockScope(SymScope topScope)
        {
            this.topScope = topScope;
            this.si = new SymInfo("$block_scope", SymbolKind.Block, "$block_scope");
            this.members = new List<SymScope>();
        }

        public override ScopeKind Kind
        {
            get
            {
                return ScopeKind.Block;
            }
        }
    }

    public class UnknownScope : TypeScope
    {
        public UnknownScope(SymInfo si)
        {
            this.si = si;
            this.name = si.name;
        }

        public override bool IsEqual(SymScope ts)
        {
            return ts != null && string.Compare(this.si.name, ts.si.name, true) == 0;
        }

        public override SymScope FindName(string name)
        {
            return null;
        }

        public override List<SymScope> FindOverloadNames(string name)
        {
            return new List<SymScope>(0);
        }

        public override TypeScope GetInstance(List<TypeScope> gen_args, bool exact = false)
        {
            if (gen_args.Count > 0)
                return gen_args[0];
            return this;
        }

        public override List<SymScope> FindOverloadNamesOnlyInType(string name)
        {
            return new List<SymScope>(0);
        }

        public override SymScope FindNameInAnyOrder(string name)
        {
            return null;
        }

        public override SymScope FindNameOnlyInThisType(string name)
        {
            return null;
        }

        public override SymScope FindNameOnlyInType(string name)
        {
            return null;
        }

        public override SymInfo[] GetNames()
        {
            return new SymInfo[0];
        }

        //		public override SymInfo[] GetNames(ExpressionVisitor ev)
        //		{
        //			return new SymInfo[0];
        //		}

        public override SymInfo[] GetNamesAsInObject()
        {
            return new SymInfo[0];
        }

        public override SymInfo[] GetNamesAsInObject(ExpressionVisitor ev)
        {
            return new SymInfo[0];
        }

        public override SymInfo[] GetNamesInAllTopScopes(bool all_names, ExpressionVisitor ev, bool is_static)
        {
            return new SymInfo[0];
        }

        public override string ToString()
        {
            return si.description;
        }
    }
    /*public class ClassScope : BaseScope
    {
        public override SymInfo[] GetName(string name)
        {
			
        }
		
        public override BaseScope FindName(string name)
        {
			
        }
    }*/
}
