// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)

using System;
using System.Collections.Generic;
using System.IO;
using Languages.Facade;

namespace CodeCompletion
{
    /// <summary>
    /// Editor-neutral hover description calculation.
    /// </summary>
    public static class HoverService
    {
        public static int MapUnchangedLine(string analyzed, string current, int offset) =>
            offset < 0 || offset >= current.Length ? -1 : SemanticHoverSnapshot.MapOffset(analyzed, current, offset);

        public static void DocumentEdited(string fileName, DomConverter previous) =>
            SemanticHoverSnapshot.Edited(fileName, previous?.HoverSnapshot);

        public static string GetPendingDescription(string fileName, string text, int offset) =>
            SemanticHoverSnapshot.FindPending(fileName, text, offset);

        public static string GetDescription(
            ILanguage language,
            DomConverter domConverter,
            string fileName,
            string text,
            int offset,
            int line,
            int column)
        {
            return GetDescriptionCore(language, domConverter, fileName, text, offset, line, column, out _);
        }

        private static string GetGenericAliasTargetDescription(DomConverter model, int line, int column)
        {
            if (!(model?.visitor.FindScopeByLocation(line + 1, column + 1) is TypeSynonim alias) ||
                !alias.IsInScope(alias.GenericTargetNameLocation, line + 1, column + 1))
                return null;
            return alias.actType?.WithRefreshedDescription().Description;
        }

        private static TemplateParameterScope FindDeclaredTemplateParameter(DomConverter model,
            string text, int offset, int line, int column)
        {
            if (model == null || string.IsNullOrEmpty(text) || offset < 0 || offset >= text.Length)
                return null;
            int start = offset;
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_')) start--;
            int previous = start - 1;
            while (previous >= 0 && char.IsWhiteSpace(text[previous])) previous--;
            if (previous < 0 || (text[previous] != '<' && text[previous] != ','))
                return null;

            var scope = model.visitor.FindScopeByLocation(line + 1, column + 1);
            // The right hand side of a type alias can refer to its own type parameters.
            if (scope is TypeSynonim alias)
            {
                int end = start;
                while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_')) end++;
                if (offset >= end) return null;
                return alias.FindAliasParameter(text.Substring(start, end - start));
            }
            if (!(scope is TemplateParameterScope parameter) ||
                parameter.loc == null || parameter.loc.begin_line_num != line + 1 ||
                parameter.loc.begin_column_num != column + 1 - (offset - start))
                return null;
            string name = parameter.Name;
            if (string.IsNullOrEmpty(name) || start + name.Length > text.Length ||
                offset >= start + name.Length ||
                string.Compare(text, start, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) != 0)
                return null;
            return parameter;
        }

        internal static string GetDescriptionCore(ILanguage language, DomConverter domConverter,
            string fileName, string text, int offset, int line, int column, out bool fromIndex)
        {
            fromIndex = false;
            if (language == null)
                return null;

            if (ReferenceEquals(language, LanguageProvider.Instance.MainLanguage))
            {
                var signature = domConverter?.HoverSnapshot?.Find(fileName, text, offset)
                    ?? GetPendingDescription(fileName, text, offset);
                if (signature != null)
                {
                    fromIndex = true;
                    return signature;
                }
            }

            // Only the isolated model can be queried while the editor DOM is busy.
            if (!System.Threading.Monitor.TryEnter(CodeCompletionController.ModelSyncRoot))
                return SemanticWorker.PreviousHover(fileName, text, offset);
            try
            {
                if (domConverter?.IsRetired == true)
                    return SemanticWorker.PreviousHover(fileName, text, offset);
                var old = domConverter?.AnalysisSourceText;
                if (old != null && old != text && MapUnchangedLine(old, text, offset) is int mapped && mapped >= 0 && mapped != offset)
                {
                    line = 0;
                    for (int i = 0; i < mapped; i++)
                        if (old[i] == '\n') line++;
                    column = mapped - (mapped == 0 ? 0 : old.LastIndexOf('\n', mapped - 1) + 1);
                    return GetFallbackDescription(language, domConverter, fileName, old, mapped, line, column);
                }
                return GetFallbackDescription(language, domConverter, fileName, text, offset, line, column);
            }
            finally
            {
                System.Threading.Monitor.Exit(CodeCompletionController.ModelSyncRoot);
            }
        }

        internal static string GetFallbackDescription(ILanguage language, DomConverter domConverter,
            string fileName, string text, int offset, int line, int column)
        {
            if (ReferenceEquals(language, LanguageProvider.Instance.MainLanguage))
            {
                var parameter = FindDeclaredTemplateParameter(domConverter, text, offset, line, column);
                if (parameter != null) return parameter.Description;
                var aliasTarget = GetGenericAliasTargetDescription(domConverter, line, column);
                if (aliasTarget != null) return aliasTarget;
            }

            // Do not describe a routine or value as an expression when the parser
            // found its name in a type reference that did not resolve to a type.
            if (domConverter != null && domConverter.visitor.IsNonTypeReference(text, offset, line, column))
                return null;

            PascalABCCompiler.Contracts.Parsers.KeywordKind keyword;
            string expressionWithoutBrackets;
            var expressionText = language.LanguageIntellisenseSupport.FindExpressionFromAnyPosition(
                offset, text, line, column, out keyword, out expressionWithoutBrackets);

            if (expressionText == null)
                expressionText = expressionWithoutBrackets;

            if (expressionText == null)
                return null;

            var errors = new List<PascalABCCompiler.Errors.Error>();
            var warnings = new List<PascalABCCompiler.Errors.CompilerWarning>();
            var expression = language.Parser.GetExpression(
                "test" + Path.GetExtension(fileName), expressionText, errors, warnings);

            // Pascal permits a dereference marker before the expression.
            if (errors.Count > 0 && ReferenceEquals(language, LanguageProvider.Instance.MainLanguage))
            {
                var textWithoutLeadingSpaces = expressionText.TrimStart();
                if (textWithoutLeadingSpaces.Length > 0 && textWithoutLeadingSpaces[0] == '^')
                {
                    errors.Clear();
                    expressionWithoutBrackets = expressionWithoutBrackets.TrimStart().Substring(1);
                    expression = language.Parser.GetExpression(
                        "test" + Path.GetExtension(fileName),
                        textWithoutLeadingSpaces.Substring(1),
                        errors,
                        warnings);
                }
            }

            var errorsWithoutBrackets = new List<PascalABCCompiler.Errors.Error>();
            var expressionWithoutBracketsTree = language.Parser.GetExpression(
                "test" + Path.GetExtension(fileName),
                expressionWithoutBrackets,
                errorsWithoutBrackets,
                warnings);

            if (expressionWithoutBracketsTree == null || errorsWithoutBrackets.Count > 0)
            {
                // A qualified implementation header such as T<U>.P is not a Pascal expression.
                // Use the resolved method only when the cursor is on its name in that header.
                if (domConverter != null && domConverter.visitor.FindScopeByLocation(line + 1, column + 1) is ProcRealization method &&
                    method.IsInScope(method.methodNameLocation, line + 1, column + 1))
                {
                    string methodName = method.def_proc.si.name;
                    return domConverter.GetDescription(new PascalABCCompiler.SyntaxTree.ident(methodName),
                        fileName, methodName, line, column,
                        PascalABCCompiler.Contracts.Parsers.KeywordKind.Function, true);
                }

                return null;
            }

            var useHeader = false;
            if (expression == null || errors.Count > 0)
            {
                useHeader = true;
                expression = expressionWithoutBracketsTree;
            }

            string description = domConverter == null ? null : domConverter.GetDescription(
                expression, fileName, expressionWithoutBrackets, line, column, keyword, useHeader);
            if (!string.IsNullOrEmpty(description) || useHeader ||
                !ReferenceEquals(language, LanguageProvider.Instance.MainLanguage) ||
                !(expressionWithoutBracketsTree is PascalABCCompiler.SyntaxTree.dot_node))
                return description;

            int next = offset;
            while (next < text.Length && (char.IsLetterOrDigit(text[next]) || text[next] == '_')) next++;
            while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
            if (next == text.Length || text[next] != '(')
                return description;

            // An unfinished call may still have a resolvable receiver in the existing model.
            return domConverter?.GetDescription(expressionWithoutBracketsTree, fileName,
                expressionWithoutBrackets, line, column, keyword, true);
        }
    }
}
