using PascalABCCompiler.SemanticTree;
using PascalABCCompiler.SyntaxTree;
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
            DomSyntaxTreeVisitor dom, IEnumerable<method_call> syntax)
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
                var member = call.dereferencing_value as dot_node;
                var id = (member?.right ?? call.dereferencing_value) as ident;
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

            var calls = new Dictionary<int, (int End, string Signature)>();
            void Record(IFunctionCallNode call)
            {
                var loc = call.Location;
                if (!(call.function is ICommonFunctionNode fn) || fn.is_generic_function ||
                    !Local(loc) || !Local(fn.Location) ||
                    !tokens.TryGetValue((Offset(loc.begin_line_num, loc.begin_column_num),
                        Offset(loc.end_line_num, loc.end_column_num)), out var token) ||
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
                string signature = declaration.Description;
                if (string.IsNullOrEmpty(signature)) return;
                if (calls.TryGetValue(token.Start, out var previous) && previous.Signature != signature)
                    signature = null;
                calls[token.Start] = (token.Start + token.Name.Length, signature);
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
