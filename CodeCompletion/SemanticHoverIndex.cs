using PascalABCCompiler.SemanticTree;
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

        internal static SemanticHoverIndex Build(IProgramNode tree, string file, string text,
            DomSyntaxTreeVisitor dom, IEnumerable<method_call> syntax, IEnumerable<dot_node> memberAccesses)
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
            foreach (var call in syntax)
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

            // An extension without parentheses is represented by a dot expression.
            // Keep these ranges separate so the original non-generic path is unchanged.
            var implicitCalls = new Dictionary<(int, int), (int Start, string Name, bool Member)>();
            foreach (var member in memberAccesses)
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

            var calls = new Dictionary<int, (int End, string Signature)>();
            void Save((int Start, string Name, bool Member) token, string signature)
            {
                if (string.IsNullOrEmpty(signature)) return;
                if (calls.TryGetValue(token.Start, out var previous) && previous.Signature != signature)
                    signature = null;
                calls[token.Start] = (token.Start + token.Name.Length, signature);
            }
            void Record(IFunctionCallNode call)
            {
                var loc = call.Location;
                if (!Local(loc)) return;
                var range = (Offset(loc.begin_line_num, loc.begin_column_num),
                    Offset(loc.end_line_num, loc.end_column_num));

                // The compiler lowers a property read to its selected getter.
                if (implicitCalls.TryGetValue(range, out var propertyToken))
                {
                    if (call.function is ICompiledMethodNode compiled)
                    {
                        var description = dom.FormatSemanticCompiledProperty(compiled.method_info, propertyToken.Name);
                        if (description != null)
                        {
                            Save(propertyToken, description);
                            return;
                        }
                    }
                    else if (call.function is ICommonMethodNode common &&
                        common.common_comprehensive_type != null &&
                        !common.common_comprehensive_type.is_generic_type_definition &&
                        !common.common_comprehensive_type.is_generic_type_instance)
                    {
                        var property = common.common_comprehensive_type?.properties?.FirstOrDefault(p =>
                            ReferenceEquals(p.get_function, common) &&
                            string.Equals(p.name, propertyToken.Name, StringComparison.OrdinalIgnoreCase) && Local(p.Location));
                        if (property != null &&
                            dom.FindScopeByLocation(property.Location.begin_line_num, property.Location.begin_column_num) is ElementScope propertyDeclaration &&
                            propertyDeclaration.si.kind == PascalABCCompiler.Contracts.CodeCompletion.SymbolKind.Property)
                        {
                            Save(propertyToken, propertyDeclaration.Description);
                            return;
                        }
                    }
                }

                // Generic instances can have synthetic names. The original function
                // supplies the source name, and the instance supplies all actual types.
                if (call.function is function_node instance && instance.is_generic_function_instance &&
                    instance.original_function is function_node original)
                {
                    bool isExtension = original.is_extension_method;
                    if (!tokens.TryGetValue(range, out var genericToken) &&
                        (!isExtension || !implicitCalls.TryGetValue(range, out genericToken))) return;
                    // The non-extension case covers ordinary unqualified functions.
                    if (genericToken.Member != isExtension ||
                        !string.Equals(original.name, genericToken.Name, StringComparison.OrdinalIgnoreCase)) return;
                    if (!isExtension && !(call is ICommonNamespaceFunctionCallNode ||
                        call is ICommonNestedInFunctionFunctionCallNode)) return;
                    Save(genericToken, dom.FormatSemanticFunction(instance, original.name, isExtension,
                        loc.begin_line_num, loc.begin_column_num));
                    return;
                }

                if (!(call.function is ICommonFunctionNode fn) || fn.is_generic_function ||
                    !Local(fn.Location) || !tokens.TryGetValue(range, out var token) ||
                    !string.Equals(fn.name, token.Name, StringComparison.OrdinalIgnoreCase)) return;
                if (token.Member)
                {
                    if (!(call is ICommonMethodCallNode method) || method.method.is_constructor ||
                        method.method.common_comprehensive_type.is_generic_type_definition ||
                        method.method.common_comprehensive_type.is_generic_type_instance) return;
                }
                else if (!(call is ICommonNamespaceFunctionCallNode || call is ICommonNestedInFunctionFunctionCallNode))
                    return;

                // The selected declaration's coordinates identify the overload, even
                // for identical result types. Use the existing Pascal formatter.
                var declaration = dom.FindScopeByLocation(fn.Location.begin_line_num, fn.Location.begin_column_num) as ProcScope;
                if (declaration is ProcRealization implementation) declaration = implementation.def_proc;
                if (declaration == null || declaration.IsExtension ||
                    !string.Equals(declaration.Name, fn.name, StringComparison.OrdinalIgnoreCase) ||
                    declaration.parameters.Count != fn.parameters.Length) return;
                Save(token, declaration.Description);
            }

            void Visit(IStatementNode node)
            {
                switch (node)
                {
                    case IStatementsListNode block:
                        foreach (var local in block.LocalVariables) Visit(local.inital_value);
                        foreach (var statement in block.statements) Visit(statement);
                        break;
                    case IFunctionCallNode call:
                        Record(call);
                        if (call is ICommonMethodCallNode method) Visit(method.obj);
                        foreach (var argument in call.real_parameters) Visit(argument);
                        break;
                    case IReturnNode ret: Visit(ret.return_value); break;
                    case IIfNode test: Visit(test.condition); Visit(test.then_body); Visit(test.else_body); break;
                    case IWhileNode loop: Visit(loop.condition); Visit(loop.body); break;
                    case IRepeatNode repeat: Visit(repeat.body); Visit(repeat.condition); break;
                    case IForNode cycle: Visit(cycle.initialization_statement); Visit(cycle.while_expr); Visit(cycle.body); break;
                }
            }

            void Routine(ICommonFunctionNode f)
            {
                if (f.is_generic_function || (f.Location != null && !Local(f.Location))) return;
                Visit(f.function_code);
                foreach (var nested in f.functions_nodes) Routine(nested);
            }

            foreach (var ns in tree.namespaces)
            {
                if (!Local(ns.Location)) continue;
                foreach (var f in ns.functions) Routine(f);
                foreach (var type in ns.types)
                    if (Local(type.Location) && !type.is_generic_type_definition)
                        foreach (var method in type.methods) Routine(method);
            }
            return new SemanticHoverIndex(calls);
        }
    }
}
