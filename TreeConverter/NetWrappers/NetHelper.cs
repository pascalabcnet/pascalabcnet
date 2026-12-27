// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using PascalABCCompiler.SemanticTree;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

using PascalABCCompiler.TreeConverter;
using PascalABCCompiler.TreeRealization;

namespace PascalABCCompiler.NetHelper 
{
    class TypeInfo
    {
        public Type type;
        public string FullName;

        public TypeInfo(Type type, string FullName)
        {
            this.type = type;
            this.FullName = FullName;
        }
    }

    class TypeNamespaceInfo
    {
        public TypeInfo type_info;
        public using_namespace us_ns;

        public TypeNamespaceInfo(TypeInfo type_info, using_namespace us_ns)
        {
            this.type_info = type_info;
            this.us_ns = us_ns;
        }
    }

    class FoundInfo
    {
        public bool exists;
        public List<TypeNamespaceInfo> type_infos;

        public FoundInfo(bool exists, TypeInfo TypeInfo=null, using_namespace un=null)
        {
            this.exists = exists;
            if (exists)
            {
                type_infos = new List<TypeNamespaceInfo>();
                type_infos.Add(new TypeNamespaceInfo(TypeInfo,un));
            }
        }

        public TypeInfo GetTypeByNamespaceList(using_namespace_list unl)
        {
            foreach (TypeNamespaceInfo tni in type_infos)
            {
                foreach (using_namespace un in unl)
                {
                    if (tni.us_ns != null && string.Compare(un.namespace_name, tni.us_ns.namespace_name, true) == 0)
                    {
                        return tni.type_info;
                    }
                }
                if (tni.us_ns == null)
                    return tni.type_info;
            }
            return null;
        }
        
        public List<TypeInfo> GetTypesByNamespaceList(using_namespace_list unl)
        {
            List<TypeInfo> types = new List<TypeInfo>();
            foreach (TypeNamespaceInfo tni in type_infos)
            {
                foreach (using_namespace un in unl)
                {
                    if (tni.us_ns != null && string.Compare(un.namespace_name, tni.us_ns.namespace_name, true) == 0)
                    {
                        types.Add(tni.type_info);
                    }
                }
                if (tni.us_ns == null)
                    types.Add(tni.type_info);
            }
            return types;
        }
    }

	public class NetScope : SymbolTable.DotNETScope {
		//private base_scope _up_scope;

        private PascalABCCompiler.TreeRealization.using_namespace_list _unar;
		internal System.Reflection.Assembly _assembly;

		private SymbolTable.TreeConverterSymbolTable _tcst;
		internal Type entry_type = null;
        private List<Type> UnitTypes = null;

        public NetScope(PascalABCCompiler.TreeRealization.using_namespace_list unar,
            SymbolTable.TreeConverterSymbolTable tcst) : base(tcst)
        {
            _unar = unar;

            _tcst = tcst;
        }

        public NetScope(PascalABCCompiler.TreeRealization.using_namespace_list unar,System.Reflection.Assembly assembly,
			SymbolTable.TreeConverterSymbolTable tcst) : base(tcst)
		{
			_unar=unar;
			_assembly=assembly;
			UnitTypes = NetHelper.init_namespaces(assembly);
            if (UnitTypes.Count > 0)
            {
                entry_type = GetEntryType();
            }

			_tcst=tcst;
		}

        private Type GetEntryType()
        {
            if (_unar.Count > 0)
            {
                for (int i = 0; i < UnitTypes.Count; i++)
                {
                    if (string.Compare(UnitTypes[i].Name, _unar[0].namespace_name, true) == 0)
                        return UnitTypes[i];
                }
                return UnitTypes[0];
            }
            else
            {
                return UnitTypes[0];
            }
        }

        public Assembly Assembly
        {
            get
            {
                return _assembly;
            }
        }

        public PascalABCCompiler.TreeRealization.using_namespace_list used_namespaces
		{
			get
			{
				return _unar;
			}
            set
            {
                _unar = value;
            }
		}
		
		/*public override base_scope top_scope
		{
			get
			{
				return _up_scope;
			}
		}*/

        public override List<SymbolInfo> Find(string name, SymbolTable.Scope CurrentScope)
        {
            List<SymbolInfo> sil = null;
            string full_ns = null;
            if (NetHelper.IsNetNamespace(name, _unar, out full_ns) == true)
            {
                compiled_namespace_node cnn = compiled_namespace_node.get_compiled_namespace(full_ns, _tcst);//new compiled_namespace_node(full_ns, _tcst);
                sil = new List<SymbolInfo> { new SymbolInfo(cnn) };
            }
            else
            {
                //Type t = Type.GetType("System."+name,false,true);
                Type t = null;
                t = NetHelper.FindType(name, _unar);
                if (t != null)
                {
                    compiled_type_node ctn = compiled_type_node.get_type_node(t, _tcst);
                    sil = new List<SymbolInfo> { new SymbolInfo(ctn) };
                }
                else
                {
                    if (entry_type != null)
                    {
                        type_node pas_tn = NetHelper.FindCompiledPascalType(entry_type.Namespace + "." + name);
                        if (pas_tn != null)
                        {
                            sil = new List<SymbolInfo> { new SymbolInfo(pas_tn) };
                            return sil;
                        }
                        else
                        {
                            template_class tc = NetHelper.FindCompiledTemplateType(entry_type.Namespace + "." + name);
                            if (tc != null)
                            {
                                sil = new List<SymbolInfo> { new SymbolInfo(tc) };
                                return sil;
                            }
                        }
                    }
                    if (SemanticRulesConstants.AllowGlobalVisibilityForPABCDll && entry_type != null)
                    {
                        t = NetHelper.FindType(entry_type.Namespace + "." + name);
                        if (t != null) sil = new List<SymbolInfo> { new SymbolInfo(compiled_type_node.get_type_node(t)) };
                        else
                        {
                            object[] attrs = entry_type.GetCustomAttributes(false);
                            for (int j = 0; j < attrs.Length; j++)
                                if (attrs[j].GetType().Name == StringConstants.global_attr_name)
                                {
                                    sil = NetHelper.FindName(entry_type, name);
                                    if (sil != null) break;
                                }
                        }
                        if (sil == null && UnitTypes.Count > 1)
                        {
                            for (int j = 0; j < _unar.Count; j++)
                            {
                                t = in_type_list(_unar[j].namespace_name);
                                if (t != null)
                                {
                                    sil = NetHelper.FindName(t, name);
                                    if (sil != null)
                                        break;
                                }
                            }
                        }
                    }
                }
            }
			return sil;
		}

        private Type in_type_list(string name)
        {
            for (int i = 1; i < UnitTypes.Count; i++)
            {
                if (string.Compare(UnitTypes[i].Name, name, true) == 0)
                    return UnitTypes[i];
            }
            return null;
        }
        public override string ToString()
        {
            return Assembly.ToString();
        }
    }
	
	public class NetTypeScope : SymbolTable.DotNETScope {
		//private base_scope _up_scope;
		private Type type_info;

		public NetTypeScope(Type type_info,SymbolTable.DSSymbolTable tcst) : base(tcst)
		{
			this.type_info = type_info;
		}
		
		/*public override base_scope top_scope
		{
			get
			{
				return _up_scope;
			}
		}*/
		
		public Type TypeInfo {
			get {
				return type_info;
			}
			
			set {
				type_info = value;
			}
		}
		
        public override List<SymbolInfo> Find(string name, SymbolTable.Scope CurrentScope)
        {
            return NetHelper.FindName(type_info, name);
        }
    }
	
	public static class NetHelper {
        private static CompilerReflectionCacheState cache { get { return CompilerReflectionCaches.Current; } }
        private static Dictionary<string, Type> namespaces { get { return cache.Namespaces; } }
        private static Dictionary<string, object> types { get { return cache.Types; } }
        private static Dictionary<string, FoundInfo> type_search_cache { get { return cache.TypeSearch; } }
		private static Dictionary<string, object> compiled_pascal_types { get { return cache.CompiledPascalTypes; } }
		/*private static Hashtable methods;
		private static Hashtable properties;
		private static Hashtable fields;*/
        //ssyy-
		//private static Hashtable interfaces;
        //\ssyy-
		private static Dictionary<Type, Dictionary<string, List<MemberInfo>>> members { get { return cache.Members; } }
		//private static Hashtable meth_nodes;
		private static Dictionary<PropertyInfo, compiled_property_node> prop_nodes { get { return cache.PropertyNodes; } }
		private static Dictionary<MemberInfo, definition_node> field_nodes { get { return cache.FieldNodes; } }
        private static Dictionary<ConstructorInfo, compiled_constructor_node> constr_nodes { get { return cache.ConstructorNodes; } }
		private static HashSet<Type> stand_types { get { return cache.StandardTypes; } }
        private static Dictionary<Assembly, Dictionary<int, Type>> type_handles { get { return cache.TypeHandles; } }
        private static Dictionary<Type, Dictionary<int, MethodInfo>> method_handles { get { return cache.MethodHandles; } }
        private static Dictionary<Type, Dictionary<int, ConstructorInfo>> constr_handles { get { return cache.ConstructorHandles; } }
        private static Dictionary<Type, Dictionary<int, FieldInfo>> field_handles { get { return cache.FieldHandles; } }
        private static HashSet<Assembly> assemblies { get { return cache.Assemblies; } }
        private static Dictionary<int, Type> special_types { get { return cache.SpecialTypes; } }
        private static Dictionary<string, Type[]> ns_types { get { return cache.NamespaceTypes; } }
		private static Type memberInfo;
        private static Dictionary<Assembly, HashSet<string>> namespace_assemblies { get { return cache.AssemblyNamespaces; } }
        // Kept as a field for binary compatibility with existing CodeCompletion builds.
        public static HashSet<Assembly> cur_used_assemblies = cache.CurrentUsedAssemblies;
        private static HashSet<Type> cached_type_extensions { get { return cache.CachedTypeExtensions; } }
		public static Type DelegateType;
        public static Type EnumType;
        public static Type ArrayType;
		public static Type void_type;
		public static Type MulticastDelegateType;
        public static Type ExtensionAttributeType;
        public static MethodInfo AddToDictionaryMethod;
        public static bool UsePABCRtl;
        public static Assembly SystemCoreAssembly;
        private static Dictionary<Type,MethodInfo[]> extension_methods { get { return cache.ExtensionMethods; } }
        private static Dictionary<Type,List<MethodInfo>> type_extensions { get { return cache.TypeExtensions; } }
        private static Dictionary<Type, Type> arrays_with_extension_methods { get { return cache.ArraysWithExtensionMethods; } }
        private static Dictionary<Type, Type> generics_with_extension_methods { get { return cache.GenericsWithExtensionMethods; } }
        private static Dictionary<int, List<MethodInfo>> generic_array_type_extensions { get { return cache.GenericArrayTypeExtensions; } }
        private static List<MethodInfo> generic_parameter_type_extensions { get { return cache.GenericParameterTypeExtensions; } }
        public static Type PABCSystemType = null;
        public static Type PT4Type = null;
        public static Type StringType = typeof(string);
        public static Dictionary<string, List<int>> generics_names = new Dictionary<string, List<int>>();
        private static Dictionary<string, MemberInfo> member_cache { get { return cache.MemberCache; } }

        public static void reset()
        {
            if (cur_used_assemblies == null)
                cur_used_assemblies = new HashSet<Assembly>();
            cur_used_assemblies.Clear();
            cur_used_assemblies.Add(typeof(string).Assembly);
#if PABCNET_LEGACY
            cur_used_assemblies.Add(typeof(Microsoft.CSharp.CSharpCodeProvider).Assembly);
#endif
            type_search_cache.Clear();
        }

#if PABCNET_MODERN
        internal static void ResetDynamicReferenceCaches()
        {
            SystemLibrary.SystemLibrary.ResetDynamicReferenceTypeOperators();
            CompilerReflectionCacheState replacement = CompilerReflectionCaches.Replace();
            cur_used_assemblies = replacement.CurrentUsedAssemblies;
            entry_types = replacement.EntryTypes;
        }

        private static void RemoveAssemblyReferences(Assembly assembly)
        {
            cache.RemoveAssembly(assembly);
        }

        // Runs after Compiler.Reset(), when the previous semantic tree is no longer active.
        internal static void PrepareCollectibleReferencesForCompilation(bool forceReload)
        {
            CollectibleReferenceManager.BeginCompilation();
            // Missing package files may be restored later in this compilation.
            if (!forceReload && !CollectibleReferenceManager.CurrentGenerationHasChanged(false))
                return;

            ResetCollectibleReferenceGeneration();
        }

        internal static void ValidateCollectibleReferencesForCompilation(IEnumerable<string> originalReferencePaths)
        {
            try
            {
                CollectibleReferenceManager.ValidateNoConflictingAssemblies(originalReferencePaths);
            }
            catch (FileLoadException)
            {
                CollectibleReferenceManager.MarkValidationFailure();
                throw;
            }
        }

        internal static void PrepareCollectibleReferenceSetForCompilation(
            IEnumerable<string> assemblyPaths, IEnumerable<string> originalReferencePaths)
        {
            ValidateCollectibleReferencesForCompilation(originalReferencePaths);
            var paths = new List<string>(assemblyPaths);
            bool hasLoadedAssemblies =
                CollectibleReferenceManager.GetCurrentAssemblies().Length != 0;
            // Package files may have been absent at the start of Compile() and
            // restored since then. Compare the restored bytes before reusing refs.
            if (hasLoadedAssemblies && CollectibleReferenceManager.CurrentGenerationHasChanged())
            {
                ResetCollectibleReferenceGeneration();
                hasLoadedAssemblies = false;
            }
            if (CollectibleReferenceManager.RegisterReferencePaths(paths) && hasLoadedAssemblies)
            {
                ResetCollectibleReferenceGeneration();
                CollectibleReferenceManager.RegisterReferencePaths(paths);
            }
            CollectibleReferenceManager.WriteStatistics();
        }

        // IntelliSense loads package assemblies without running a compiler pass.
        public static void ValidateIntelliSenseReferencePaths(IEnumerable<string> assemblyPaths)
        {
            // Documents have separate graphs; never mix them with a previous
            // compiler pass or another open document's validated roots.
            CollectibleReferenceManager.ValidateNoConflictingAssemblies(assemblyPaths, false);
        }

        // Register all package directories first so cross-package dependencies
        // can be resolved even when their assemblies live in different folders.
        public static void RegisterIntelliSenseReferencePaths(IEnumerable<string> assemblyPaths)
        {
            RegisterIntelliSenseReferencePaths(assemblyPaths, null);
        }

        public static void RegisterIntelliSenseReferencePaths(
            IEnumerable<string> assemblyPaths, Action beforeReload)
        {
            var paths = new List<string>(assemblyPaths);
            Assembly[] loadedAssemblies = CollectibleReferenceManager.GetCurrentAssemblies();
            bool changed = CollectibleReferenceManager.CurrentGenerationHasChanged();
            if (!changed)
            {
                var loadedPaths = new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase);
                foreach (Assembly assembly in loadedAssemblies)
                {
                    string loadedPath;
                    if (assm_full_paths.TryGetValue(assembly, out loadedPath))
                        loadedPaths[assembly.GetName().Name] = Path.GetFullPath(loadedPath);
                }
                foreach (string path in paths)
                {
                    string fullPath = Path.GetFullPath(path);
                    string simpleName = Path.GetFileNameWithoutExtension(fullPath);
                    if (loadedPaths.Count != 0 && !loadedPaths.ContainsKey(simpleName))
                        simpleName = CollectibleReferenceManager.GetSimpleName(fullPath);
                    string loadedPath;
                    if (loadedPaths.TryGetValue(simpleName, out loadedPath) &&
                        !string.Equals(loadedPath, fullPath, StringComparison.OrdinalIgnoreCase))
                        changed = true;
                    if (changed)
                        break;
                }
            }
            if (changed)
            {
                beforeReload?.Invoke();
                ResetCollectibleReferenceGeneration();
            }
            foreach (string path in paths)
                CollectibleReferenceManager.AddSearchDirectory(path);
        }

        private static void ResetCollectibleReferenceGeneration()
        {
            Assembly[] loadedAssemblies = CollectibleReferenceManager.GetCurrentAssemblies();
            cache.ResetConversionCaches();
            SystemLibrary.SystemLibrary.ResetDynamicReferenceTypeOperators();
            foreach (Assembly assembly in loadedAssemblies)
                RemoveAssemblyReferences(assembly);
            CollectibleReferenceManager.StartNextGeneration();
        }
#endif

        private static Dictionary<string, Assembly> ass_name_cache { get { return cache.AssembliesByName; } }
        private static Dictionary<Assembly, DateTime> file_dates { get { return cache.AssemblyFileDates; } }
        private static Dictionary<Assembly, string> assm_full_paths { get { return cache.AssemblyFullPaths; } }


		public static bool IsAssemblyChanged(string name)
		{
			if (name == null) return false;
			ass_name_cache.TryGetValue(name, out var a);
			if (a != null)
			{
				if (System.IO.File.GetLastWriteTime(name) != file_dates[a])
					return true;
				return false;
			}
			else 
			return false;
		}

		public static Assembly LoadAssembly(string name, bool use_load_from = false)
		{
            if (name == null) return null;
            ass_name_cache.TryGetValue(name, out var a);
            if (a == null && name.IndexOf(System.IO.Path.DirectorySeparatorChar) == -1)
                ass_name_cache.TryGetValue(System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), name), out a);
            if (a != null)
			{
#if PABCNET_MODERN
                if (a == typeof(object).Assembly || a.GetName().Name == "System.Runtime")
                    return a;
#endif
				if (System.IO.File.GetLastWriteTime(name) == file_dates[a])
					return a;
				namespace_assemblies.Remove(a);
				assemblies.Remove(a);
				cur_used_assemblies.Remove(a);
				ns_types.Clear();
                
				Type[] tarr = a.GetTypes();
			    foreach(Type t in tarr)
			    {
				    if (t.Namespace != "" && t.Namespace != null)
				    {
					    string s = t.Namespace;
					    int pos = s.LastIndexOf('.');
					    namespaces.Remove(s);
                        
					    while (pos != -1) 
					    {
					    	s = s.Substring(0,pos);
					    	pos = s.LastIndexOf('.');
					    	//if (pos == -1)
					    	namespaces.Remove(s);
					    }
				    }
				    if (t.Name.StartsWith("%"))
				    {
				    	types.Remove(t.Namespace+"."+t.Name.Substring(1));
				    }
				    else
				    types.Remove(t.FullName);
                    if (t == ExtensionAttributeType)
                    {
                        ExtensionAttributeType = null;
                        extension_methods.Clear();
                    }
                    if (type_extensions.ContainsKey(t))
                        type_extensions.Remove(t);
			    }
			}
			//if (!System.IO.Path.GetFileName(name).ToLower().Contains("microsoft.directx"))
#if PABCNET_MODERN
            string assemblyFileName = Path.GetFileName(name);
            if (assemblyFileName.Equals("System.Private.CoreLib.dll", StringComparison.OrdinalIgnoreCase))
                a = typeof(object).Assembly;
            else if (assemblyFileName.Equals("System.Runtime.dll", StringComparison.OrdinalIgnoreCase))
                a = Assembly.Load("System.Runtime");
            else if (!NetCoreSystemReferences.IsRuntimeAssembly(name))
                a = CollectibleReferenceManager.Load(name);
            else
                // Framework types must have one identity. Loading runtime DLLs
                // from bytes duplicates e.g. Drawing.Point versus the Point in
                // WinForms/Graphics signatures. User DLLs remain collectible.
                a = NetCoreSystemReferences.LoadRuntimeAssembly(name);
#else
            try
            {
                var bytes = File.ReadAllBytes(name);
                a = Assembly.Load(bytes);
            }
            catch (Exception ex)
            {
                a = System.Reflection.Assembly.LoadFrom(name);
            }
#endif
            ass_name_cache[name] = a;
            assm_full_paths[a] = name;
            file_dates[a] = System.IO.File.GetLastWriteTime(name);
            return a;
		}
		
		private static void collect_internal()
		{
			
		}
		
		
        // Kept as a field for binary compatibility with existing CodeCompletion builds.
        public static Dictionary<Assembly, List<Type>> entry_types = cache.EntryTypes;
        private static string curr_inited_assm_path = null;

        private static void ClearTypeSearchMisses(string addedName = null)
        {
            List<string> missing = null;
            foreach (var entry in type_search_cache)
                if (!entry.Value.exists && (addedName == null || types.Comparer.Equals(entry.Key, addedName)))
                {
                    if (missing == null) missing = new List<string>();
                    missing.Add(entry.Key);
                }
            if (missing != null)
                foreach (string name in missing)
                    type_search_cache.Remove(name);
        }

        public static List<Type> init_namespaces(System.Reflection.Assembly _assembly)
        {
            Assembly assembly = assemblies.Contains(_assembly) ? _assembly : null;
            List<string> nss = new List<string>();
            cur_used_assemblies.Add(_assembly);
#if PABCNET_MODERN
            if (WpfTypeIndex.Current?.GetNamespaces(_assembly) != null)
                return new List<Type>();
#endif
            bool extensionsAdded = false;
            Type entry_type = null;
            if ( !entry_types.TryGetValue(_assembly, out var unit_types) )
                unit_types = new List<Type>();
            if (assembly == null)
            {
                // Only a newly indexed DLL invalidates global misses. Keep all
                // successful lookups and member tables, including their identities.
                ClearTypeSearchMisses();
                // Types from a newly loaded assembly can change namespace completion.
                ns_types.Clear();
                Type[] tarr = _assembly.GetTypes();
                //Hashtable ns_ht = new Hashtable(CaseInsensitiveHashCodeProvider.Default,CaseInsensitiveComparer.Default);
                var ns_ht = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
                foreach (Type t in tarr)
                {
                    if (t.IsNotPublic)
                        continue;
                    if (t.Namespace != "" && t.Namespace != null && t.FullName.IndexOf('$') == -1)
                    {
                        string s = t.Namespace;
                        int pos = s.LastIndexOf('.');
                        //if (pos == -1) 
                        //if (namespaces[s] == null) ns_ht.Add(s,s);
                        ns_ht.Add(s);
                        namespaces[s] = t;
                        // SSM 17.05.19 Запретил uses Reflection: https://github.com/pascalabcnet/pascalabcnet/issues/1941
                        /*if (pos != -1)
                        {
                            string[] sub_ns_arr = s.Split('.');
                            string sub_ns_str = sub_ns_arr[sub_ns_arr.Length - 1];
                            namespaces[sub_ns_str] = t;
                            ns_ht[sub_ns_str] = s;
                            int ind = sub_ns_arr.Length - 2;
                            while (ind != 0)
                            {
                                sub_ns_str = sub_ns_arr[ind] + "." + sub_ns_str;
                                ind--;
                            }
                        }*/
                        while (pos != -1)
                        {
                            s = s.Substring(0, pos);
                            pos = s.LastIndexOf('.');
                            //if (pos == -1)
                            if (!namespaces.ContainsKey(s))
                                namespaces[s] = t;
                            ns_ht.Add(s);
                        }
                    }
                    TypeInfo ti = new TypeInfo(t, t.FullName);
                    types[t.FullName] = ti;
                    string short_name = t.Name;
                    types.TryGetValue(short_name, out object o2);

                    if (o2 == null)
                        types[short_name] = ti;
                    else
                    {
                        if (o2 is TypeInfo)
                        {
                            List<TypeInfo> type_lst = new List<TypeInfo>();
                            type_lst.Add(o2 as TypeInfo);
                            type_lst.Add(ti);
                            types[short_name] = type_lst;
                        }
                        else if (o2 is List<TypeInfo>)
                        {
                            (o2 as List<TypeInfo>).Add(ti);
                        }
                    }

                    AddGenericInfo(t);
                    if (ExtensionAttributeType != null && t.GetCustomAttributes(ExtensionAttributeType, false).Length > 0)
                    {
                        MethodInfo[] meths = t.GetMethods(BindingFlags.Public | BindingFlags.Static);
                        List<MethodInfo> ext_meths = new List<MethodInfo>();
                        if (!extension_methods.ContainsKey(t))
                        {
                            foreach (MethodInfo mi in meths)
                                if (mi.GetCustomAttributes(ExtensionAttributeType, false).Length > 0)
                                {
                                    ext_meths.Add(mi);
                                    extensionsAdded = true;
                                    ParameterInfo[] prms = mi.GetParameters();
                                    if (prms.Length > 0)
                                    {

                                        List<MethodInfo> mths = null;
                                        List<MethodInfo> mths2 = null;
                                        Type tmp = prms[0].ParameterType;
                                        if (tmp.IsGenericType)
                                        {
                                            tmp = tmp.GetGenericTypeDefinition();
                                        }
                                        if (!type_extensions.TryGetValue(tmp, out mths))
                                        {
                                            mths = new List<MethodInfo>();
                                            type_extensions.Add(tmp, mths);
                                        }
                                        if ((tmp.BaseType == DelegateType || tmp.BaseType == MulticastDelegateType))
                                        {
                                            List<MethodInfo> mths3 = null;
                                            if (!type_extensions.TryGetValue(DelegateType, out mths3))
                                            {
                                                mths3 = new List<MethodInfo>();
                                                type_extensions.Add(DelegateType, mths3);
                                            }
                                            mths3.Add(mi);
                                        }
                                        mths.Add(mi);
                                        if (tmp.IsArray && !generic_array_type_extensions.TryGetValue(tmp.GetArrayRank(), out mths2))
                                        {
                                            mths2 = new List<MethodInfo>();
                                            generic_array_type_extensions.Add(tmp.GetArrayRank(), mths2);
                                        }
                                        if (mths2 != null)
                                            mths2.Add(mi);

                                        // Arrays whose element type is a Pascal generic
                                        // parameter have System.Array as their reflected
                                        // base; there is no concrete CLR T[] to search yet.
                                        if (tmp.IsArray)
                                        {
                                            List<MethodInfo> arrayBaseMethods;
                                            if (!type_extensions.TryGetValue(ArrayType, out arrayBaseMethods))
                                            {
                                                arrayBaseMethods = new List<MethodInfo>();
                                                type_extensions.Add(ArrayType, arrayBaseMethods);
                                            }
                                            arrayBaseMethods.Add(mi);
                                        }
                                        if (tmp.IsGenericParameter && !generic_parameter_type_extensions.Contains(mi))
                                            generic_parameter_type_extensions.Add(mi);
                                    }
                                }
                            extension_methods.Add(t, ext_meths.ToArray());
                        }
                    }
                    if (t.Name == t.Namespace)
                    {
                        object[] attrs = t.GetCustomAttributes(false);
                        foreach (Attribute attr in attrs)
                        {
                            if (attr.GetType().Name == StringConstants.global_attr_name)
                            {
                                entry_type = t;
                                unit_types.Insert(0, t);
                                entry_types[_assembly] = unit_types;

                                break;
                            }
                            else if (attr.GetType().Name == StringConstants.class_unit_attr_name)
                            {
                                if (_assembly.ManifestModule.ScopeName == StringConstants.pabc_rtl_dll_name)
                                {
                                    if (t.Name == StringConstants.pascalSystemUnitName)
                                        PABCSystemType = t;
                                    else if (t.Name == "PT4")
                                        PT4Type = t;
                                }
                                unit_types.Add(t);
                                break;
                            }
                        }
                    }
                    else if (t.Name.StartsWith("%"))
                    {
                        object[] attrs = t.GetCustomAttributes(false);
                        if (attrs.Length == 1)
                        {
                            Type attr_t = attrs[0].GetType();
                            if (attr_t.FullName == StringConstants.file_of_attr_name)
                            {
                                object o = attr_t.GetField("Type", BindingFlags.Public | BindingFlags.Instance).GetValue(attrs[0]);
                                if (o is Type)
                                    attr_t = o as Type;
                                else
                                    attr_t = _assembly.GetType(o as string, false);
                                if (PascalABCCompiler.TreeConverter.compilation_context.instance != null && PascalABCCompiler.TreeConverter.compilation_context.instance.syntax_tree_visitor.CompiledUnit != null && PascalABCCompiler.TreeConverter.compilation_context.instance.converted_namespace != null)
                                {
                                    type_node tn = CreatePascalType(attr_t);
                                    if (tn != null)
                                        tn = PascalABCCompiler.TreeConverter.compilation_context.instance.create_typed_file_type(tn, null);
                                    else
                                        tn = PascalABCCompiler.TreeConverter.compilation_context.instance.create_typed_file_type(compiled_type_node.get_type_node(attr_t), null);
                                    compiled_pascal_types[t.Namespace + "." + t.Name.Substring(1)] = tn;
                                }
                                else
                                {
                                    compiled_pascal_types[t.Namespace + "." + t.Name.Substring(1)] = t;
                                }
                            }
                            else if (attr_t.FullName == StringConstants.set_of_attr_name)
                            {
                                object o = attr_t.GetField("Type", BindingFlags.Public | BindingFlags.Instance).GetValue(attrs[0]);
                                if (o is Type)
                                    attr_t = o as Type;
                                else
                                {
                                    attr_t = t.Assembly.GetType(o as string, false);

                                }
                                if (PascalABCCompiler.TreeConverter.compilation_context.instance != null && PascalABCCompiler.TreeConverter.compilation_context.instance.syntax_tree_visitor.CompiledUnit != null && PascalABCCompiler.TreeConverter.compilation_context.instance.converted_namespace != null)
                                {
                                    type_node tn = CreatePascalType(attr_t);
                                    if (tn != null)
                                        tn = PascalABCCompiler.TreeConverter.compilation_context.instance.create_set_type(tn, null);
                                    else
                                        tn = PascalABCCompiler.TreeConverter.compilation_context.instance.create_set_type(compiled_type_node.get_type_node(attr_t), null);
                                    compiled_pascal_types[t.Namespace + "." + t.Name.Substring(1)] = tn;
                                }
                                else
                                {
                                    compiled_pascal_types[t.Namespace + "." + t.Name.Substring(1)] = t;
                                }
                            }
                            else if (attr_t.FullName == StringConstants.short_string_attr_name)
                            {
                                int len = (int)attr_t.GetField("Length", BindingFlags.Public | BindingFlags.Instance).GetValue(attrs[0]);
                                if (PascalABCCompiler.TreeConverter.compilation_context.instance != null && PascalABCCompiler.TreeConverter.compilation_context.instance.syntax_tree_visitor.CompiledUnit != null && PascalABCCompiler.TreeConverter.compilation_context.instance.converted_namespace != null)
                                {
                                    type_node tn = PascalABCCompiler.TreeConverter.compilation_context.instance.create_short_string_type(len, null);
                                    compiled_pascal_types[t.Namespace + "." + t.Name.Substring(1)] = tn;
                                }
                                else
                                {
                                    compiled_pascal_types[t.Namespace + "." + t.Name.Substring(1)] = t;
                                }
                            }
                            else if (attr_t.FullName == StringConstants.template_class_attr_name)
                            {
                                compiled_pascal_types[t.Namespace + "." + t.Name.Substring(1)] = t;
                            }
                            else if (attr_t.FullName == StringConstants.type_synonim_attr_name)
                            {
                                object o = attr_t.GetField("Type", BindingFlags.Public | BindingFlags.Instance).GetValue(attrs[0]);
                                if (o is Type)
                                    attr_t = o as Type;
                                else
                                    attr_t = _assembly.GetType(o as string, false);
                                if (attr_t != null)
                                {
                                    type_node tn = CreatePascalType(attr_t);
                                    if (tn != null)
                                        compiled_pascal_types[t.Namespace + "." + t.Name.Substring(1)] = tn;
                                    else
                                        types[t.Namespace + "." + t.Name.Substring(1)] = new TypeInfo(attr_t, attr_t.FullName);
                                }
                            }
                        }
                    }
                }
                namespace_assemblies[_assembly] = ns_ht;
                assemblies.Add(_assembly);
                // Metadata callbacks may have searched before the whole DLL
                // was indexed. Such misses are not valid for the completed index.
                ClearTypeSearchMisses();
                if (extensionsAdded)
                {
                    // A new DLL can extend types whose metadata was cached earlier.
                    // Append its candidates in place; unchanged DLLs do not enter here.
                    foreach (var receiver in members)
                        AddKnownExtensionMembers(receiver.Key, receiver.Value);
                }
            }
            return unit_types;
        }

        private static template_class CreateTemplateClassType(Type t)
        {
            if (t == null)
                return null;
            object[] attrs = t.GetCustomAttributes(false);
            if (attrs.Length == 1)
            {
                Type attr_t = attrs[0].GetType();
                byte[] tree = (byte[])attr_t.GetField("Tree", BindingFlags.Public | BindingFlags.Instance).GetValue(attrs[0]);
                return PascalABCCompiler.TreeConverter.compilation_context.instance.create_template_class(t.FullName, tree);
            }
            return null;
        }

        private static type_node CreatePascalType(Type t)
        {
            if (t == null) 
                return null;
            object[] attrs = t.GetCustomAttributes(false);
            bool not_pascal_type = false;
            if (attrs.Length == 1)
            {
                Type attr_t = attrs[0].GetType();
                if (attr_t.FullName == StringConstants.file_of_attr_name)
                {
                    object o = attr_t.GetField("Type", BindingFlags.Public | BindingFlags.Instance).GetValue(attrs[0]);
                    if (o is Type)
                        attr_t = o as Type;
                    else
                    {
                        attr_t = t.Assembly.GetType(o as string, false);
                        if (attr_t != null)
                        {
                            type_node tn = CreatePascalType(attr_t);
                            if (tn != null)
                                return PascalABCCompiler.TreeConverter.compilation_context.instance.create_typed_file_type(tn, null);
                        }
                    }
                    return PascalABCCompiler.TreeConverter.compilation_context.instance.create_typed_file_type(compiled_type_node.get_type_node(attr_t), null);
                }
                else if (attr_t.FullName == StringConstants.set_of_attr_name)
                {
                    object o = attr_t.GetField("Type", BindingFlags.Public | BindingFlags.Instance).GetValue(attrs[0]);
                    if (o is Type)
                        attr_t = o as Type;
                    else
                    {
                        attr_t = t.Assembly.GetType(o as string, false);
                        if (attr_t != null)
                        {
                            type_node tn = CreatePascalType(attr_t);
                            if (tn != null)
                                return PascalABCCompiler.TreeConverter.compilation_context.instance.create_set_type(tn, null);
                        }
                    }
                    return PascalABCCompiler.TreeConverter.compilation_context.instance.create_set_type(compiled_type_node.get_type_node(attr_t), null);
                }
                else if (attr_t.FullName == StringConstants.short_string_attr_name)
                {
                    int len = (int)attr_t.GetField("Length", BindingFlags.Public | BindingFlags.Instance).GetValue(attrs[0]);
                    return PascalABCCompiler.TreeConverter.compilation_context.instance.create_short_string_type(len, null);
                }
                else if (attr_t.FullName == StringConstants.template_class_attr_name)
                {
                    return null;
                    
                }
                else
                    not_pascal_type = true;
            }
            else
                not_pascal_type = true;
            if (not_pascal_type)
            {
                if (t.IsPointer)
                {
                    if (t.GetElementType() == void_type)
                        return SystemLibrary.SystemLibrary.pointer_type;
                    else
                    {
                        type_node elem_t = CreatePascalType(t.GetElementType());
                        return elem_t.ref_type;
                    }
                }
                else
                    return compiled_type_node.get_type_node(t, SystemLibrary.SystemLibrary.syn_visitor.SymbolTable);
            }
            return null;
        }
                    	
		public static bool IsEntryType(Type t)
		{
			object[] attrs = t.GetCustomAttributes(false);
			for (int j=0; j<attrs.Length; j++)
			if (attrs[j].GetType().Name == StringConstants.global_attr_name
                || attrs[j].GetType().Name == StringConstants.class_unit_attr_name)
			{
				return true;
			}
			return false;
		}
		
        public static bool NamespaceExists(string Namespace)
        {
#if PABCNET_MODERN
            if (WpfTypeIndex.Current?.HasNamespace(Namespace) == true) return true;
#endif
            namespaces.TryGetValue(Namespace, out var t);

            if (t != null && cur_used_assemblies.Contains(t.Assembly)) return true;
            foreach (Assembly a in namespace_assemblies.Keys)
                if (cur_used_assemblies.Contains(a) && namespace_assemblies[a].Contains(Namespace))
                    return true;
            return false;
        }

        static NetHelper()
        {
            //scope = new NetScope(null,null);
            //namespaces = new Hashtable(1024, CaseInsensitiveHashCodeProvider.Default,CaseInsensitiveComparer.Default);
            //ssyy-
            //interfaces = new Hashtable();
            //\ssyy-
            //types = new Hashtable(1024, CaseInsensitiveHashCodeProvider.Default, CaseInsensitiveComparer.Default);
            //ass_name_cache = new Hashtable(CaseInsensitiveHashCodeProvider.Default, CaseInsensitiveComparer.Default);
            //methods = new Hashtable();
            //properties = new Hashtable();
            //fields = new Hashtable();
            //meth_nodes = new Hashtable();
            //ns_types = new Hashtable(CaseInsensitiveHashCodeProvider.Default, CaseInsensitiveComparer.Default);
            memberInfo = typeof(MemberInfo);
            //stand_types[typeof(decimal)]=stand_types;
            //stand_types[NetHelper.void_ptr_type] = stand_types;
            DelegateType = typeof(Delegate);
            MulticastDelegateType = typeof(MulticastDelegate);
            void_type = typeof(void);
            AddSpecialType(void_ptr_type);
            AppDomain.CurrentDomain.AssemblyResolve +=new ResolveEventHandler(CurrentDomain_AssemblyResolve);
            ExtensionAttributeType = typeof(System.Runtime.CompilerServices.ExtensionAttribute);
            SystemCoreAssembly = ExtensionAttributeType.Assembly;
            EnumType = typeof(Enum);
            ArrayType = typeof(Array);
            AddToDictionaryMethod = typeof(Dictionary<string, object>).GetMethod("Add");
        }

        public static string GetAssemblyDirectory(Assembly assm)
        {
            string path;
            if (assm_full_paths.TryGetValue(assm, out path))
            {
                return Path.GetDirectoryName(path);
            }
            return null;
        }

        private static Assembly CurrentDomain_AssemblyResolve(object sender, ResolveEventArgs args)
        {
            try
            {
                
                if (curr_inited_assm_path != null)
                {
                    Assembly assm = null;
                    string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(curr_inited_assm_path), args.Name.Substring(0, args.Name.IndexOf(",")) + ".dll");
                    if (!System.IO.File.Exists(path))
                        path = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), args.Name.Substring(0, args.Name.IndexOf(",")) + ".dll");
                    if (System.IO.File.Exists(path))
                        assm = LoadAssembly(path, true);
                    curr_inited_assm_path = null;

                    //return LoadAssembly(args.Name);
                    return assm;
                }
                return null;
            }
            catch
            {
                return null;
            }
        }

        private static void AddSpecialType(Type t)
        {
            special_types[t.MetadataToken] = t;
        }

        public static bool IsStandType(Type t)
        {
            return stand_types.Contains(t);
        }

        public static bool IsNetNamespace(string name, Type tt = null)
        {
#if PABCNET_MODERN
            if (WpfTypeIndex.Current?.HasNamespace(name) == true) return true;
#endif
            Type t = null;
            if (tt != null)
                t = tt;
            else
                namespaces.TryGetValue(name, out t);
            if (t != null && cur_used_assemblies.Contains(t.Assembly)) return true;
            foreach (Assembly a in namespace_assemblies.Keys)
                if (cur_used_assemblies != null && cur_used_assemblies.Contains(a) && namespace_assemblies[a].Contains(name))
                    return true;
            return false;
        }

        public static bool IsNetNamespaceInAssembly(string name, Assembly a)
        {
#if PABCNET_MODERN
            if (WpfTypeIndex.Current?.GetNamespaces(a) is string[] names)
                return Array.Exists(names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
#endif
            if (cur_used_assemblies != null && cur_used_assemblies.Contains(a) && namespace_assemblies[a].Contains(name))
                return true;
            return false;
        }

		public static bool IsNetNamespace(string name,PascalABCCompiler.TreeRealization.using_namespace_list _unar, out string full_ns)
		{
			namespaces.TryGetValue(name, out var t);
			full_ns = name;
#if PABCNET_MODERN
            if (WpfTypeIndex.Current?.HasNamespace(name) == true) return true;
#endif
			if (t != null)
			{
                if (PABCSystemType != null && t.Assembly == PABCSystemType.Assembly && !UsePABCRtl)
                    return false;
                Type tt = t;
                if (string.Compare(t.Namespace, name, true) == 0)
                {
                    full_ns = t.Namespace;
                    return true;
                }
                for (int i = 0; i < _unar.Count; i++)
                {
                    string full_name = _unar[i].namespace_name + "." + name;
                    if (string.Compare(full_name, t.Namespace, true) == 0)
                    {
                        full_ns = full_name;
                        return IsNetNamespace(name, t);
                    }
                }
                for (int i = 0; i < _unar.Count; i++)
                {
                    string full_name = _unar[i].namespace_name + "." + name;
                    if ( namespaces.TryGetValue(full_name, out t) )
                    {
                        full_ns = full_name;
                        return IsNetNamespace(full_ns, t);
                    }
                }
                if (tt.Namespace.IndexOf(name, 0, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    return true;
                }
			}
			return false;
		}
		
        public static Type void_ptr_type
        {
            get
            {
                if(SemanticRulesConstants.PoinerRealization == PoinerRealization.IntPtr)
                    return FindTypeOrCreate(StringConstants.pointer_net_type_name_intptr);
                return FindTypeOrCreate(StringConstants.pointer_net_type_name_void);
            }
        }

        public static IEnumerable<MemberInfo> GetExtensionMethods(Type t)
            => GetExtensionMethods(t, null);

        public static IEnumerable<MemberInfo> GetExtensionMethods(Type t, string requestedName)
        {
            List<MethodInfo> meths = null;
            if (SystemCoreAssembly == null || !cur_used_assemblies.Contains(SystemCoreAssembly))
                return new List<MemberInfo>();
            if (type_extensions.TryGetValue(t, out meths) || t.IsGenericType && type_extensions.TryGetValue(t.GetGenericTypeDefinition(), out meths))
            {
                //return meths.ToArray();
                meths = new List<MethodInfo>(meths);
            }
            else
            {
                meths = new List<MethodInfo>();
            }
            //meths = new List<MethodInfo>();
#if PABCNET_MODERN
            if (t.IsArray && generic_array_type_extensions.TryGetValue(t.GetArrayRank(), out var arrayMethods))
                meths.AddRange(arrayMethods);
#endif
            Type[] tt = t.GetInterfaces();
            for (int i = 0; i < tt.Length; i++)
            {
                meths.AddRange((MethodInfo[])GetExtensionMethodsNoRecursive(tt[i]));
            }
            if (t.BaseType != null)
                meths.AddRange((MethodInfo[])GetExtensionMethods(t.BaseType, requestedName));
#if PABCNET_MODERN
            if (WpfTypeIndex.Current is WpfTypeIndex index)
                foreach (var method in index.Methods(t, requestedName))
                    if (!meths.Contains(method)) meths.Add(method);
#endif
            return meths.FindAll(method => IsExtensionAssemblyAvailable(method.DeclaringType.Assembly)).ToArray();

        }

        private static IEnumerable<MemberInfo> GetExtensionMethodsNoRecursive(Type t)
        {
            List<MethodInfo> meths = null;
            if (type_extensions.TryGetValue(t, out meths) || t.IsGenericType && type_extensions.TryGetValue(t.GetGenericTypeDefinition(), out meths))
            {
                return meths.FindAll(method => IsExtensionAssemblyAvailable(method.DeclaringType.Assembly)).ToArray();
            }
            return new List<MethodInfo>().ToArray();
        }

        private static function_node get_conversion(compiled_type_node in_type,compiled_type_node from,
            type_node to, string op_name, NetTypeScope scope)
        {
            //MethodInfo[] mia = in_type.compiled_type.GetMethods();
            List<MemberInfo> mia = GetMembers(in_type.compiled_type, op_name);
           
            foreach (MemberInfo mbi in mia)
            {
                if (!(mbi is MethodInfo))
                    continue;
                if (!(to is compiled_type_node))
                    continue;
                MethodInfo mi = mbi as MethodInfo;
                if (mi.ReturnType != (to as compiled_type_node).compiled_type)
                {
                    continue;
                }
                ParameterInfo[] piarr = mi.GetParameters();
                if (piarr.Length != 1)
                {
                    continue;
                }
                if (piarr[0].ParameterType != from.compiled_type)
                {
                    continue;
                }
                return compiled_function_node.get_compiled_method(mi);
            }
            if (scope != null)
            {
                List<SymbolInfo> sil = scope.FindOnlyInType(op_name, scope);
                if(sil != null)
                    // что будет если два одинаковых преобразования? Может ли такое быть?
                    foreach(SymbolInfo si in sil)
                    {
                        if (si.sym_info is common_namespace_function_node)
                        {
                            function_node fn = si.sym_info as function_node;
                            // SSM 17/07/24 Тут треш какой-то. fn - функция приведения типа. 
                            if (
                                // Тип возвращаемого значения fn совпадает с to
                                (fn.return_value_type == to || fn.return_value_type.original_generic == to
                                  // Тут странное условие. to - это массив, fn.return_value_type - это массив и 
                                  // тип элемента этого массива - generic. То есть, это функция преобразования к array of T
                                  // непонятно, можно ли тут двумерные массивы или просто system.array
                                  || to.type_special_kind == type_special_kind.array_kind 
                                     && fn.return_value_type != null 
                                     && fn.return_value_type.type_special_kind == type_special_kind.array_kind 
                                     && fn.return_value_type.element_type.is_generic_parameter
                                ) 
                                  // Ну тут более менее понятно. Параметр у преобразования - один - 
                                  // и он в точности равен from
                                  && fn.parameters.Count == 1 
                                  && (fn.parameters[0].type == from || fn.parameters[0].type.original_generic == from)
                                // А тут самый главный треш. Мы преобразуем из массива. Почему то не проверяется уже, что 
                                // количество параметров = 1. Ну ладно. Наверное это всегда так
                                // Но далее просто сказано, что это обобщенный массив.
                                // То есть, мы преобразуем из обобщенного массива array of T КУДА УГОДНО
                                // и вообще не сравниваем с to. В этом и ошибка!
                                //|| fn.parameters[0].type.type_special_kind == type_special_kind.array_kind 
                                //  && fn.parameters[0].type.element_type.is_generic_parameter
                               )
                            {
                                return fn;
                            }
                            if (
                                fn.parameters[0].type.type_special_kind == type_special_kind.array_kind
                                  && fn.parameters[0].type.element_type.is_generic_parameter
                                  && fn.parameters.Count == 1
                                  // Вот это условие для set of T должно удовлетвориться и тогда всё будет работать!
                                  && (fn.return_value_type == to || fn.return_value_type.original_generic == to)
                               )
                            {
                                return fn;
                            }
                            // А теперь конкретно для преобразования array of T в set of T !!! Надо переделывать. Позже
                            if (
                                fn.parameters[0].type.type_special_kind == type_special_kind.array_kind
                                  && fn.parameters[0].type.element_type.is_generic_parameter
                                  && fn.parameters.Count == 1
                                  && to is common_type_node ctn && ctn.type_special_kind == type_special_kind.set_type
                                )
                            {
                                List<type_node> instance_params = new List<type_node>();
                                
                                instance_params.Add(ctn.element_type); // Это должен быть конкретный тип
                                var fn1 = fn.get_instance(instance_params, false, null);
                                if (
                                    fn1.return_value_type == to || fn1.return_value_type.original_generic == to
                                   )
                                {
                                    // Вернуть тем не менее fn! Во внешнем коде он тоже инстанцируется!
                                    // Это обязательно надо переделывать!
                                    return fn;
                                }
                            }

                        }
                    }
            }
            return null;
        }

        public static function_node get_implicit_conversion(compiled_type_node in_type, compiled_type_node from,
            type_node to, NetTypeScope scope)
        {
            return get_conversion(in_type, from, to, StringConstants.implicit_operator_name, scope);
        }

        public static function_node get_explicit_conversion(compiled_type_node in_type, compiled_type_node from,
            compiled_type_node to, NetTypeScope scope)
        {
            return get_conversion(in_type, from, to, StringConstants.explicit_operator_name, scope);
        }

        public static compiled_type_node get_array_type(compiled_type_node element_type)
        {
            return (compiled_type_node.get_type_node(element_type.compiled_type.MakeArrayType()));
        }
        
        public static compiled_type_node get_array_type(compiled_type_node element_type, int rank)
        {
        	if (rank == 1)
        	return (compiled_type_node.get_type_node(element_type.compiled_type.MakeArrayType()));
        	else
        	return (compiled_type_node.get_type_node(element_type.compiled_type.MakeArrayType(rank)));
        }
		
		public static string[] GetNamespaces(Assembly a)
		{
#if PABCNET_MODERN
            if (WpfTypeIndex.Current?.GetNamespaces(a) is string[] names) return names;
#endif
			var ht = namespace_assemblies[a];
			List<string> lst = new List<string>();
			foreach (string s in ht)
				//if (s.IndexOf('.') == -1)
				lst.Add(s);
			return lst.ToArray();
		}

        public static void FormBaseInterfacesList(Type t, List<Type> interfaces)
        {
            if (interfaces.IndexOf(t) < 0)
            {
                interfaces.Add(t);
                Type[] inters = t.GetInterfaces();
                int count = inters.Length;
                for (int i = inters.Length - 1; i > -1; --i)
                {
                    FormBaseInterfacesList(inters[i], interfaces);
                }
            }
        }

        public static bool IsExtensionMethod(MethodInfo mi)
        {
            if (ExtensionAttributeType != null && mi.GetCustomAttributes(ExtensionAttributeType, false).Length > 0)
                return true;
            return false;
        }

        public static List<MemberInfo> GetMembers(Type t, string name)
        {
            if (!members.TryGetValue(t, out var table))
            {
                BindingFlags flags = BindingFlags.FlattenHierarchy | BindingFlags.Public |
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
                var reflectedMembers = new List<MemberInfo>();
                if (t.IsInterface)
                {
                    var interfaces = new List<Type>();
                    FormBaseInterfacesList(t, interfaces);
                    foreach (Type intf in interfaces)
                        reflectedMembers.AddRange(intf.GetMembers(flags));
                    reflectedMembers.AddRange(typeof(object).GetMembers(flags));
                }
                else
                    reflectedMembers.AddRange(t.GetMembers(flags));

                table = new Dictionary<string, List<MemberInfo>>(StringComparer.CurrentCultureIgnoreCase);
                foreach (MemberInfo member in reflectedMembers)
                {
                    if (!table.TryGetValue(member.Name, out var list))
                    {
                        list = new List<MemberInfo>();
                        table.Add(member.Name, list);
                    }
                    list.Add(member);
                }
                if (ExtensionAttributeType != null)
                {
                    if (t.IsArray)
                        arrays_with_extension_methods[t] = t;
                    if (t.IsGenericTypeDefinition)
                        generics_with_extension_methods[t] = t;
                    cached_type_extensions.Add(t);
                    AddKnownExtensionMembers(t, table);
                }
                members[t] = table;
            }
            var result = table.TryGetValue(name, out var candidates)
                ? FilterCurrentMembers(candidates) : EmptyMemberInfoList;
#if PABCNET_MODERN
            if (WpfTypeIndex.Current is WpfTypeIndex index)
            {
                List<MemberInfo> combined = null;
                foreach (var extension in index.Methods(t, name))
                {
                    combined ??= new List<MemberInfo>(result);
                    if (!combined.Contains(extension)) combined.Add(extension);
                }
                if (combined != null) return combined;
            }
#endif
            return result;
        }

        // This table is metadata, not the result for a particular compilation.
        // Keep all known extensions; reference changes only affect lookup filtering.
        private static void AddKnownExtensionMembers(Type receiver, Dictionary<string, List<MemberInfo>> table)
        {
            for (Type current = receiver; current != null; current = current.BaseType)
            {
                if (type_extensions.TryGetValue(current, out var methods))
                    AddExtensionMembers(table, methods);
                if (current.IsGenericType && !current.IsGenericTypeDefinition &&
                    type_extensions.TryGetValue(current.GetGenericTypeDefinition(), out methods))
                    AddExtensionMembers(table, methods);
                if (current.IsArray &&
                    generic_array_type_extensions.TryGetValue(current.GetArrayRank(), out methods))
                    AddExtensionMembers(table, methods);
            }
            AddExtensionMembers(table, generic_parameter_type_extensions);
            foreach (Type intf in receiver.GetInterfaces())
            {
                Type key = intf.IsGenericType ? intf.GetGenericTypeDefinition() : intf;
                if (type_extensions.TryGetValue(key, out var methods))
                    AddExtensionMembers(table, methods);
            }
        }

        private static void AddExtensionMembers(Dictionary<string, List<MemberInfo>> table, IEnumerable<MethodInfo> methods)
        {
            foreach (MethodInfo method in methods)
            {
                string name = StringConstants.GetNETOperName(method.Name) ?? method.Name;
                if (!table.TryGetValue(name, out var candidates))
                {
                    candidates = new List<MemberInfo>();
                    table.Add(name, candidates);
                }
                if (!candidates.Contains(method))
                    candidates.Insert(0, method);
            }
        }

        private static bool IsExtensionAssemblyAvailable(Assembly assembly)
        {
            return cur_used_assemblies.Contains(assembly) &&
                (UsePABCRtl || PABCSystemType == null || assembly != PABCSystemType.Assembly);
        }

        private static bool IsMemberAvailable(MemberInfo member)
        {
            Assembly assembly = member.DeclaringType?.Assembly;
            if (assembly == null)
                return true;
            if (!UsePABCRtl && PABCSystemType != null && assembly == PABCSystemType.Assembly)
                return false;
            // Ordinary inherited members may come from a transitive dependency.
            // Only extension methods require their declaring assembly to be a reference.
            return cur_used_assemblies.Contains(assembly) ||
                !(member is MethodInfo method) || !IsExtensionMethod(method);
        }

        private static List<MemberInfo> FilterCurrentMembers(List<MemberInfo> candidates)
        {
            List<MemberInfo> visible = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (IsMemberAvailable(candidates[i]))
                {
                    if (visible != null)
                        visible.Add(candidates[i]);
                }
                else if (visible == null)
                    visible = candidates.GetRange(0, i);
            }
            // No allocation when every candidate is available. Never mutate the cache.
            return visible ?? candidates;
        }


        private static List<MemberInfo> EmptyMemberInfoList = new List<MemberInfo>();

        //(ssyy) Является ли член класса видимым.
        public static field_access_level get_access_level(MemberInfo mi)
        {
            field_access_level amod = field_access_level.fal_public;
            switch (mi.MemberType)
            {
                case MemberTypes.Constructor:
                case MemberTypes.Method:
                    {
                        MethodBase mb = mi as MethodBase;
                        MethodAttributes attrs = mb.Attributes;
                        if (attrs == (attrs | MethodAttributes.Public))
                        {
                            amod = field_access_level.fal_public;
                        }
                        else
                        {
                            if ((attrs == (attrs | MethodAttributes.Family) ||
                                attrs == (attrs | MethodAttributes.FamORAssem)) &&
                                ((mi.MemberType == MemberTypes.Constructor) ? true : (attrs != (attrs | MethodAttributes.SpecialName))))
                            {
                                amod = field_access_level.fal_protected;
                            }
                            else
                            {
                                amod = field_access_level.fal_private;
                            }
                        }
                    }
                    break;
                case MemberTypes.Field:
                    FieldInfo fi = mi as FieldInfo;
                    if (fi.Attributes == (fi.Attributes | FieldAttributes.Public)
                        && (fi.Attributes != (fi.Attributes | FieldAttributes.SpecialName)))
                    {
                        amod = field_access_level.fal_public;
                    }
                    else
                    {
                        if (fi.Attributes == (fi.Attributes | FieldAttributes.Family)
                            || fi.Attributes == (fi.Attributes | FieldAttributes.FamORAssem))
                        {
                            amod = field_access_level.fal_protected;
                        }
                        else
                        {
                            amod = field_access_level.fal_private;
                        }
                    }
                    break;
                case MemberTypes.Property:
                    //PropertyInfo pi = mi as PropertyInfo;
                    MethodInfo mi2 = GetAnyAccessor(mi as PropertyInfo);
                    if (mi2 != null)
                    if (mi2.Attributes == (mi2.Attributes | MethodAttributes.Public))
                    {
                        amod = field_access_level.fal_public;
                    }
                    else
                    {
                        if ((mi2.Attributes == (mi2.Attributes | MethodAttributes.Family) ||
                            mi2.Attributes == (mi2.Attributes | MethodAttributes.FamORAssem)))
                        {
                            amod = field_access_level.fal_protected;
                        }
                        else
                        {
                            amod = field_access_level.fal_private;
                        }
                    }
                    break;

            }
            return amod;
        }
        
        public static bool is_visible(MemberInfo mi)
        {
            field_access_level amod = get_access_level(mi);
            if (amod == field_access_level.fal_public)
            {
                return true;
            }
            if (amod == field_access_level.fal_private)
            {
                return false;
            }
            common_type_node curr_type = SystemLibrary.SystemLibrary.syn_visitor.context.converted_type;
            compiled_type_node comp_node = compiled_type_node.get_type_node(mi.DeclaringType);
            return curr_type != null && type_table.is_derived(comp_node, curr_type, true);
        }
		
        public static List<SymbolInfo> GetConstructor(Type t)
        {
        	ConstructorInfo[] constrs = t.GetConstructors(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
        	SymbolInfo si = null;
        	List<SymbolInfo> res_si = null;
        	foreach (ConstructorInfo ci in constrs)
        	{
        		field_access_level fal = get_access_level(ci);
            	if (fal != field_access_level.fal_private && fal != field_access_level.fal_internal)
                {
            		si = new SymbolInfo(compiled_constructor_node.get_compiled_constructor(ci));
            		if (res_si == null)
            			res_si = new List<SymbolInfo>();
                    res_si.Add(si);
            	}
        	}
        	return res_si;
        }
        
        public static bool HasFlagAttribute(Type t)
        {
        	return t.GetCustomAttributes(typeof(FlagsAttribute), true).Length != 0;
        }

        public static bool IsParamsParameter(ParameterInfo pi)
        {
            return pi.GetCustomAttributes(typeof(ParamArrayAttribute), true).Length > 0;
        }

        public static bool IsType(string name)
        {
        	return FindType(name) != null;
        }
        
        public static List<SymbolInfo> FindNameIncludeProtected(Type t, string name, bool caseSensitiveSearch)
        {
        	if (name == null) return null;
			if (name == StringConstants.assign_name) return null;
            string s = StringConstants.GetNETOperName(name);
            bool standardOperator = s != null && IsStandType(t);
			if (s != null) 
			{
				name = s;
			}
			List<SymbolInfo> sil=null;
			List<MemberInfo> mis = GetMembers(t,name);

            // вообще, фильтровать лучше в GetMembers EVA
            mis = new List<MemberInfo>(mis);
            if (caseSensitiveSearch)
            {
                for (int i = 0; i < mis.Count;)
                {
                    if (mis[i].Name != name)
                        mis.RemoveAt(i);
                    else
                        i++;
                }
            }

            foreach (MemberInfo mi in mis)
            {
                if (standardOperator && (!(mi is MethodInfo method) || !IsExtensionMethod(method)))
                    continue;
                if (mi.DeclaringType != null && PABCSystemType != null && mi.DeclaringType.Assembly == PABCSystemType.Assembly && !UsePABCRtl)
                    continue;
            	field_access_level fal = get_access_level(mi);
            	if (fal != field_access_level.fal_private && fal != field_access_level.fal_internal)
                {
                    SymbolInfo temp = null;
                    switch (mi.MemberType)
                    {
                        case MemberTypes.Method:
                            temp = new SymbolInfo(compiled_function_node.get_compiled_method((MethodInfo)mi));
                            break;
                        case MemberTypes.Constructor:
                            temp = new SymbolInfo(compiled_constructor_node.get_compiled_constructor((ConstructorInfo)mi));
                            break;
                        case MemberTypes.Property:
                            temp = new SymbolInfo(GetPropertyNode((PropertyInfo)mi));
                            break;
                        case MemberTypes.Field:
                            temp = GetSymbolInfoForFieldNode((FieldInfo)mi);
                            break;
                        case MemberTypes.Event:
                            temp = new SymbolInfo(GetEvent((EventInfo)mi));
                            break;
                        default:
                            continue;
                    }
                    if (sil == null)
                        sil = new List<SymbolInfo>();
                    sil.Insert(0, temp);
                }
        	}
            Type nested_t = null;
            foreach (Type nt in t.GetNestedTypes())
            {
                if (nt.Name.Equals(name, caseSensitiveSearch ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
                {
                    nested_t = nt;
                    break;
                }
            }
            if (nested_t != null)
            {
            	SymbolInfo temp = new SymbolInfo(compiled_type_node.get_type_node(nested_t));
                if (sil == null)
                    sil = new List<SymbolInfo>();
                sil.Insert(0, temp);
            }
            return sil;
        }

        public static List<SymbolInfo> FindName(Type t, string name)
        {
            if (name == null) return null;
            if (name == StringConstants.assign_name && !t.IsValueType) return null;
            string s = StringConstants.GetNETOperName(name);
            // Native primitive operators are supplied by semantic scopes, but
            // extension operators (e.g. integer * procedure) can come from RTL.
            bool standardOperator = s != null && IsStandType(t);
            string tmp_name = name;
            if (s != null)
            {
                if (t != NetHelper.PABCSystemType)
                    name = s;
            }
            List<SymbolInfo> sil = null;

            List<MemberInfo> mis = GetMembers(t, name);
            //(ssyy) Изменил алгоритм.
            //У нас некоторые алгоритмы базируются на том, что возвращённые
            //сущности будут одной природы (например, все - методы). Это неверно,
            //так как в случае наличия функции Ident и поля ident оба должны попасть
            //в список.

            //TODO: проанализировать и изменить алгоритмы, использующие поиск.
            //List<SymbolInfo> si_list = new List<SymbolInfo>();
            if (tmp_name == "/" && mis.Count > 1)
            {
                List<MemberInfo> tmp_mis = new List<MemberInfo>();
                bool has_fdiv_ext = false;
                foreach (MemberInfo mi in mis)
                {
                    if (mi.Name == "/")
                    {
                        tmp_mis.Add(mi);
                        has_fdiv_ext = true;
                        break;
                    }
                }
                
                foreach (MemberInfo mi in mis)
                {
                    if (mi.Name != "/" && !(has_fdiv_ext && mi.Name == "div"))
                    {
                        tmp_mis.Add(mi);
                    }
                }
                mis = tmp_mis;
            }
            foreach (MemberInfo mi in mis)
            {
                if (standardOperator && (!(mi is MethodInfo method) || !IsExtensionMethod(method)))
                    continue;
                if (mi.DeclaringType != null && PABCSystemType != null && mi.DeclaringType.Assembly == PABCSystemType.Assembly && !UsePABCRtl)
                    continue;
                if (is_visible(mi))
                {
                    //if (tmp_name == "/" && (mi.Name == "op_Division" || mi.Name == "div") && mi.DeclaringType.FullName == "System.Numerics.BigInteger")
                    //    continue;
                    SymbolInfo temp = null;
                    switch (mi.MemberType)
                    {
                        case MemberTypes.Method:
                            temp = new SymbolInfo(compiled_function_node.get_compiled_method(mi as MethodInfo));
                            // SSM 2018.05.05 исправляет bug #815
                            temp.symbol_kind = symbol_kind.sk_overload_function;
                            break;
                        case MemberTypes.Constructor:
                            temp = new SymbolInfo(compiled_constructor_node.get_compiled_constructor(mi as ConstructorInfo));
                            break;
                        case MemberTypes.Property:
                            temp = new SymbolInfo(GetPropertyNode(mi as PropertyInfo));
                            break;
                        case MemberTypes.Field:
                            temp = GetSymbolInfoForFieldNode(mi as FieldInfo);
                            break;
                        case MemberTypes.Event:
                            temp = new SymbolInfo(GetEvent(mi as EventInfo));
                            break;
                        default:
                            continue;
                    }
                    if (sil == null)
                        sil = new List<SymbolInfo> { temp };
                    else
                        sil.Add(temp);

                    //temp.Next = si;
                    //si = temp;
                }
            }
            Type nested_t = null;
            foreach (Type nt in t.GetNestedTypes())
            {
                if (string.Compare(nt.Name, name, true) == 0)
                {
                    nested_t = nt;
                    break;
                }
            }
            if (nested_t != null)
            {
                List<SymbolInfo> temp = new List<SymbolInfo> { new SymbolInfo(compiled_type_node.get_type_node(nested_t)) };
                if(sil != null)
                    temp.AddRange(sil);
                sil = temp;
            }

            return sil;
        }

        public static SymbolInfo GetSymbolInfoForFieldNode(FieldInfo fi)
        {
            SymbolInfo si = null;
            if (fi.IsLiteral && !fi.FieldType.IsEnum)
            {
                compiled_class_constant_definition cd = GetConstantFieldNode(fi);
                if (cd != null)
                    si = new SymbolInfo(cd);
            }
            if (si == null)
                si = new SymbolInfo(GetFieldNode(fi));
            return si;
        }

        /*
		public static compiled_function_node GetMethodNode(MethodInfo mi)
		{
			compiled_function_node cfn = (compiled_function_node)meth_nodes[mi];
			if (cfn != null) return cfn;
			cfn = new compiled_function_node(mi);
			meth_nodes[mi] = cfn;
			return cfn;
		}
		*/

		public static compiled_property_node GetPropertyNode(PropertyInfo pi)
		{
            compiled_property_node cpn = null;
            if (prop_nodes.TryGetValue(pi, out cpn))
                return cpn;
			cpn = new compiled_property_node(pi);
			
			prop_nodes[pi] = cpn;
			return cpn;
		}

		public static compiled_variable_definition GetFieldNode(FieldInfo pi)
		{
            compiled_variable_definition cpn;
			if ( field_nodes.TryGetValue(pi, out var existingNode) ) 
			{
                cpn = (compiled_variable_definition)existingNode;

				if (cpn.type is compiled_type_node)
				return cpn;
				if (PascalABCCompiler.TreeConverter.compilation_context.instance != null && PascalABCCompiler.TreeConverter.compilation_context.instance.syntax_tree_visitor.CompiledUnit != null && PascalABCCompiler.TreeConverter.compilation_context.instance.converted_namespace != null)
				{
					if (cpn.type.type_special_kind == type_special_kind.typed_file &&
				    (!PascalABCCompiler.TreeConverter.compilation_context.instance.TypedFiles.ContainsKey(cpn.type.element_type) || PascalABCCompiler.TreeConverter.compilation_context.instance.TypedFiles[cpn.type.element_type] != cpn.type))
					{
						cpn.type = PascalABCCompiler.TreeConverter.compilation_context.instance.create_typed_file_type(cpn.type.element_type,null);
						return cpn;
					}
					else if (cpn.type.type_special_kind == type_special_kind.set_type &&
				    (!PascalABCCompiler.TreeConverter.compilation_context.instance.TypedSets.ContainsKey(cpn.type.element_type) || PascalABCCompiler.TreeConverter.compilation_context.instance.TypedSets[cpn.type.element_type] != cpn.type))
					{
						cpn.type = PascalABCCompiler.TreeConverter.compilation_context.instance.create_set_type(cpn.type.element_type,null);
						return cpn;
					}
					else if (cpn.type.type_special_kind == type_special_kind.short_string &&
					        (!PascalABCCompiler.TreeConverter.compilation_context.instance.ShortStringTypes.ContainsKey((cpn.type as short_string_type_node).Length) || PascalABCCompiler.TreeConverter.compilation_context.instance.ShortStringTypes[(cpn.type as short_string_type_node).Length] != cpn.type))
					{
						cpn.type = PascalABCCompiler.TreeConverter.compilation_context.instance.create_short_string_type((cpn.type as short_string_type_node).Length,null);
						return cpn;
					}
				}
			}
			cpn = new compiled_variable_definition(pi);
			
			if (PascalABCCompiler.TreeConverter.compilation_context.instance != null && PascalABCCompiler.TreeConverter.compilation_context.instance.syntax_tree_visitor.CompiledUnit != null && PascalABCCompiler.TreeConverter.compilation_context.instance.converted_namespace != null)
			{
				object[] attrs = pi.GetCustomAttributes(false);
				for (int i=0; i<attrs.Length; i++)
				{
					Type t = attrs[i].GetType();
					if (t.FullName == StringConstants.file_of_attr_name)
					{
						object o = t.GetField("Type",BindingFlags.Public|BindingFlags.Instance).GetValue(attrs[i]);
						type_node tn = null;
                    	if (o is Type)
                    		t = o as Type;
                    	else
                   		{
                    		t = t.Assembly.GetType(o as string,false);
                    		tn = CreatePascalType(t);
                   		}
                    	if (tn != null)
                    	cpn.type = PascalABCCompiler.TreeConverter.compilation_context.instance.create_typed_file_type(tn,null);
                    	else
						cpn.type = PascalABCCompiler.TreeConverter.compilation_context.instance.create_typed_file_type(compiled_type_node.get_type_node(t),null);
					}
					else if (t.FullName == StringConstants.set_of_attr_name)
					{
						object o = t.GetField("Type",BindingFlags.Public|BindingFlags.Instance).GetValue(attrs[i]);
						type_node tn = null;
                    	if (o is Type)
                    		t = o as Type;
                    	else
                   		{
                    		t = t.Assembly.GetType(o as string,false);
                    		tn = CreatePascalType(t);
                   		}
                    	if (tn != null)
                    	cpn.type = PascalABCCompiler.TreeConverter.compilation_context.instance.create_set_type(tn,null);
                    	else
						cpn.type = PascalABCCompiler.TreeConverter.compilation_context.instance.create_set_type(compiled_type_node.get_type_node(t),null);
					}
					else if (t.FullName == StringConstants.short_string_attr_name)
					{
						int len = (int)t.GetField("Length",BindingFlags.Public|BindingFlags.Instance).GetValue(attrs[i]);
						cpn.type = PascalABCCompiler.TreeConverter.compilation_context.instance.create_short_string_type(len,null);
					}
				}
			}
			else
				return cpn;
			field_nodes[pi] = cpn;
			return cpn;
		}

        private static constant_node CreateConstantNode(object value)
        {
            switch (Type.GetTypeCode(value.GetType()))
            {
                case TypeCode.Boolean:
                    return new TreeRealization.bool_const_node((Boolean)value, null);
                case TypeCode.SByte:
                    return new TreeRealization.sbyte_const_node((SByte)value, null);
                case TypeCode.Byte:
                    return new TreeRealization.byte_const_node((Byte)value, null);
                case TypeCode.Char:
                    return new TreeRealization.char_const_node((Char)value, null);
                case TypeCode.Int16:
                    return new TreeRealization.short_const_node((Int16)value, null);
                case TypeCode.UInt16:
                    return new TreeRealization.ushort_const_node((UInt16)value, null);
                case TypeCode.Int32:
                    return new TreeRealization.int_const_node((Int32)value, null);
                case TypeCode.UInt32:
                    return new TreeRealization.uint_const_node((UInt32)value, null);
                case TypeCode.Int64:
                    return new TreeRealization.long_const_node((Int64)value, null);
                case TypeCode.UInt64:
                    return new TreeRealization.ulong_const_node((UInt64)value, null);
                case TypeCode.Single:
                    return new TreeRealization.float_const_node((Single)value, null);
                case TypeCode.Double:
                    return new TreeRealization.double_const_node((Double)value, null);
                case TypeCode.String:
                    return new TreeRealization.string_const_node((String)value, null);
                default:
                    return null;
            }
        }

        public static compiled_class_constant_definition ConvertToConstant(compiled_variable_definition cvd)
        {
            if (cvd.compiled_field.IsLiteral && cvd.compiled_field.FieldType.IsEnum)
                return new compiled_class_constant_definition(cvd.compiled_field, new enum_const_node((int)cvd.compiled_field.GetRawConstantValue(), cvd.type, null));
            else
            	return null;
        }
        public static compiled_class_constant_definition GetConstantFieldNode(FieldInfo fi)
        {
            if ( field_nodes.TryGetValue(fi, out var existingNode) )
                return (compiled_class_constant_definition)existingNode;

            constant_node cn = CreateConstantNode(fi.GetRawConstantValue());
            if (cn == null)
                return null;
            var cccd = new compiled_class_constant_definition(fi, cn);
            field_nodes[fi] = cccd;
            return cccd;
        }

        public static field_access_level GetFieldAccessLevel(FieldInfo fi)
        {
            if (fi.IsPublic)
            {
                return SemanticTree.field_access_level.fal_public;
            }
            if (fi.IsPrivate)
            {
                return SemanticTree.field_access_level.fal_private;
            }
            return SemanticTree.field_access_level.fal_protected;
        }

        public static compiled_event GetEvent(EventInfo ei)
        {
            if ( field_nodes.TryGetValue(ei, out var existingNode) )
                return (compiled_event)existingNode;

            var ce = new compiled_event(ei);
            field_nodes[ei] = ce;
            return ce;
        }

        public static System.Reflection.MethodInfo GetReadAccessor(PropertyInfo pi)
        {
            MethodInfo mi = pi.GetGetMethod(true);
            if (mi != null && !mi.IsPrivate && !mi.IsAssembly)
            	return mi;
            return null;
        }

        public static System.Reflection.MethodInfo GetWriteAccessor(PropertyInfo pi)
        {
            MethodInfo mi = pi.GetSetMethod(true);
            if (mi != null && !mi.IsPrivate && !mi.IsAssembly)
            	return mi;
            return null;
        }

        public static compiled_function_node get_compiled_method(compiled_type_node declaring_type, string method_name,
            params compiled_type_node[] operands)
        {
            Type[] arr = new Type[operands.Length];
            for (int i = 0; i < operands.Length; i++)
            {
                arr[i] = operands[i].compiled_type;
            }
            MethodInfo mi = declaring_type.compiled_type.GetMethod(method_name, arr);
            compiled_function_node cfn = compiled_function_node.get_compiled_method(mi);
            return cfn;
        }

        //Возвращает акцессор get, если есть. Иначе возвращает акцессор set, если есть. Иначе возвращает null.
        public static System.Reflection.MethodInfo GetAnyAccessor(PropertyInfo pi)
        {
            MethodInfo get = pi.GetGetMethod(true);
            MethodInfo set = pi.GetSetMethod(true);
            if (get != null) 
            if(get.IsPrivate)
            {
            	if (set != null && !set.IsPrivate)
            		return set;
            	else
            		return get;
            }
            else if (get.IsFamily)
            {
            	if (set != null && set.IsPublic)
            		return set;
            	else
            		return get;
            }
            else if (get.IsAssembly)
            {
            	if (set != null && (set.IsPublic||set.IsFamily))
            		return set;
            	else
            		return get;
            }
            else
            return get;
            //return pi.GetSetMethod(true);
            return set;
        }

        public static compiled_constructor_node GetConstructorNode(ConstructorInfo ci)
        {
            return constr_nodes[ci];
        }

        public static void AddConstructor(ConstructorInfo ci, compiled_constructor_node ccn)
        {
            constr_nodes[ci] = ccn;
        }

		public static Type FindType(string name)
		{
#if PABCNET_MODERN
            if (WpfTypeIndex.Current?.Find(name) is Type indexed) return indexed;
#endif
            FoundInfo fi = null;
            if (type_search_cache.TryGetValue(name, out fi))
            {
                if (!fi.exists)
                    return null;
                TypeInfo ti = fi.type_infos[0].type_info;
                if (ti != null)
                    return ti.type;
            }

			if (types.TryGetValue(name, out var temp) && temp is TypeInfo t)
            {
                fi = new FoundInfo(true, t);
                type_search_cache[name] = fi;
                return t.type;
            }
            else if (temp == null)
                type_search_cache[name] = new FoundInfo(false);
            // An indexed list of names is not absence; do not poison scoped lookup.
            
			return null;
		}

        public static Type FindRtlType(string name)
        {
            return PABCSystemType.Assembly.GetType(name, false, true);
        }

        public static template_class FindCompiledTemplateType(string name)
        {
            if ( compiled_pascal_types.TryGetValue(name, out object o) )
            {
                template_class tc = o as template_class;
                if (tc == null && PascalABCCompiler.TreeConverter.compilation_context.instance != null && PascalABCCompiler.TreeConverter.compilation_context.instance.syntax_tree_visitor.CompiledUnit != null && PascalABCCompiler.TreeConverter.compilation_context.instance.converted_namespace != null)
                {
                    Type t = o as Type;
                    if (t != null)
                    {
                        tc = CreateTemplateClassType(t);
                        compiled_pascal_types[t.Namespace + "." + t.Name.Substring(1)] = tc;
                    }
                    else
                        return null;
                }
                return tc;
            }
            return null;
        }

        public static type_node FindCompiledPascalType(string name)
        {
            if ( compiled_pascal_types.TryGetValue(name, out object o) )
            {
                type_node tn = o as type_node;
                if (tn == null && PascalABCCompiler.TreeConverter.compilation_context.instance != null && PascalABCCompiler.TreeConverter.compilation_context.instance.syntax_tree_visitor.CompiledUnit != null && PascalABCCompiler.TreeConverter.compilation_context.instance.converted_namespace != null)
                {
                    Type t = o as Type;
                    if (t != null)
                    {
                        tn = CreatePascalType(t);
                        if (tn != null)
                            compiled_pascal_types[t.Namespace + "." + t.Name.Substring(1)] = tn;
                        else
                            return null;
                    }
                    else
                        return null;
                }
                else
                {
                    if (PascalABCCompiler.TreeConverter.compilation_context.instance != null && PascalABCCompiler.TreeConverter.compilation_context.instance.syntax_tree_visitor.CompiledUnit != null && PascalABCCompiler.TreeConverter.compilation_context.instance.converted_namespace != null)
                    {
                        if (tn.type_special_kind == type_special_kind.typed_file &&
                        (!PascalABCCompiler.TreeConverter.compilation_context.instance.TypedFiles.ContainsKey(tn.element_type) || PascalABCCompiler.TreeConverter.compilation_context.instance.TypedFiles[tn.element_type] != tn))
                        {
                            tn = PascalABCCompiler.TreeConverter.compilation_context.instance.create_typed_file_type(tn.element_type, null);
                            return tn;
                        }
                        else if (tn.type_special_kind == type_special_kind.set_type &&
                            (!PascalABCCompiler.TreeConverter.compilation_context.instance.TypedSets.ContainsKey(tn.element_type) || PascalABCCompiler.TreeConverter.compilation_context.instance.TypedSets[tn.element_type] != tn))
                        {
                            tn = PascalABCCompiler.TreeConverter.compilation_context.instance.create_set_type(tn.element_type, null);
                            return tn;
                        }
                        else if (tn.type_special_kind == type_special_kind.short_string &&
                            (!PascalABCCompiler.TreeConverter.compilation_context.instance.ShortStringTypes.ContainsKey((tn as short_string_type_node).Length) || PascalABCCompiler.TreeConverter.compilation_context.instance.ShortStringTypes[(tn as short_string_type_node).Length] != tn))
                        {
                            tn = PascalABCCompiler.TreeConverter.compilation_context.instance.create_short_string_type((tn as short_string_type_node).Length, null);
                            return tn;
                        }
                    }
                    return tn;
                }
            }
            return null;
        }
		
		public static Type FindType(string name, PascalABCCompiler.TreeRealization.using_namespace_list _unar)
        {
#if PABCNET_MODERN
            if (WpfTypeIndex.Current?.Find(name, _unar) is Type indexed) return indexed;
#endif
            FoundInfo fi = null;
            if (type_search_cache.TryGetValue(name, out fi))
            {
                if (!fi.exists)
                    return null;
                List<TypeInfo> ti_list = fi.GetTypesByNamespaceList(_unar);
                foreach (TypeInfo ti in ti_list)
                    if (cur_used_assemblies.Contains(ti.type.Assembly))
                        return ti.type;
            }
            types.TryGetValue(name, out object o);
            if (o == null)
            {
                type_search_cache[name] = new FoundInfo(false);
                return null;
            }
            if (o is TypeInfo)
            {
                TypeInfo t = o as TypeInfo;
                if (t.type.FullName != null && t.type.FullName.IndexOf('.') == -1 && t.type.FullName.IndexOf('+') == -1)
                {
                    if (!type_search_cache.TryGetValue(name, out fi))
                    {
                        fi = new FoundInfo(true, t);
                        type_search_cache[name] = fi;
                    }
                    else
                    {
                        fi.type_infos.Add(new TypeNamespaceInfo(t, null));
                    }
                    if (cur_used_assemblies.Contains(t.type.Assembly))
                        return t.type;
                    else
                        return null;
                }
                for (int i = 0; i < _unar.Count; i++)
                {
                    if (string.Compare(_unar[i].namespace_name + "." + name, t.FullName, true) == 0)
                    {
                        if (!type_search_cache.TryGetValue(name, out fi))
                        {
                            fi = new FoundInfo(true, t, _unar[i]);
                            type_search_cache[name] = fi;
                        }
                        else
                        {
                            fi.type_infos.Add(new TypeNamespaceInfo(t, _unar[i]));
                        }
                        if (cur_used_assemblies.Contains(t.type.Assembly))
                            return t.type;
                        else
                            return null;
                    }
                    
                }
                return null;
            }
            else if (o is List<TypeInfo>)
            {
                foreach (TypeInfo t in o as List<TypeInfo>)
                {
                    if (t.type.FullName != null && t.type.FullName.IndexOf('.') == -1 && t.type.FullName.IndexOf('+') == -1)
                    {
                        if (!type_search_cache.TryGetValue(name, out fi))
                        {
                            fi = new FoundInfo(true, t, null);
                            type_search_cache[name] = fi;
                        }
                        else
                        {
                            fi.type_infos.Add(new TypeNamespaceInfo(t, null));
                        }
                        if (cur_used_assemblies.Contains(t.type.Assembly))
                            return t.type;
                    }
                    for (int i = 0; i < _unar.Count; i++)
                    {
                        if (string.Compare(_unar[i].namespace_name + "." + name, t.FullName, true) == 0)
                        {
                            if (!type_search_cache.TryGetValue(name, out fi))
                            {
                                fi = new FoundInfo(true, t, _unar[i]);
                                type_search_cache[name] = fi;
                            }
                            else
                            {
                                fi.type_infos.Add(new TypeNamespaceInfo(t, _unar[i]));
                            }
                            if (cur_used_assemblies.Contains(t.type.Assembly))
                                return t.type;
                            //else
                            //    return null;
                        }
                    }
                }
                return null;
            }
            for (int i = 0; i < _unar.Count; i++)
            {
                types.TryGetValue(_unar[i].namespace_name + "." + name, out o);
                if (o == null)
                    continue;
                if (o is TypeInfo)
                    return (o as TypeInfo).type;
                List<TypeInfo> typs = o as List<TypeInfo>;
                List<TypeInfo> founded_types = new List<TypeInfo>();
                foreach (TypeInfo t in typs)
                {
                    if (cur_used_assemblies.Contains(t.type.Assembly))
                        founded_types.Add(t);
                }
                if (founded_types.Count == 1 && cur_used_assemblies.Contains(founded_types[0].type.Assembly))
                    return founded_types[0].type;
                else
                    return null;
            }
            return null;
        }

		public static void AddType(string name, Type t)
		{
			types[name] = new TypeInfo(t, t.FullName);
            ClearTypeSearchMisses(name);
            AddGenericInfo(t);
		}
		
		public static Type FindTypeOrCreate(string name)
		{
#if PABCNET_MODERN
            if (WpfTypeIndex.Current?.Find(name) is Type indexed) return indexed;
#endif
            types.TryGetValue(name, out var tempTI);

			if (tempTI is TypeInfo ti /*&& cur_used_assemblies.ContainsKey(t.Assembly)*/) return ti.type;
			//ivan added - runtime types adding
			Type t = Type.GetType(name, false, true);
            if (t == null)
                foreach (Assembly a in assemblies)
                {
                    t = a.GetType(name, false, true);
                    if (t != null) break;
                }
            if (t != null)
            {
                types[name] = new TypeInfo(t, t.FullName);
                ClearTypeSearchMisses(name);
                AddGenericInfo(t);
            }
			return t;
		}
		
		public static Type FindAnyTypeInNamespace(string name)
		{
			foreach (string s in types.Keys)
			{
				TypeInfo ti = types[s] as TypeInfo;
				if (string.Compare(ti.type.Namespace,name, true) == 0)
				{
					return ti.type;
				}
			}
			return null;
		}
		
		private static void AddTypeToNamespace(string name, Type[] typs)
		{
			ns_types[name] = typs;
		}
		
        public static bool HasAmbiguousTypeName(Type type)
            => HasAmbiguousTypeName(type.Name, (type.IsGenericType ? type.GetGenericTypeDefinition() : type).FullName);

        internal static bool HasAmbiguousTypeName(string name, string fullName)
        {
#if PABCNET_MODERN
            if (WpfTypeIndex.Current?.IsAmbiguous(name, fullName) == true)
                return true;
#endif
            if (!types.TryGetValue(name, out var value))
                return false;

            if (value is List<TypeInfo> candidates)
                return candidates.Exists(candidate => IsConflictingTypeName(fullName, candidate.type));
            return value is TypeInfo candidateInfo && IsConflictingTypeName(fullName, candidateInfo.type);
        }

        private static bool IsConflictingTypeName(string fullName, Type candidate)
        {
            return cur_used_assemblies.Contains(candidate.Assembly) &&
                !string.Equals(fullName, candidate.FullName, StringComparison.OrdinalIgnoreCase);
        }

		public static Type[] FindTypesInNamespace(string name)
		{
			if (!ns_types.TryGetValue(name, out var typs))
            {
                var foundTypes = new HashSet<Type>();
                foreach (object value in types.Values)
                {
                    if (value is TypeInfo typeInfo)
                        AddTypeFromNamespace(foundTypes, typeInfo.type, name);
                    else if (value is List<TypeInfo> typeInfos)
                        foreach (TypeInfo item in typeInfos)
                            AddTypeFromNamespace(foundTypes, item.type, name);
                }

                typs = new Type[foundTypes.Count];
                foundTypes.CopyTo(typs);
                AddTypeToNamespace(name, typs);
            }

            var visibleTypes = new List<Type>();
            foreach (Type type in typs)
                if (cur_used_assemblies == null || cur_used_assemblies.Contains(type.Assembly))
                    visibleTypes.Add(type);

			return visibleTypes.Count == 0 ? null : visibleTypes.ToArray();
		}

        private static void AddTypeFromNamespace(HashSet<Type> result, Type type, string namespaceName)
        {
            if (type != null && string.Equals(type.Namespace, namespaceName,
                StringComparison.CurrentCultureIgnoreCase))
                result.Add(type);
        }
		
		public static string[] FindSubNamespaces(string name)
		{
			List<string> lst = new List<string>();
			foreach (string s in namespaces.Keys)
			{
				if (s != name && s.StartsWith(name, StringComparison.CurrentCultureIgnoreCase))
                {
                    if (s.Length >= name.Length + 1)
                        lst.Add(s.Substring(name.Length + 1));
                }
					
			}
#if PABCNET_MODERN
            WpfTypeIndex.Current?.AddChildren(name, lst);
#endif
			if (lst == null) return null;
			return lst.ToArray();
		}
		
        private static Dictionary<int, Type> InitHandles(Assembly a)
        {
            Type[] types = a.GetTypes();
            var ht = new Dictionary<int, Type>();
            foreach (Type t in types)
                ht[t.MetadataToken] = t;
            type_handles[a] = ht;
            return ht;
        }

        private static Dictionary<int, MethodInfo> InitMethodHandles(Type t)
        {
            MethodInfo[] mis = t.GetMethods();
            var ht = new Dictionary<int, MethodInfo>();
            foreach (MethodInfo mi in mis)
                ht[mi.MetadataToken] = mi;
            method_handles[t] = ht;
            return ht;
        }

        private static Dictionary<int, ConstructorInfo> InitConstructorHandles(Type t)
        {
            ConstructorInfo[] cis = t.GetConstructors();
            var ht = new Dictionary<int, ConstructorInfo>();
            foreach (ConstructorInfo ci in cis)
                ht[ci.MetadataToken] = ci;
            constr_handles[t] = ht;
            return ht;
        }

        private static Dictionary<int, FieldInfo> InitFieldHandles(Type t)
        {
            FieldInfo[] fis = t.GetFields();
            var ht = new Dictionary<int, FieldInfo>();
            foreach (FieldInfo fi in fis)
                ht[fi.MetadataToken] = fi;
            field_handles[t] = ht;
            return ht;
        }

        public static Type FindTypeByHandle(Assembly a, int handle)
        {
            if (!type_handles.TryGetValue(a, out var ht))
                ht = InitHandles(a);

            if (!ht.TryGetValue(handle, out var t))
                t = special_types[handle];

            return t;
        }

        public static MethodInfo FindMethodByHandle(Type t, int handle)
        {
            if (!method_handles.TryGetValue(t, out var ht))
                ht = InitMethodHandles(t);

            return ht[handle];
        }

        public static ConstructorInfo FindConstructorByHandle(Type t, int handle)
        {
            if (!constr_handles.TryGetValue(t, out var ht))
                ht = InitConstructorHandles(t);

            return ht[handle];
        }

        public static FieldInfo FindFieldByHandle(Type t, int handle)
        {
            if (!field_handles.TryGetValue(t, out var ht))
                ht = InitFieldHandles(t);

            return ht[handle];
        }

        public static void AddGenericInfo(Type t)
        {
            if (t == null || !t.IsGenericTypeDefinition)
                return;
            int n;
            string s = StringConstants.GetGenericTypeInformation(t.Name, out n).ToLower();
            if (n == 0)
            {
                return;
            }
            List<int> counts;
            bool exists = generics_names.TryGetValue(s, out counts);
            if (!exists)
            {
                counts = new List<int>();
                generics_names[s] = counts;
            }
            if (counts.IndexOf(n) < 0)
            {
                counts.Add(n);
            }
        }

        public static constant_node make_constant(object val)
        {
            try
            {
                Type t = val.GetType();
                if (t == typeof(int))
                    return new int_const_node((int)val, null);
                if (t == typeof(byte))
                    return new byte_const_node((byte)val, null);
                if (t == typeof(sbyte))
                    return new sbyte_const_node((sbyte)val, null);
                if (t == typeof(short))
                    return new short_const_node((short)val, null);
                if (t == typeof(ushort))
                    return new ushort_const_node((ushort)val, null);
                if (t == typeof(uint))
                    return new uint_const_node((uint)val, null);
                if (t == typeof(long))
                    return new long_const_node((long)val, null);
                if (t == typeof(ulong))
                    return new ulong_const_node((ulong)val, null);
                if (t == typeof(char))
                    return new char_const_node((char)val, null);
                if (t == typeof(string))
                    return new string_const_node((string)val, null);
                if (t == typeof(double))
                    return new double_const_node((double)val, null);
                if (t == typeof(float))
                    return new double_const_node((float)val, null);
                if (t == typeof(bool))
                    return new bool_const_node((bool)val, null);
                if (t.IsEnum)
                    return new enum_const_node(Convert.ToInt32(val), compiled_type_node.get_type_node(t), null);
                if (t.FullName == "System.Reflection.Missing")
                    return new compiled_static_field_reference_as_constant(new static_compiled_variable_reference(new compiled_variable_definition(t.GetField("Value", BindingFlags.Public | BindingFlags.Static)), null), null);
            }
            catch
            {
            }
            return null;
        }
	}
}

