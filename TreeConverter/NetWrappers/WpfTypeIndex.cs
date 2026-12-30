#if PABCNET_MODERN
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace PascalABCCompiler.NetHelper
{
    // Only the fixed desktop runtime is indexed. Never retain user DLLs or compilation trees.
    public sealed class WpfTypeIndex
    {
        private static readonly Lazy<WpfTypeIndex> shared = new(() => new WpfTypeIndex());
        [ThreadStatic] private static int depth;
        internal static WpfTypeIndex Current =>
            depth > 0 || NetHelper.cur_used_assemblies is DocumentAssemblies ? shared.Value : null;

        public sealed class DocumentAssemblies : HashSet<Assembly>
        {
            public DocumentAssemblies(IEnumerable<Assembly> source) : base(source) { }
        }

        public sealed class Scope : IDisposable
        {
            public Scope() { depth++; }
            public void Dispose() { depth--; }
        }

        private sealed record Entry(string Path, string Name, TypeAttributes Attributes, string BaseName, string Parameters)
        {
            private Type resolved;
            public Type Resolve()
            {
                var type = resolved ??= NetHelper.LoadAssembly(Path).GetType(Name, throwOnError: true);
                NetHelper.cur_used_assemblies.Add(type.Assembly);
                return type;
            }
        }

        private readonly Dictionary<string, Entry> types = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Entry>> byNamespace = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Entry>> byName = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string[]> assemblyNamespaces = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Extension>> extensions = new(StringComparer.Ordinal);
        private readonly HashSet<string> extensionNames = new(StringComparer.OrdinalIgnoreCase);
        public static IEnumerable<string> Namespaces => shared.Value.byNamespace.Keys;

        private WpfTypeIndex()
        {
            var common = NetCoreSystemReferences.AssemblyPaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var path in NetCoreSystemReferences.GetPlatformAssemblyPaths("wpf"))
            {
                if (common.Contains(path)) continue;
                using var stream = File.OpenRead(path);
                using var pe = new PEReader(stream);
                var reader = pe.GetMetadataReader();
                var namespaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var handle in reader.TypeDefinitions)
                {
                    var type = reader.GetTypeDefinition(handle);
                    if ((type.Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public) continue;
                    string ns = reader.GetString(type.Namespace);
                    string name = reader.GetString(type.Name);
                    string baseName = type.BaseType.Kind == HandleKind.TypeReference
                        ? reader.GetString(reader.GetTypeReference((TypeReferenceHandle)type.BaseType).Name) : null;
                    var parameters = type.GetGenericParameters();
                    var entry = new Entry(path, ns + "." + name, type.Attributes, baseName,
                        parameters.Count == 0 ? null : string.Join(", ", parameters.Select(p =>
                            reader.GetString(reader.GetGenericParameter(p).Name))));
                    types[entry.Name] = entry;
                    Add(byName, name, entry);
                    Add(byNamespace, ns, entry);
                    for (string parent = ns; namespaces.Add(parent);)
                    {
                        byNamespace.TryAdd(parent, new List<Entry>());
                        int dot = parent.LastIndexOf('.');
                        if (dot < 0) break;
                        parent = parent.Substring(0, dot);
                    }
                    if (type.Attributes.HasFlag(TypeAttributes.Abstract | TypeAttributes.Sealed) &&
                        HasExtensionAttribute(reader, type.GetCustomAttributes()))
                        IndexExtensions(reader, type, entry);
                }
                assemblyNamespaces.Add(path, namespaces.ToArray());
            }
        }

        private static void Add<T>(Dictionary<string, List<T>> map, string name, T value)
        {
            if (!map.TryGetValue(name, out var list)) map.Add(name, list = new List<T>());
            list.Add(value);
        }

        internal string[] GetNamespaces(Assembly assembly) =>
            assembly != null && !assembly.IsDynamic && assemblyNamespaces.TryGetValue(assembly.Location, out var names) ? names : null;

        internal bool HasNamespace(string name) => byNamespace.ContainsKey(name);
        internal bool IsAmbiguous(string name, string fullName) => byName.TryGetValue(name, out var matches) &&
            matches.Any(e => !string.Equals(e.Name, fullName, StringComparison.OrdinalIgnoreCase));

        internal Type Find(string name)
        {
            if (types.TryGetValue(name, out var entry)) return entry.Resolve();
            return byName.TryGetValue(name, out var list) && list.Count == 1 ? list[0].Resolve() : null;
        }

        internal Type Find(string name, TreeRealization.using_namespace_list imports)
        {
            if (types.TryGetValue(name, out var entry)) return entry.Resolve();
            if (imports != null && byName.ContainsKey(name))
                for (int i = 0; i < imports.Count; i++)
                    if (types.TryGetValue(imports[i].namespace_name + "." + name, out entry))
                        return entry.Resolve();
            return null;
        }

        // A namespace completion asks for names, not System.Type instances.
        public static IEnumerable<(string Name, TypeAttributes Attributes, string BaseName, string Parameters)>
            GetTypeNames(string ns)
        {
            if (Current == null || !Current.byNamespace.TryGetValue(ns, out var entries)) yield break;
            foreach (var entry in entries)
            {
                if ((entry.Attributes & TypeAttributes.SpecialName) != 0) continue;
                string name = entry.Name.Substring(ns.Length + 1);
                if (NetHelper.HasAmbiguousTypeName(name, entry.Name)) name = entry.Name;
                int arity = name.IndexOf('`');
                yield return (arity < 0 ? name : name.Substring(0, arity), entry.Attributes,
                    entry.BaseName, entry.Parameters);
            }
        }

        internal void AddChildren(string ns, List<string> result)
        {
            string prefix = ns + ".";
            foreach (var name in byNamespace.Keys)
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && name.IndexOf('.', prefix.Length) < 0)
                {
                    var child = name.Substring(prefix.Length);
                    if (!result.Contains(child)) result.Add(child);
                }
        }

        // Decode the receiver without loading the extension class or any of its dependencies.
        private sealed record Extension(Entry Owner, string Name, int Token)
        {
            private MethodInfo resolved;
            public MethodInfo Resolve()
            {
                var owner = Owner.Resolve();
                return resolved ??= (MethodInfo)owner.Module.ResolveMethod(Token);
            }
        }

        private static bool HasExtensionAttribute(MetadataReader reader, CustomAttributeHandleCollection attributes)
        {
            foreach (var handle in attributes)
            {
                var ctor = reader.GetCustomAttribute(handle).Constructor;
                if (ctor.Kind != HandleKind.MemberReference) continue;
                var parent = reader.GetMemberReference((MemberReferenceHandle)ctor).Parent;
                if (parent.Kind != HandleKind.TypeReference) continue;
                var attribute = reader.GetTypeReference((TypeReferenceHandle)parent);
                if (reader.StringComparer.Equals(attribute.Name, "ExtensionAttribute") &&
                    reader.StringComparer.Equals(attribute.Namespace, "System.Runtime.CompilerServices"))
                    return true;
            }
            return false;
        }

        private void IndexExtensions(MetadataReader reader, TypeDefinition type, Entry owner)
        {
            var provider = new ReceiverName();
            foreach (var handle in type.GetMethods())
            {
                var method = reader.GetMethodDefinition(handle);
                if ((method.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public ||
                    !HasExtensionAttribute(reader, method.GetCustomAttributes())) continue;
                var signature = method.DecodeSignature(provider, null);
                if (signature.ParameterTypes.Length == 0) continue;
                var name = reader.GetString(method.Name);
                extensionNames.Add(name);
                Add(extensions, signature.ParameterTypes[0], new Extension(owner, name, MetadataTokens.GetToken(handle)));
            }
        }

        internal IEnumerable<MethodInfo> Methods(Type receiver, string name)
        {
            if (name != null && !extensionNames.Contains(name)) yield break;
            foreach (var type in new[] { receiver }.Concat(receiver.GetInterfaces()))
                for (Type t = type; t != null; t = t.BaseType)
                {
                    var key = t.IsArray ? "[]" : (t.IsGenericType ? t.GetGenericTypeDefinition() : t).FullName;
                    if (key == null || !extensions.TryGetValue(key, out var candidates)) continue;
                    foreach (var candidate in candidates)
                        if (name == null || string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
                            yield return candidate.Resolve();
                }
        }

        private sealed class ReceiverName : ISignatureTypeProvider<string, object>
        {
            public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte kind)
            {
                var t = r.GetTypeDefinition(h);
                return r.GetString(t.Namespace) + "." + r.GetString(t.Name);
            }
            public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte kind)
            {
                var t = r.GetTypeReference(h);
                return r.GetString(t.Namespace) + "." + r.GetString(t.Name);
            }
            public string GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte kind) =>
                r.GetTypeSpecification(h).DecodeSignature(this, c);
            public string GetPrimitiveType(PrimitiveTypeCode code) => "System." + code;
            public string GetGenericInstantiation(string type, ImmutableArray<string> args) => type;
            public string GetSZArrayType(string element) => "[]";
            public string GetArrayType(string element, ArrayShape shape) => "[]";
            public string GetModifiedType(string modifier, string type, bool required) => type;
            public string GetByReferenceType(string element) => element;
            public string GetPinnedType(string element) => element;
            public string GetPointerType(string element) => element + "*";
            public string GetGenericMethodParameter(object c, int index) => "System.Object";
            public string GetGenericTypeParameter(object c, int index) => "System.Object";
            public string GetFunctionPointerType(MethodSignature<string> signature) => "System.IntPtr";
        }
    }
}
#endif
