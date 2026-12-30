using PascalABCCompiler.SemanticTree;
using PascalABCCompiler.Contracts.CodeCompletion;
using PascalABCCompiler.SyntaxTree;
using PascalABCCompiler.TreeRealization;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CodeCompletion
{
    // Only offsets and already formatted signatures survive ClearAll.
    internal sealed class SemanticHoverIndex
    {
        private readonly (int Start, int End, string Signature)[] entries;
        internal int Count => entries.Length;

        internal object[] Export(SemanticHoverSnapshot snapshot)
        {
            var offsets = new int[entries.Length * 2];
            var signatures = new string[entries.Length];
            for (int i = 0; i < entries.Length; i++)
                (offsets[2*i], offsets[2*i+1], signatures[i]) = entries[i];
            return new object[] { offsets, signatures, snapshot.ExportDependencies() };
        }

        internal SemanticHoverIndex(int[] offsets, string[] signatures)
        {
            entries = new (int, int, string)[signatures.Length];
            for (int i = 0; i < entries.Length; i++)
                entries[i] = (offsets[2*i], offsets[2*i+1], signatures[i]);
        }

        private SemanticHoverIndex(Dictionary<int, (int End, string Signature)> calls)
        {
            entries = calls.Where(c => c.Value.Signature != null).OrderBy(c => c.Key)
                .Select(c => (c.Key, c.Value.End, c.Value.Signature)).ToArray();
        }

        internal string Find(int offset)
        {
            int lo = 0, hi = entries.Length;
            while (lo < hi)
            {
                int i = lo + (hi - lo) / 2;
                if (offset < entries[i].Start) hi = i;
                else if (offset >= entries[i].End) lo = i + 1;
                else return entries[i].Signature;
            }
            return null;
        }

        internal static string TypeName(string name)
        {
            int generic = name?.IndexOfAny(new[] { '`', '<' }) ?? -1;
            return generic >= 0 ? name.Substring(0, generic) : name;
        }

        // Collect source ranges independently of the DOM's type inference, which may
        // skip conditions and other expressions that do not affect declaration types.
        internal sealed class SourceNodes : WalkingVisitorNew
        {
            internal readonly List<method_call> Calls = new List<method_call>();
            internal readonly List<dot_node> Members = new List<dot_node>();
            internal readonly List<indexer> Indexers = new List<indexer>();
            internal readonly List<assign> Assignments = new List<assign>();
            internal readonly List<new_expr> Constructors = new List<new_expr>();
            internal readonly List<ident> TypeDeclarations = new List<ident>();

            internal SourceNodes(compilation_unit unit)
            {
                OnEnter = node =>
                {
                    if (node is method_call call) Calls.Add(call);
                    if (node is dot_node member) Members.Add(member);
                    if (node is indexer indexed) Indexers.Add(indexed);
                    if (node is assign assignment) Assignments.Add(assignment);
                    if (node is new_expr creation && !creation.new_array) Constructors.Add(creation);
                    if (node is type_declaration declaration) TypeDeclarations.Add(declaration.type_name);
                };
                ProcessNode(unit);
            }
        }

        internal static SemanticHoverIndex Build(IProgramNode tree, string file, string text,
            DomSyntaxTreeVisitor dom, SourceNodes source, IEnumerable<ident> parameters,
            Dictionary<ident, ident> references, IEnumerable<ident> values,
            IEnumerable<var_definition_node> compiledVariables,
            IEnumerable<(location Location, named_type_reference Reference, type_node Type)> compiledTypeReferences)
        {
            var lines = new List<int> { 0 };
            for (int i = 0; i < text.Length; i++)
                if (text[i] == '\n' || (text[i] == '\r' && (i + 1 == text.Length || text[i+1] != '\n')))
                    lines.Add(i + 1);

            int Offset(int line, int column) =>
                line > 0 && line <= lines.Count && column > 0 ? lines[line - 1] + column - 1 : -1;
            bool Local(ILocation loc) => loc?.file_name != null && string.Equals(Path.GetFullPath(loc.file_name), file,
                Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

            // Match both ends of a call or the exact name span. Never search the
            // surrounding statement for an identifier with a similar spelling.
            var tokens = new Dictionary<(int, int), (int Start, string Name, bool Member)>();
            foreach (var call in source.Calls)
            {
                var callee = call.dereferencing_value;
                if (callee is ident_with_templateparams generic) callee = generic.name;
                var member = callee as dot_node;
                var name = member?.right ?? callee;
                if (name is ident_with_templateparams memberGeneric) name = memberGeneric.name;
                var id = name as ident;
                var span = id?.source_context;
                if (span == null || call.source_context == null || string.IsNullOrEmpty(id.name)) continue;
                int start = Offset(span.begin_position.line_num, span.begin_position.column_num);
                int end = Offset(span.end_position.line_num, span.end_position.column_num);
                if (start < 0 || end >= text.Length || end - start + 1 != id.name.Length ||
                    string.Compare(text, start, id.name, 0, id.name.Length, StringComparison.OrdinalIgnoreCase) != 0) continue;
                var whole = call.source_context;
                int first = Offset(whole.begin_position.line_num, whole.begin_position.column_num);
                int last = Offset(whole.end_position.line_num, whole.end_position.column_num);
                var token = (start, id.name, member != null);
                tokens[(start, end)] = token;
                if (first >= 0 && first <= start && last > end && last < text.Length && text[last] == ')')
                    tokens[(first, last)] = token;
            }

            // Constructor semantic locations are the source type, not the entire new expression.
            var constructorTokens = new Dictionary<(int, int), (int Start, string Name, bool Member)>();
            foreach (var creation in source.Constructors)
            {
                var type = creation.type;
                var named = (type as template_type_reference)?.name ?? type as named_type_reference;
                var id = named?.names.LastOrDefault();
                if (id?.source_context == null || type.source_context == null) continue;
                // Semantic analysis adds the generic arity to Pascal type names (Box`1).
                string name = id.name;
                int arity = name?.IndexOf('`') ?? -1;
                if (arity > 0) name = name.Substring(0, arity);
                int start = Offset(id.source_context.begin_position.line_num, id.source_context.begin_position.column_num);
                int end = Offset(id.source_context.end_position.line_num, id.source_context.end_position.column_num);
                if (start < 0 || end >= text.Length || string.IsNullOrEmpty(name) ||
                    end - start + 1 != name.Length ||
                    string.Compare(text, start, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) != 0)
                    continue;
                int first = Offset(type.source_context.begin_position.line_num, type.source_context.begin_position.column_num);
                int last = Offset(type.source_context.end_position.line_num, type.source_context.end_position.column_num);
                constructorTokens[(start, end)] = (start, name, false);
                if (first >= 0 && last >= end && last < text.Length)
                    constructorTokens[(first, last)] = (start, name, false);
            }

            // An extension without parentheses is represented by a dot expression.
            // Keep these ranges separate so the original non-generic path is unchanged.
            var implicitCalls = new Dictionary<(int, int), (int Start, string Name, bool Member)>();
            foreach (var member in source.Members)
            {
                if (!(member.right is ident id) || id.source_context == null || member.source_context == null)
                    continue;
                var span = id.source_context;
                int start = Offset(span.begin_position.line_num, span.begin_position.column_num);
                int end = Offset(span.end_position.line_num, span.end_position.column_num);
                if (start < 0 || end >= text.Length || string.IsNullOrEmpty(id.name) ||
                    end - start + 1 != id.name.Length ||
                    string.Compare(text, start, id.name, 0, id.name.Length, StringComparison.OrdinalIgnoreCase) != 0)
                    continue;
                var whole = member.source_context;
                int first = Offset(whole.begin_position.line_num, whole.begin_position.column_num);
                int last = Offset(whole.end_position.line_num, whole.end_position.column_num);
                var token = (start, id.name, true);
                implicitCalls[(start, end)] = token;
                if (first >= 0 && first <= start && last == end)
                    implicitCalls[(first, last)] = token;
            }

            // The lowered accessor for an indexed read or a write may be located
            // on the whole index expression or assignment, rather than its name.
            var propertyAccesses = new Dictionary<(int, int), (int Start, string Name, bool Member)>();
            var defaultIndexers = new Dictionary<(int, int), (int Bracket, int ReceiverEnd)>();
            void AddDefaultIndexer((int, int) range, int bracket, int receiverEnd)
            {
                var index = (bracket, receiverEnd);
                if (defaultIndexers.TryGetValue(range, out var previous) && previous != index)
                    index = (-1, -1);
                defaultIndexers[range] = index;
            }
            void RecordPropertyAccess(syntax_tree_node syntax, addressed_value target)
            {
                if (syntax.source_context == null || target == null) return;
                var span = syntax.source_context;
                var range = (Offset(span.begin_position.line_num, span.begin_position.column_num),
                    Offset(span.end_position.line_num, span.end_position.column_num));
                if (range.Item1 < 0 || range.Item2 >= text.Length) return;
                if (target is indexer indexed)
                {
                    target = indexed.dereferencing_value;
                    var receiverSpan = target?.source_context;
                    if (receiverSpan != null)
                    {
                        var receiverRange = (Offset(receiverSpan.begin_position.line_num, receiverSpan.begin_position.column_num),
                            Offset(receiverSpan.end_position.line_num, receiverSpan.end_position.column_num));
                        int bracket = receiverRange.Item2 + 1;
                        while (bracket > 0 && bracket <= range.Item2 && char.IsWhiteSpace(text[bracket])) bracket++;
                        if (bracket > 0 && bracket <= range.Item2 && text[bracket] == '[')
                        {
                            AddDefaultIndexer(range, bracket, receiverRange.Item2);
                            if (ReferenceEquals(syntax, indexed)) AddDefaultIndexer(receiverRange, bracket, receiverRange.Item2);
                        }
                    }
                }
                var member = target as dot_node;
                var id = member?.right as ident ?? target as ident;
                var nameSpan = id?.source_context;
                if (nameSpan == null || string.IsNullOrEmpty(id.name)) return;
                int start = Offset(nameSpan.begin_position.line_num, nameSpan.begin_position.column_num);
                int end = Offset(nameSpan.end_position.line_num, nameSpan.end_position.column_num);
                if (start < range.Item1 || end > range.Item2 || end - start + 1 != id.name.Length ||
                    string.Compare(text, start, id.name, 0, id.name.Length, StringComparison.OrdinalIgnoreCase) != 0) return;
                propertyAccesses[range] = (start, id.name, member != null);
            }
            foreach (var indexed in source.Indexers) RecordPropertyAccess(indexed, indexed);
            foreach (var assignment in source.Assignments) RecordPropertyAccess(assignment, assignment.to);

            // Match source declarations before accepting types from the
            // compiler. Generated variables are excluded by their position.
            Dictionary<int, string> DeclarationTokens(IEnumerable<ident> identifiers)
            {
                var declarations = new Dictionary<int, string>();
                foreach (var id in identifiers)
                {
                    if (id.source_context == null || string.IsNullOrEmpty(id.name)) continue;
                    int start = Offset(id.source_context.begin_position.line_num, id.source_context.begin_position.column_num);
                    int end = Offset(id.source_context.end_position.line_num, id.source_context.end_position.column_num);
                    if (start >= 0 && end < text.Length && end - start + 1 == id.name.Length &&
                        string.Compare(text, start, id.name, 0, id.name.Length, StringComparison.OrdinalIgnoreCase) == 0)
                        declarations[start] = id.name;
                }
                return declarations;
            }
            var parameterDeclarations = DeclarationTokens(parameters);
            var valueDeclarations = DeclarationTokens(values);

            var calls = new Dictionary<int, (int End, string Signature)>();
            void Save((int Start, string Name, bool Member) token, string signature)
            {
                if (string.IsNullOrEmpty(signature)) return;
                if (calls.TryGetValue(token.Start, out var previous) && previous.Signature != signature)
                    signature = null;
                calls[token.Start] = (token.Start + token.Name.Length, signature);
            }
            bool IsInstantiatedRoutine(IFunctionNode function) =>
                function is function_node node && node.is_generic_function_instance ||
                function is ICommonMethodNode method && method.common_comprehensive_type?.is_generic_type_instance == true;

            void RecordParameter(ICommonParameterNode parameter, ILocation location)
            {
                if (parameter == null || string.IsNullOrEmpty(parameter.name) ||
                    IsInstantiatedRoutine(parameter.function) || !Local(parameter.Location) || !Local(location)) return;
                int declarationStart = Offset(parameter.Location.begin_line_num, parameter.Location.begin_column_num);
                if (!parameterDeclarations.TryGetValue(declarationStart, out var name)) return;
                // Closure conversion inserts an alias named x for the physical
                // parameter <>x, preserving the original identifier's location.
                var parameterName = parameter.name;
                if (parameterName.StartsWith("<>", StringComparison.Ordinal) &&
                    PascalABCCompiler.TreeConverter.LambdaHelper.IsLambdaName(parameter.function?.name))
                    parameterName = parameterName.Substring(2);
                if (!string.Equals(name, parameterName, StringComparison.OrdinalIgnoreCase)) return;

                int start = Offset(location.begin_line_num, location.begin_column_num);
                int end = Offset(location.end_line_num, location.end_column_num);
                if (start < 0 || end >= text.Length || end - start + 1 != name.Length ||
                    string.Compare(text, start, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) != 0 ||
                    !(parameter.type is type_node type)) return;

                var signature = dom.FormatSemanticVariable(name, type, SymbolKind.Parameter,
                    parameter.Location.begin_line_num, parameter.Location.begin_column_num);
                Save((start, name, false), signature);
            }

            bool TryNameToken(ILocation loc, string name, out (int Start, string Name, bool Member) token)
            {
                token = default;
                if (!Local(loc) || string.IsNullOrEmpty(name)) return false;
                int start = Offset(loc.begin_line_num, loc.begin_column_num);
                int end = Offset(loc.end_line_num, loc.end_column_num);
                if (implicitCalls.TryGetValue((start, end), out token) &&
                    string.Equals(token.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
                if (start < 0 || end >= text.Length || end - start + 1 != name.Length ||
                    string.Compare(text, start, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) != 0)
                    return false;
                token = (start, name, false);
                return true;
            }

            // Closure conversion may represent a lambda parameter in its body as
            // a local alias with the source position of the original parameter.
            void RecordParameterAlias(IVAriableDefinitionNode variable, ILocation reference)
            {
                if (!(variable is ILocated located) || !TryNameToken(located.Location, variable.name, out var declaration) ||
                    !parameterDeclarations.TryGetValue(declaration.Start, out var name) ||
                    !string.Equals(name, variable.name, StringComparison.OrdinalIgnoreCase) ||
                    !calls.TryGetValue(declaration.Start, out var entry) || string.IsNullOrEmpty(entry.Signature) ||
                    !TryNameToken(reference, name, out var token)) return;
                Save(token, entry.Signature);
            }

            void RecordValue(string name, ILocation declaration, ILocation reference,
                Func<int, int, string> format)
            {
                if (!TryNameToken(declaration, name, out var declared) ||
                    !valueDeclarations.TryGetValue(declared.Start, out var sourceName) ||
                    !string.Equals(sourceName, name, StringComparison.OrdinalIgnoreCase)) return;
                var signature = format(declaration.begin_line_num, declaration.begin_column_num);
                Save(declared, signature);
                if (reference != null && TryNameToken(reference, name, out var token))
                    Save(token, signature);
            }

            void RecordNamespaceVariable(ICommonNamespaceVariableNode variable, ILocation reference = null)
            {
                if (variable == null) return;
                if (variable.name.EndsWith("$") && Local(reference))
                {
                    foreach (var ev in variable.comprehensive_namespace.events)
                        if (ReferenceEquals(ev.Field, variable) && RecordEventAt(ev, reference)) return;
                }
                if (Local(variable.Location))
                    RecordValue(variable.name, variable.Location, reference, (line, column) =>
                        dom.FormatSemanticNamespaceVariable(variable, line, column, true));
                else if (TryNameToken(reference, variable.name, out var token))
                    Save(token, dom.FormatSemanticNamespaceVariable(variable, reference.begin_line_num, reference.begin_column_num, false));
            }

            void RecordField(ICommonClassFieldNode field, ILocation reference = null)
            {
                if (field == null || field.common_comprehensive_type == null) return;
                if (field.name.EndsWith("$") && Local(reference))
                {
                    foreach (var ev in GetCommonEvents(field.common_comprehensive_type))
                        if (ReferenceEquals(ev.Field, field) && RecordEventAt(ev, reference)) return;
                }
                if (field.common_comprehensive_type.is_generic_type_instance)
                {
                    if (TryNameToken(reference, field.name, out var token))
                        Save(token, dom.FormatSemanticInstantiatedField(field,
                            reference.begin_line_num, reference.begin_column_num));
                    return;
                }
                RecordValue(field.name, field.Location, reference, (line, column) =>
                    dom.FormatSemanticVariable(field.name, field.type as type_node, SymbolKind.Field, line, column));
            }

            void RecordConstant(IConstantDefinitionNode constant, ILocation reference = null)
            {
                if (!(constant is ILocated located)) return;
                RecordValue(constant.name, located.Location, reference, (line, column) =>
                    dom.FormatSemanticConstant(constant, line, column));
            }

            void RecordCompiledField(ICompiledClassFieldNode field, ILocation reference)
            {
                if (field != null && TryNameToken(reference, field.name, out var token))
                    Save(token, dom.FormatSemanticCompiledField(field.compiled_field));
            }

            // Generic instances keep their instantiated properties in used_members,
            // not in ICommonTypeNode.properties.
            var commonProperties = new Dictionary<ICommonTypeNode, ICommonPropertyNode[]>();
            ICommonPropertyNode[] GetCommonProperties(ICommonTypeNode owner)
            {
                if (!commonProperties.TryGetValue(owner, out var properties))
                {
                    properties = owner is generic_instance_type_node instance
                        ? instance.used_members.Values.OfType<ICommonPropertyNode>().ToArray()
                        : owner.properties;
                    commonProperties.Add(owner, properties);
                }
                return properties;
            }

            bool TryMemberToken(ILocation loc, (int, int) range, string name,
                out (int Start, string Name, bool Member) token)
            {
                if ((propertyAccesses.TryGetValue(range, out token) || implicitCalls.TryGetValue(range, out token)) &&
                    string.Equals(token.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
                return TryNameToken(loc, name, out token);
            }

            bool TryPropertyToken(IFunctionCallNode call, ILocation loc, (int, int) range, string name,
                bool isDefault, out (int Start, string Name, bool Member) token)
            {
                bool defaultAccess = defaultIndexers.TryGetValue(range, out var index) && isDefault && index.Bracket >= 0;
                IExpressionNode receiver = call is ICommonMethodCallNode commonCall ? commonCall.obj :
                    call is ICompiledMethodCallNode compiledCall ? compiledCall.obj : null;
                if (defaultAccess && receiver != null && !(receiver is IThisNode) && Local(receiver.Location) &&
                    Offset(receiver.Location.end_line_num, receiver.Location.end_column_num) == index.ReceiverEnd)
                {
                    token = (index.Bracket, "[", false);
                    return true;
                }
                if (TryMemberToken(loc, range, name, out token)) return true;
                if (!defaultAccess) return false;
                token = (index.Bracket, "[", false);
                return true;
            }

            const System.Reflection.BindingFlags MemberFlags = System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;

            bool RecordCompiledAccessor(IFunctionCallNode call, ICompiledMethodNode method, ILocation loc, (int, int) range)
            {
                var accessor = method.method_info;
                var owner = accessor?.DeclaringType;
                if (owner == null || !accessor.IsSpecialName) return false;
                if (accessor.Name.StartsWith("get_") || accessor.Name.StartsWith("set_"))
                {
                    foreach (var property in owner.GetProperties(MemberFlags))
                    {
                        if (property.GetGetMethod(true) != accessor && property.GetSetMethod(true) != accessor) continue;
                        bool isDefault = owner.GetCustomAttributes(typeof(System.Reflection.DefaultMemberAttribute), true)
                            .OfType<System.Reflection.DefaultMemberAttribute>().Any(a => a.MemberName == property.Name);
                        if (!TryPropertyToken(call, loc, range, property.Name, isDefault, out var token)) continue;
                        Save(token, dom.FormatSemanticCompiledProperty(property));
                        return true;
                    }
                }
                else if (accessor.Name.StartsWith("add_") || accessor.Name.StartsWith("remove_") || accessor.Name.StartsWith("raise_"))
                {
                    foreach (var ev in owner.GetEvents(MemberFlags))
                    {
                        if (ev.GetAddMethod(true) != accessor && ev.GetRemoveMethod(true) != accessor &&
                            ev.GetRaiseMethod(true) != accessor) continue;
                        if (!TryMemberToken(loc, range, ev.Name, out var token)) continue;
                        Save(token, dom.FormatSemanticCompiledEvent(ev));
                        return true;
                    }
                }
                return false;
            }

            bool RecordEvent(IEventNode ev, ILocation loc, (int, int) range)
            {
                if (ev is ICompiledEventNode compiled)
                {
                    if (!TryMemberToken(loc, range, compiled.CompiledEvent.Name, out var token)) return false;
                    Save(token, dom.FormatSemanticCompiledEvent(compiled.CompiledEvent));
                    return true;
                }
                string name = ev is ICommonEventNode member ? member.Name :
                    (ev as ICommonNamespaceEventNode)?.Name;
                if (name == null || !TryMemberToken(loc, range, name, out var eventToken)) return false;
                Save(eventToken, dom.FormatSemanticCommonEvent(ev, loc.begin_line_num, loc.begin_column_num));
                return true;
            }

            bool RecordEventAt(IEventNode ev, ILocation loc)
            {
                return Local(loc) && RecordEvent(ev, loc,
                    (Offset(loc.begin_line_num, loc.begin_column_num), Offset(loc.end_line_num, loc.end_column_num)));
            }

            IEnumerable<ICommonEventNode> GetCommonEvents(ICommonTypeNode owner) =>
                owner is generic_instance_type_node instance
                    ? instance.used_members.Values.OfType<ICommonEventNode>() : owner.events.AsEnumerable();

            bool RecordCommonEventAccessor(IFunctionCallNode call, ILocation loc, (int, int) range)
            {
                // Event subscription is lowered to an add/remove call covering the source assignment.
                if (!propertyAccesses.ContainsKey(range)) return false;
                if (call.function is ICommonMethodNode method && method.common_comprehensive_type is ICommonTypeNode owner)
                {
                    foreach (var ev in GetCommonEvents(owner))
                        if ((ReferenceEquals(ev.AddMethod, method) || ReferenceEquals(ev.RemoveMethod, method) ||
                            ReferenceEquals(ev.RaiseMethod, method)) && RecordEvent(ev, loc, range))
                            return true;
                }
                else if (call.function is ICommonNamespaceFunctionNode function)
                {
                    foreach (var ev in function.comprehensive_namespace.events)
                        if ((ReferenceEquals(ev.AddFunction, function) || ReferenceEquals(ev.RemoveFunction, function) ||
                            ReferenceEquals(ev.RaiseFunction, function)) && RecordEvent(ev, loc, range))
                            return true;
                }
                return false;
            }

            bool RecordCommonProperty(IFunctionCallNode call, ICommonMethodNode accessor, ILocation loc, (int, int) range)
            {
                var owner = accessor.common_comprehensive_type;
                if (owner == null) return false;
                foreach (var property in GetCommonProperties(owner))
                {
                    if (!ReferenceEquals(property.get_function, accessor) && !ReferenceEquals(property.set_function, accessor)) continue;
                    if (!TryPropertyToken(call, loc, range, property.name, ReferenceEquals(owner.default_property, property), out var token))
                        continue;
                    ElementScope declaration = null;
                    if (Local(property.Location))
                        declaration = dom.FindScopeByLocation(property.Location.begin_line_num, property.Location.begin_column_num) as ElementScope;
                    if (declaration?.si.kind != SymbolKind.Property ||
                        !string.Equals(declaration.Name, property.name, StringComparison.OrdinalIgnoreCase)) declaration = null;
                    Save(token, !owner.is_generic_type_instance && !owner.is_generic_type_definition && declaration != null
                        ? declaration.Description
                        : dom.FormatSemanticCommonProperty(property, declaration, loc.begin_line_num, loc.begin_column_num));
                    return true;
                }
                return false;
            }

            void Record(IFunctionCallNode call)
            {
                var loc = call.Location;
                if (!Local(loc)) return;
                var range = (Offset(loc.begin_line_num, loc.begin_column_num),
                    Offset(loc.end_line_num, loc.end_column_num));

                if (call is ICommonConstructorCall commonConstructor)
                {
                    if (constructorTokens.TryGetValue(range, out var commonConstructorToken) &&
                        commonConstructor.static_method is function_node constructor)
                        Save(commonConstructorToken, dom.FormatSemanticFunction(constructor, commonConstructorToken.Name, false,
                            loc.begin_line_num, loc.begin_column_num, commonConstructor.common_type as type_node, true));
                    return;
                }
                if (call is ICompiledConstructorCall compiledConstructor)
                {
                    if (constructorTokens.TryGetValue(range, out var compiledConstructorToken))
                        Save(compiledConstructorToken, dom.FormatSemanticCompiledConstructor(compiledConstructor.constructor.constructor_info));
                    return;
                }

                // Invoking a Pascal event accesses its generated backing field.
                // That receiver has no source location, but the Invoke call does.
                if (call.function.name == "Invoke")
                {
                    IExpressionNode receiver = call is ICommonMethodCallNode commonInvoke ? commonInvoke.obj :
                        call is ICompiledMethodCallNode compiledInvoke ? compiledInvoke.obj : null;
                    if (receiver is IStaticCommonClassFieldReferenceNode staticEvent && staticEvent.static_field.name.EndsWith("$"))
                        RecordField(staticEvent.static_field, loc);
                    else if (receiver is ICommonClassFieldReferenceNode instanceEvent && instanceEvent.field.name.EndsWith("$"))
                        RecordField(instanceEvent.field, loc);
                    else if (receiver is INamespaceVariableReferenceNode globalEvent && globalEvent.variable.name.EndsWith("$"))
                        RecordNamespaceVariable(globalEvent.variable, loc);
                }

                if (call.function is ICompiledMethodNode compiled && RecordCompiledAccessor(call, compiled, loc, range)) return;
                if (call.function is ICommonMethodNode common && RecordCommonProperty(call, common, loc, range)) return;
                if (RecordCommonEventAccessor(call, loc, range)) return;

                if (call.function is function_node memberFunction &&
                    call.function is IClassMemberNode member &&
                    member.comperehensive_type is type_node owner &&
                    !memberFunction.is_extension_method && (!memberFunction.is_generic_function || memberFunction.is_generic_function_instance))
                {
                    // A generic method instance can still report its original declaring type.
                    if (owner.is_generic_type_definition && call is ICommonMethodCallNode commonCall &&
                        commonCall.obj?.type is type_node receiver && receiver.is_generic_type_instance &&
                        ReferenceEquals(receiver.original_generic, owner))
                        owner = receiver;
                    bool constructedOwner = owner.is_generic_type_instance || owner is compiled_type_node compiledOwner &&
                        compiledOwner.compiled_type.IsGenericType && !compiledOwner.compiled_type.ContainsGenericParameters;
                    string name = (memberFunction.original_function ?? memberFunction).name;
                    if ((constructedOwner || owner.is_generic_type_definition || memberFunction.is_generic_function_instance) &&
                        (tokens.TryGetValue(range, out var memberToken) || implicitCalls.TryGetValue(range, out memberToken) ||
                         TryNameToken(loc, name, out memberToken)) &&
                        string.Equals(name, memberToken.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        Save(memberToken, dom.FormatSemanticFunction(memberFunction, name, false,
                            loc.begin_line_num, loc.begin_column_num, owner));
                        return;
                    }
                }

                // Generic instances can have synthetic names. The original function
                // supplies the source name, and the instance supplies all actual types.
                if (call.function is function_node instance && instance.is_generic_function_instance &&
                    instance.original_function is function_node original)
                {
                    bool isExtension = original.is_extension_method;
                    if (!tokens.TryGetValue(range, out var genericToken) &&
                        !TryNameToken(loc, original.name, out genericToken)) return;
                    if (!string.Equals(original.name, genericToken.Name, StringComparison.OrdinalIgnoreCase)) return;
                    // A unit qualifier also puts a dot before a regular function name.
                    if (isExtension && !genericToken.Member) return;
                    if (!isExtension && !(call is ICommonNamespaceFunctionCallNode ||
                        !genericToken.Member && call is ICommonNestedInFunctionFunctionCallNode)) return;
                    Save(genericToken, dom.FormatSemanticFunction(instance, original.name, isExtension,
                        loc.begin_line_num, loc.begin_column_num));
                    return;
                }

                // Ordinary CLR methods already carry the exact selected MethodInfo.
                // Generic calls and properties were handled above.
                if ((call is ICompiledMethodCallNode || call is ICompiledStaticMethodCallNode) &&
                    call.function is compiled_function_node clrFunction && !clrFunction.is_extension_method &&
                    ((ICompiledMethodNode)clrFunction).method_info is System.Reflection.MethodInfo clrMethod &&
                    !clrMethod.IsGenericMethod && clrMethod.DeclaringType != null && !clrMethod.DeclaringType.IsGenericType)
                {
                    if ((tokens.TryGetValue(range, out var clrToken) || TryNameToken(loc, clrMethod.Name, out clrToken)) &&
                        clrToken.Member && string.Equals(clrToken.Name, clrMethod.Name, StringComparison.OrdinalIgnoreCase))
                        Save(clrToken, dom.FormatSemanticCompiledMethod(clrMethod));
                    return;
                }

                if (!(call.function is ICommonFunctionNode fn) || fn.is_generic_function) return;
                if (!tokens.TryGetValue(range, out var token) && !TryNameToken(loc, fn.name, out token)) return;
                if (!string.Equals(fn.name, token.Name, StringComparison.OrdinalIgnoreCase)) return;

                bool staticCall = call is ICommonStaticMethodCallNode;
                bool namespaceCall = call is ICommonNamespaceFunctionCallNode;
                if (call is ICommonMethodCallNode || staticCall)
                {
                    if (!(fn is ICommonMethodNode method) || method.is_constructor ||
                        method.common_comprehensive_type.is_generic_type_definition ||
                        method.common_comprehensive_type.is_generic_type_instance ||
                        (!token.Member && !staticCall)) return;
                }
                else if (!namespaceCall && !(call is ICommonNestedInFunctionFunctionCallNode && !token.Member))
                    return;

                // The selected declaration's coordinates identify local overloads.
                if (Local(fn.Location))
                {
                    var declaration = dom.FindScopeByLocation(fn.Location.begin_line_num, fn.Location.begin_column_num) as ProcScope;
                    if (declaration is ProcRealization implementation) declaration = implementation.def_proc;
                    if (declaration != null && !declaration.IsExtension && (!staticCall || declaration.IsStatic) &&
                        string.Equals(declaration.Name, fn.name, StringComparison.OrdinalIgnoreCase) &&
                        declaration.parameters.Count == fn.parameters.Length)
                    {
                        if (!declaration.IsDocumentationHidden) Save(token, declaration.Description);
                        return;
                    }
                }

                // A reference to a routine in another unit has coordinates in that
                // unit. Match the compiler-selected signature in its own scope.
                if (namespaceCall || staticCall)
                    Save(token, dom.FormatSemanticOrdinaryFunction(fn, loc.begin_line_num, loc.begin_column_num));
            }

            var visited = new HashSet<IStatementNode>();
            void Visit(IStatementNode node)
            {
                if (node == null || !visited.Add(node)) return;
                switch (node)
                {
                    case IStatementsListNode block:
                        foreach (var local in block.LocalVariables) Visit(local.inital_value);
                        foreach (var statement in block.statements) Visit(statement);
                        break;
                    case ICommonParameterReferenceNode parameter:
                        RecordParameter(parameter.parameter, parameter.Location);
                        break;
                    case ILocalVariableReferenceNode localReference:
                        RecordParameterAlias(localReference.variable, localReference.Location);
                        break;
                    case ILocalBlockVariableReferenceNode blockReference:
                        RecordParameterAlias(blockReference.Variable, blockReference.Location);
                        break;
                    case INamespaceVariableReferenceNode namespaceVariable:
                        RecordNamespaceVariable(namespaceVariable.variable, namespaceVariable.Location);
                        break;
                    case ICommonClassFieldReferenceNode commonField:
                        RecordField(commonField.field, commonField.Location);
                        Visit(commonField.obj);
                        break;
                    case IStaticCommonClassFieldReferenceNode staticCommonField:
                        RecordField(staticCommonField.static_field, staticCommonField.Location);
                        break;
                    case ICompiledFieldReferenceNode compiledField:
                        RecordCompiledField(compiledField.field, compiledField.Location);
                        Visit(compiledField.obj);
                        break;
                    case IStaticCompiledFieldReferenceNode staticCompiledField:
                        RecordCompiledField(staticCompiledField.static_field, staticCompiledField.Location);
                        break;
                    case ICompiledStaticFieldReferenceNodeAsConstant fieldConstant:
                        Visit(fieldConstant.FieldReference);
                        break;
                    case INamespaceConstantReference namespaceConstant:
                        RecordConstant(namespaceConstant.Constant, namespaceConstant.Location);
                        break;
                    case IFunctionConstantReference functionConstant:
                        RecordConstant(functionConstant.Constant, functionConstant.Location);
                        break;
                    case IFunctionCallNode call:
                        Record(call);
                        if (call is ICommonMethodCallNode method) Visit(method.obj);
                        if (call is ICompiledMethodCallNode compiledMethod) Visit(compiledMethod.obj);
                        foreach (var argument in call.real_parameters) Visit(argument);
                        break;
                    case IReturnNode ret: Visit(ret.return_value); break;
                    case IIfNode test: Visit(test.condition); Visit(test.then_body); Visit(test.else_body); break;
                    case IWhileNode loop: Visit(loop.condition); Visit(loop.body); break;
                    case IRepeatNode repeat: Visit(repeat.body); Visit(repeat.condition); break;
                    case IForNode cycle:
                        Visit(cycle.initialization_statement);
                        Visit(cycle.init_while_expr);
                        Visit(cycle.while_expr);
                        Visit(cycle.body);
                        Visit(cycle.increment_statement);
                        break;
                    case IForeachNode each:
                        Visit(each.InWhatExpr);
                        Visit(each.Body);
                        break;
                    case ISwitchNode selection:
                        Visit(selection.case_expression);
                        foreach (var variant in selection.case_variants) Visit(variant);
                        Visit(selection.default_statement);
                        break;
                    case ICaseVariantNode branch:
                        foreach (var element in branch.elements) Visit(element);
                        foreach (var interval in branch.ranges) Visit(interval);
                        Visit(branch.statement_to_execute);
                        break;
                    case ICaseRangeNode range:
                        Visit(range.lower_bound);
                        Visit(range.high_bound);
                        break;
                    case ITryBlockNode attempt:
                        Visit(attempt.TryStatements);
                        foreach (var filter in attempt.ExceptionFilters) Visit(filter);
                        Visit(attempt.FinallyStatements);
                        break;
                    case IExceptionFilterBlockNode handler: Visit(handler.ExceptionHandler); break;
                    case IThrowNode thrown: Visit(thrown.exception_expresion); break;
                    case ILockStatement locked: Visit(locked.LockObject); Visit(locked.Body); break;
                    case ILabeledStatementNode labeled: Visit(labeled.statement); break;
                    case IAsNode cast: Visit(cast.left); break;
                    case IIsNode typeTest: Visit(typeTest.left); break;
                    case ISimpleArrayIndexingNode indexing:
                        Visit(indexing.array);
                        Visit(indexing.index);
                        if (indexing.indices != null)
                            foreach (var index in indexing.indices) Visit(index);
                        break;
                    case IGetAddrNode address: Visit(address.addr_of_expr); break;
                    case IDereferenceNode dereference: Visit(dereference.derefered_expr); break;
                    case IStatementsExpressionNode statementsExpression:
                        foreach (var statement in statementsExpression.statements) Visit(statement);
                        Visit(statementsExpression.expresion);
                        break;
                    case IQuestionColonExpressionNode conditional:
                        Visit(conditional.condition);
                        Visit(conditional.ret_if_true);
                        Visit(conditional.ret_if_false);
                        break;
                    case IDoubleQuestionColonExpressionNode coalesce:
                        Visit(coalesce.condition);
                        Visit(coalesce.ret_if_null);
                        break;
                    case IArrayInitializer arrayInitializer:
                        foreach (var element in arrayInitializer.ElementValues) Visit(element);
                        break;
                    case IRecordInitializer recordInitializer:
                        foreach (var field in recordInitializer.FieldValues) Visit(field);
                        break;
                    case IArrayConstantNode arrayConstant:
                        foreach (var element in arrayConstant.ElementValues) Visit(element);
                        break;
                    case IRecordConstantNode recordConstant:
                        foreach (var field in recordConstant.FieldValues) Visit(field);
                        break;
                    case ICommonStaticMethodCallNodeAsConstant constantCall: Visit(constantCall.MethodCall); break;
                    case ICompiledStaticMethodCallNodeAsConstant compiledConstantCall: Visit(compiledConstantCall.MethodCall); break;
                    case ICommonNamespaceFunctionCallNodeAsConstant namespaceCall: Visit(namespaceCall.MethodCall); break;
                    case IBasicFunctionCallNodeAsConstant basicCall: Visit(basicCall.MethodCall); break;
                    case ICommonConstructorCallAsConstant constructorCall: Visit(constructorCall.ConstructorCall); break;
                    case ICompiledConstructorCallAsConstant compiledConstructorCall: Visit(compiledConstructorCall.MethodCall); break;
                    case IStaticEventReference eventReference:
                        RecordEventAt(eventReference.Event, eventReference.Location);
                        if (eventReference is INonStaticEventReference instanceEvent) Visit(instanceEvent.obj);
                        break;
                    case ILambdaFunctionNode lambda: Visit(lambda.body); break;
                    case ILambdaFunctionCallNode lambdaCall:
                        Visit(lambdaCall.lambda);
                        foreach (var argument in lambdaCall.parameters) Visit(argument);
                        break;
                }
            }

            void Routine(ICommonFunctionNode f)
            {
                // Visit the source definition once. Instantiated signatures can
                // share its source coordinates but have different actual types.
                if (IsInstantiatedRoutine(f) || (f.Location != null && !Local(f.Location))) return;
                foreach (var parameter in f.parameters)
                    if (parameter is ICommonParameterNode commonParameter)
                        RecordParameter(commonParameter, commonParameter.Location);
                foreach (var constant in f.constants) RecordConstant(constant);
                foreach (var variable in f.var_definition_nodes) Visit(variable.inital_value);
                Visit(f.function_code);
                foreach (var nested in f.functions_nodes) Routine(nested);
            }

            foreach (var ns in tree.namespaces)
            {
                if (!Local(ns.Location)) continue;
                foreach (var constant in ns.constants) RecordConstant(constant);
                foreach (var variable in ns.variables)
                {
                    RecordNamespaceVariable(variable);
                    Visit(variable.inital_value);
                }
                foreach (var ev in ns.events) RecordEventAt(ev, ev.Location);
                foreach (var f in ns.functions) Routine(f);
                foreach (var type in ns.types)
                    if (Local(type.Location) && !type.is_generic_type_instance)
                    {
                        foreach (var field in type.fields)
                        {
                            RecordField(field);
                            Visit(field.inital_value);
                        }
                        foreach (var constant in type.constants) RecordConstant(constant);
                        foreach (var ev in type.events) RecordEventAt(ev, ev.Location);
                        foreach (var method in type.methods) Routine(method);
                    }
            }
            foreach (var variable in compiledVariables)
            {
                if (!(variable is ILocalVariableNode || variable is ILocalBlockVariableNode) ||
                    !(variable is ILocated located) || !Local(located.Location)) continue;
                if (variable is ILocalVariableNode local && IsInstantiatedRoutine(local.function)) continue;
                var loc = located.Location;
                int start = Offset(loc.begin_line_num, loc.begin_column_num);
                int end = Offset(loc.end_line_num, loc.end_column_num);
                if (!valueDeclarations.TryGetValue(start, out var name) || end - start + 1 != name.Length ||
                    !string.Equals(name, variable.name, StringComparison.OrdinalIgnoreCase)) continue;
                Save((start, name, false), dom.FormatSemanticVariable(name, variable.type, SymbolKind.Variable,
                    loc.begin_line_num, loc.begin_column_num));
            }

            // The IntelliSense compiler may omit statements from its semantic
            // tree. Apply a resolved declaration signature only to references
            // already bound to that exact declaration by the DOM.
            foreach (var binding in references)
            {
                var declaration = binding.Value?.source_context;
                var reference = binding.Key.source_context;
                if (declaration == null || reference == null) continue;
                int declarationStart = Offset(declaration.begin_position.line_num, declaration.begin_position.column_num);
                if ((!parameterDeclarations.TryGetValue(declarationStart, out var name) &&
                    !valueDeclarations.TryGetValue(declarationStart, out name)) ||
                    !calls.TryGetValue(declarationStart, out var entry) || string.IsNullOrEmpty(entry.Signature))
                    continue;
                int start = Offset(reference.begin_position.line_num, reference.begin_position.column_num);
                int end = Offset(reference.end_position.line_num, reference.end_position.column_num);
                if (start >= 0 && end < text.Length && end - start + 1 == name.Length &&
                    string.Compare(text, start, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) == 0)
                    Save((start, name, false), entry.Signature);
            }
            // Constructor signatures take precedence over a type reference at the same token.
            var typeEntries = new Dictionary<int, (int End, string Signature)>();
            void SaveType((int Start, string Name, bool Member) token, string signature)
            {
                if (string.IsNullOrEmpty(signature) || calls.ContainsKey(token.Start)) return;
                if (typeEntries.TryGetValue(token.Start, out var previous) && previous.Signature != signature)
                    signature = null;
                typeEntries[token.Start] = (token.Start + token.Name.Length, signature);
            }
            foreach (var reference in compiledTypeReferences)
            {
                string name = TypeName(reference.Reference.names.LastOrDefault()?.name);
                if (name?.IndexOf('.') < 0 && TryNameToken(reference.Location, name, out var token))
                    SaveType(token, dom.FormatSemanticTypeReference(reference.Type, reference.Reference,
                        reference.Location.begin_line_num, reference.Location.begin_column_num));
            }

            var typeDeclarations = new Dictionary<int, string>();
            foreach (var declaration in source.TypeDeclarations)
            {
                var span = declaration?.source_context;
                if (span == null) continue;
                string name = TypeName(declaration.name);
                int start = Offset(span.begin_position.line_num, span.begin_position.column_num);
                if (start >= 0 && !string.IsNullOrEmpty(name) && start <= text.Length - name.Length &&
                    string.Compare(text, start, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) == 0)
                    typeDeclarations[start] = name;
            }
            void RecordTypeDeclaration(string name, ILocation loc)
            {
                if (!Local(loc)) return;
                name = TypeName(name);
                int start = Offset(loc.begin_line_num, loc.begin_column_num);
                if (typeDeclarations.TryGetValue(start, out var declared) &&
                    string.Equals(name, declared, StringComparison.OrdinalIgnoreCase))
                    SaveType((start, declared, false), dom.FormatSemanticTypeDeclaration(declared, loc.begin_line_num, loc.begin_column_num));
            }
            foreach (var ns in tree.namespaces)
            {
                if (!Local(ns.Location)) continue;
                foreach (var type in ns.types) RecordTypeDeclaration(type.name, type.Location);
                foreach (var alias in ns.type_synonims) RecordTypeDeclaration(alias.name, alias.Location);
            }
            foreach (var entry in typeEntries) calls.Add(entry.Key, entry.Value);
            return new SemanticHoverIndex(calls);
        }
    }
}
