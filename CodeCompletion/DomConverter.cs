// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using PascalABCCompiler.SyntaxTree;
using System.Reflection;
using PascalABCCompiler;
using PascalABCCompiler.TreeRealization;
using PascalABCCompiler.Contracts.CodeCompletion;
using PascalABCCompiler.Contracts.Parsers;

namespace CodeCompletion
{
    public struct RetValue
    {
        public object prim_val;

        public string string_val
        {
            get
            {
                string s = (string)prim_val;
                if (s != null && s.StartsWith("'") && s.EndsWith("'"))
                    s = s.Substring(1, s.Length - 2);
                return s;
            }
            set
            {
                prim_val = "'" + value + "'";
            }
        }
    }

    public class DomConverter : ICodeCompletionDomConverter
    {
        public DomSyntaxTreeVisitor visitor;
        //TreeConverterSymbolTable tcst;
        public CodeCompletionController controller;
        internal bool PublishModule { get; set; } = true;
        internal SemanticHoverSnapshot HoverSnapshot;
        internal string SemanticHoverDiagnosticStatus { get; set; }
        internal System.Threading.Tasks.Task SemanticReady = System.Threading.Tasks.Task.CompletedTask;
        private volatile bool retired;
        internal bool IsRetired => retired;

        public void Retire()
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (retired) return;
                retired = true;
                visitor.entry_scope?.Clear();
                visitor.cur_scope?.Clear();
            }
        }
        public bool is_compiled = false;
        private Exception preparationError;
        internal string AnalysisSourceText;

        // Approximate the caret only for a provisional answer. The current text
        // supplies the expression, while scopes still use the old coordinates.
        public int PreviousCompletionOffset(string current, int offset, char trigger)
        {
            string old = AnalysisSourceText;
            if (TryGetCompletionOffset(current, offset, trigger, out int mapped)) return mapped;
            int prefix = 0;
            while (prefix < offset && prefix < old.Length && old[prefix] == current[prefix]) prefix++;
            if (prefix == offset) return offset;
            int before = old.Length, after = current.Length;
            while (before > prefix && after > prefix && old[before - 1] == current[after - 1])
            {
                before--;
                after--;
            }
            if (offset >= after) return before + offset - after;
            // A new expression on a new line belongs to the insertion scope.
            int lineStart = current.LastIndexOf('\n', offset - 1) + 1;
            int oldStart = before == 0 ? 0 : old.LastIndexOf('\n', before - 1) + 1;
            if (lineStart >= prefix && oldStart >= prefix && oldStart + offset - lineStart <= before &&
                string.CompareOrdinal(current, lineStart, old, oldStart, offset - lineStart) == 0)
                return oldStart + offset - lineStart;
            return prefix;
        }

        // A request may add the trigger itself as well as change a different body.
        // Compare both sides separately, keeping the receiver and its scope intact.
        public bool TryGetCompletionOffset(string current, int triggerOffset, char trigger, out int modelOffset)
        {
            modelOffset = triggerOffset;
            string old = AnalysisSourceText;
            if (old == null || current == null || triggerOffset < 0 || triggerOffset > current.Length ||
                retired || !is_compiled) return false;
            if (old == current) return true;

            int prefix = 0;
            while (prefix < triggerOffset && prefix < old.Length && old[prefix] == current[prefix]) prefix++;
            int oldEnd = old.Length, newEnd = current.Length;
            while (newEnd > triggerOffset && oldEnd > prefix && old[oldEnd - 1] == current[newEnd - 1])
            {
                oldEnd--;
                newEnd--;
            }

            int lineStart = triggerOffset == 0 ? 0 : current.LastIndexOf('\n', triggerOffset - 1) + 1;
#if NETFRAMEWORK
            // A new expression on its own line can use the enclosing scope of the
            // last successful DOM. Only accept an insertion: edits to declarations
            // elsewhere in the same body must still wait for a fresh model.
            int nextLine = current.Length > old.Length ? current.IndexOf('\n', triggerOffset) + 1 : 0;
            bool insertedLine = nextLine > triggerOffset && current.Length - old.Length == nextLine - lineStart &&
                lineStart <= prefix && string.CompareOrdinal(old, lineStart, current, nextLine, old.Length - lineStart) == 0;
            // Enter may have been analysed before the receiver was typed.
            bool filledBlankLine = oldEnd == prefix && prefix >= lineStart &&
                string.IsNullOrWhiteSpace(old.Substring(lineStart, prefix - lineStart)) &&
                prefix < old.Length && (old[prefix] == '\r' || old[prefix] == '\n') &&
                IsTriggerEdit(current, triggerOffset, newEnd, trigger);
            if (lineStart > 0 && (insertedLine || filledBlankLine) && BodyAt(lineStart) != null)
            {
                modelOffset = lineStart;
                return true;
            }

#endif
            if (prefix < triggerOffset)
            {
                // The edit precedes the receiver. Anchor the old position at the
                // matching suffix, allowing an unfinished selector on this line.
                int oldLine = oldEnd == 0 ? 0 : old.LastIndexOf('\n', oldEnd - 1) + 1;
                modelOffset = oldLine + triggerOffset - lineStart;
                if (modelOffset > oldEnd || modelOffset < prefix ||
                    !IsTriggerEdit(old, modelOffset, oldEnd, trigger) ||
                    !IsTriggerEdit(current, triggerOffset, newEnd, trigger)) return false;
                int start = triggerOffset;
                int previous = modelOffset;
                while (start > prefix && previous > prefix && current[start - 1] == old[previous - 1])
                {
                    start--;
                    previous--;
                }
                return start <= lineStart && IsOtherBody(prefix, previous, modelOffset);
            }

            if (IsTriggerEdit(old, triggerOffset, oldEnd, trigger) &&
                IsTriggerEdit(current, triggerOffset, newEnd, trigger)) return true;

            // A later edit can follow a newly inserted trigger. Align the rest
            // of the statement before checking the changed body.
            int oldTail = TriggerEnd(old, triggerOffset, trigger);
            int newTail = TriggerEnd(current, triggerOffset, trigger);
            while (oldTail < oldEnd && newTail < newEnd && old[oldTail] == current[newTail])
            {
                oldTail++;
                newTail++;
            }
            return IsOtherBody(oldTail, oldEnd, triggerOffset);
        }

        private static int TriggerEnd(string source, int start, char trigger)
        {
            if (start >= source.Length || source[start] != trigger) return start;
            int end = start + 1;
            while (end < source.Length && source[end] != ';' && source[end] != '\n' && source[end] != '\r') end++;
            return end;
        }

        private static bool IsTriggerEdit(string source, int start, int end, char trigger)
        {
            if (start == end) return true;
            if (start > end || source[start] != trigger) return false;
            for (int i = start + 1; i < end; i++)
                if (source[i] == '\n' || source[i] == '\r' || source[i] == ';') return false;
            return true;
        }

        private bool IsOtherBody(int start, int end, int receiver)
        {
            if (end < start || visitor.CompletionBodies.Count < 2) return false;
            var edited = BodyAt(start);
            if (edited == null || edited != BodyAt(end)) return false;
            var target = BodyAt(receiver);
            return target != null && target != edited;
        }

        private location BodyAt(int offset)
        {
            int line = LineAt(offset);
            int column = offset - (offset == 0 ? -1 : AnalysisSourceText.LastIndexOf('\n', offset - 1));
            foreach (var body in visitor.CompletionBodies)
                if ((line > body.begin_line_num || line == body.begin_line_num && column > body.begin_column_num) &&
                    (line < body.end_line_num || line == body.end_line_num && column < body.end_column_num))
                    return body;
            return null;
        }

        private int LineAt(int offset)
        {
            int line = 1;
            for (int i = 0; i < offset; i++)
                if (AnalysisSourceText[i] == '\n') line++;
            return line;
        }

        public bool TryMapCompletionPosition(string current, int offset, char trigger, ref int line, ref int column)
        {
            if (!TryGetCompletionOffset(current, offset, trigger, out int mapped)) return false;
            if (mapped != offset || AnalysisSourceText != current)
            {
                line = LineAt(mapped) - 1;
                column = mapped - (mapped == 0 ? 0 : AnalysisSourceText.LastIndexOf('\n', mapped - 1) + 1);
            }
            return true;
        }
#if PABCNET_MODERN
        /// <summary>Source/PCU files consulted while preparing this document's references.</summary>
        public IReadOnlyCollection<string> ReferencedSourceFiles { get; internal set; } = Array.Empty<string>();
        internal WpfReferenceIndex WpfReferences;
        internal IReadOnlyList<string> AnalysisReferencePaths = Array.Empty<string>();
#endif

        public Exception LastConversionError
        {
            get { return preparationError ?? visitor.LastConversionError; }
        }

        internal void SetPreparationError(Exception error)
        {
            preparationError = error;
            is_compiled = false;
        }

        // TODO: Требуется адаптировать к многоязычности  EVA
        public static SymInfo[] standard_units;
        private HashSet<Assembly> cur_used_assemblies;
        public CompilationUnit unit;

        private void InitModules()
        {
            try
            {
                if (CodeCompletionController.comp == null)
                    return;

                var options = CodeCompletionController.comp.CompilerOptions;
                string pattern = $"*{StringConstants.pascalSourceFileExtension}";
                string[] files;
                if (options.StandardLibrarySourceDirectory != null)
                {
                    files = new[] { options.TargetLibrarySourceDirectory, options.StandardLibrarySourceDirectory }
                        .Where(Directory.Exists)
                        .SelectMany(directory => Directory.EnumerateFiles(directory, pattern))
                        .GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                        .Select(group => group.First())
                        .ToArray();
                }
                else
                {
                    string directory = CodeCompletionNameHelper.MainLibSourceDirectoryExists() ? "LibSource" : "Lib";
                    files = Directory.GetFiles(Path.Combine(options.SystemDirectory, directory), pattern);
                }
                standard_units = new SymInfo[files.Length];
                int i = 0;
                foreach (string s in files)
                {
                    string fname = Path.GetFileNameWithoutExtension(s);
                    if (fname == "__RedirectIOMode" || fname == "__RunMode" || fname == StringConstants.pascalExtensionsUnitName)
                        continue;
                    SymInfo si = new SymInfo(Path.GetFileNameWithoutExtension(s), SymbolKind.Namespace, null);
                    si.IsUnitNamespace = true;
                    
                    si.description = GetUnitDescription(s);
                    standard_units[i++] = si;
                }
            }
            catch (Exception e)
            {
                //standard_units = new SymInfo[0];
            }
        }

        private string GetUnitDescription(string fileName)
        {
            var reader = File.OpenText(fileName);
            string line = null;
            string doc = "";
            while (!reader.EndOfStream)
            {
                line = reader.ReadLine();
                if (line.StartsWith("///"))
                    doc += line.Substring(3) + Environment.NewLine;
                else if (line.StartsWith("unit"))
                    break;
            }
            reader.Close();
            return doc;
        }

        bool ICodeCompletionDomConverter.IsCompiled
        {
            get
            {
                return is_compiled && !IsRetired;
            }
        }

        IBaseScope ICodeCompletionDomConverter.EntryScope
        {
            get
            {
                return IsRetired ? null : visitor.entry_scope;
            }
        }

        public DomConverter(CodeCompletionController controller)
        {
            visitor = new DomSyntaxTreeVisitor(this);
            this.controller = controller;
            if (standard_units == null) InitModules();
        }

        public void ConvertToDom(compilation_unit cu)
        {
            ConvertToDom(cu, false);
        }

        private compilation_unit pendingSemanticUnit;

        internal void ConvertToDom(compilation_unit cu, bool deferSemanticCorrection)
        {
            if (CodeCompletionController.comp != null)
                CodeCompletionController.comp.CompilerOptions.SourceFileName = cu.file_name;
            visitor.Convert(cu, deferSemanticCorrection);
            is_compiled = visitor.ConversionSucceeded && visitor.entry_scope != null;
            cur_used_assemblies = visitor.cur_used_assemblies;
            if (is_compiled && deferSemanticCorrection && HoverSnapshot == null && visitor.CanApplySemanticCorrection)
                pendingSemanticUnit = cu;
        }

        internal bool ApplyDeferredSemanticCorrection()
        {
            var unit = pendingSemanticUnit;
            if (unit == null)
                return false;

            pendingSemanticUnit = null;
            visitor.ApplySemanticCorrection(unit);
            return true;
        }

        public bool IsAssembliesChanged()
        {
            return visitor.entry_scope.IsAssembliesChanged();
        }

        public definition_node[] GetNamesAfterDot(expression expr, string str, int line, int col, KeywordKind keyword, ref definition_node root)
        {
            unit.SemanticTree.find_by_location(line, col);
            return null;
        }

        /// <summary>
        /// Получение имен после точки
        /// </summary>
        public SymInfo[] GetName(expression expr, string str, int line, int col, KeywordKind keyword, ref SymScope root)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                SetCurrentUsedAssemblies();
                try { return GetNameCore(expr, str, line, col, keyword, ref root); }
                finally { RestoreCurrentUsedAssemblies(); }
            }
        }

        private SymInfo[] GetNameCore(expression expr, string str, int line, int col, KeywordKind keyword, ref SymScope root)
        {
            if (visitor.cur_scope == null) return null;
            if (col + 1 > str.Length)
                col -= str.Length;
            SymScope si = visitor.FindScopeByLocation(line + 1, col);//stv.cur_scope;
            if (si == null)
            {
                si = visitor.FindScopeByLocation(line, col + 1);
                if (si == null)
                    return null;
            }
            string trimed = str.Trim();
            if (trimed.Length > 0 && trimed[0] == '(' && trimed[trimed.Length - 1] == ')')
                expr = new bracket_expr(expr);
            ExpressionVisitor ev = new ExpressionVisitor(expr, si, visitor);
           
            si = ev.GetScopeOfExpression(true, false);
            root = si;
            if (si is ElementScope) root = (si as ElementScope).sc;
            else if (si is ProcScope) root = (si as ProcScope).return_type;
            if (si != null)
            {
                if (!(si is TypeScope) && !(si is NamespaceScope))
                {
                    SymInfo[] syms = si.GetNamesAsInObject(ev);
                    SymInfo[] ext_syms = null;
                    if (si is ElementScope)
                    {
                        SymScope root_scope = visitor.entry_scope;
                        //if (root_scope is ImplementationUnitScope || root_scope is BlockScope)
                        //    root_scope = root_scope.topScope;
                        ext_syms = root_scope.GetSymInfosForExtensionMethods((si as ElementScope).sc as TypeScope);
                    }
                        
                    List<SymInfo> lst = new List<SymInfo>();
                    lst.AddRange(syms);
                    if (ext_syms != null)
                        lst.AddRange(ext_syms);
                    List<SymInfo> lst_to_remove = new List<SymInfo>();
                    foreach (SymInfo si2 in lst)
                        if (si2.name.StartsWith("operator"))
                            lst_to_remove.Add(si2);
                    foreach (SymInfo si2 in lst_to_remove)
                        lst.Remove(si2);
                    return lst.ToArray();
                }
                else
                {
                    if (si is TypeScope)
                    {
                        return (si as TypeScope).GetNames(ev, keyword, false);
                    }
                    else
                    {
                        if (ev.entry_scope.InUsesRange(line + 1, col + 1))
                            keyword = KeywordKind.Uses;
                        return (si as NamespaceScope).GetNames(ev, keyword);
                    }
                }
            }
            return null;
        }

        public SymInfo[] GetOverridableMethods(int line, int col)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return GetOverridableMethodsCore(line, col);
            }
        }

        private SymInfo[] GetOverridableMethodsCore(int line, int col)
        {
            if (visitor.cur_scope == null) return null;
            SymScope ss = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
            if (ss == null) return null;
            List<SymInfo> meths = new List<SymInfo>();
            SetCurrentUsedAssemblies();
            if (ss is TypeScope && ((ss as TypeScope).kind == SymbolKind.Class || (ss as TypeScope).kind == SymbolKind.Struct))
            {
                TypeScope ts = ss as TypeScope;
                if (ts.baseScope != null)
                {
                    List<ProcScope> procs = ts.baseScope.GetOverridableMethods();
                    for (int i = 0; i < procs.Count; i++)
                    {
                        SymScope elem = ts.FindNameOnlyInThisType(procs[i].Name);
                        if (elem == null || !(elem is ProcScope))
                        {
                            int pos = 0;
                            string full_name = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.ConstructOverridedMethodHeader(procs[i], out pos);
                            SymInfo si = new SymInfo(full_name.Substring(pos), procs[i].si.kind, full_name);
                            si.acc_mod = procs[i].si.acc_mod;
                            meths.Add(si);
                        }
                    }
                }
            }
            RestoreCurrentUsedAssemblies();
            return meths.ToArray();
        }

        public ProcScope[] GetNotImplementedMethodHeaders(int line, int col, ref Position pos)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return GetNotImplementedMethodHeadersCore(line, col, ref pos);
            }
        }

        private ProcScope[] GetNotImplementedMethodHeadersCore(int line, int col, ref Position pos)
        {
            if (visitor.cur_scope == null) return null;
            SymScope ss = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
            if (ss == null) return null;
            List<ProcScope> meths = new List<ProcScope>();
            pos.file_name = this.visitor.doc_name;
            SetCurrentUsedAssemblies();
            if (ss is TypeScope && (ss as TypeScope).kind == SymbolKind.Class)
            {
                TypeScope ts = ss as TypeScope;
                pos.line = ts.real_body_loc.begin_line_num;
                pos.column = ts.real_body_loc.begin_column_num;
                if (ts.baseScope != null)
                {
                    List<ProcScope> procs = ts.baseScope.GetAbstractMethods();
                    for (int i = 0; i < procs.Count; i++)
                    {
                        SymScope elem = ts.FindNameOnlyInThisType(procs[i].Name);
                        if (elem == null || !(elem is ProcScope))
                        {
                            meths.Add(new ProcRealization(procs[i], ts));
                        }
                    }
                }
                if (ts.implemented_interfaces != null)
                {
                    for (int i = 0; i < ts.implemented_interfaces.Count; i++)
                    {
                        List<ProcScope> procs = ts.implemented_interfaces[i].GetAbstractMethods();
                        for (int j = 0; j < procs.Count; j++)
                        {
                            SymScope elem = ts.FindNameOnlyInThisType(procs[j].Name);
                            if (elem == null || !(elem is ProcScope))
                            {
                                meths.Add(new ProcRealization(procs[j], ts));
                            }
                            else if (elem is ProcScope)
                            {
                                ProcScope ps = elem as ProcScope;
                                bool is_impl = false;
                                while (ps != null)
                                    if (ps.IsEqual(elem))
                                    {
                                        is_impl = true;
                                        break;
                                    }
                                    else ps = ps.nextProc;
                                if (!is_impl)
                                    meths.Add(new ProcRealization(procs[j], ts));
                            }
                        }
                    }
                }
            }
            RestoreCurrentUsedAssemblies();
            return meths.ToArray();
        }

        /// <summary>
        /// Получение списка нереализованных методов
        /// </summary>
        public ProcScope[] GetNotImplementedMethods(int line, int col, ref Position pos)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return GetNotImplementedMethodsCore(line, col, ref pos);
            }
        }

        private ProcScope[] GetNotImplementedMethodsCore(int line, int col, ref Position pos)
        {
            try
            {
                if (visitor.cur_scope == null) return null;
                SymScope ss = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
                if (ss == null) return null;
                List<ProcScope> meths = new List<ProcScope>();
                pos.file_name = this.visitor.doc_name;
                SetCurrentUsedAssemblies();
                if (ss is TypeScope && ((ss as TypeScope).kind == SymbolKind.Class || (ss as TypeScope).kind == SymbolKind.Struct))
                {
                    TypeScope ts = ss as TypeScope;

                    if (ts.topScope is InterfaceUnitScope)
                    {
                        SymScope impl_scope = (ts.topScope as InterfaceUnitScope).impl_scope;
                        if (impl_scope != null)
                        {
                            pos.line = impl_scope.loc.end_line_num;
                            pos.column = impl_scope.loc.end_column_num + 2;
                        }
                        else
                        {
                            pos.line = ts.loc.end_line_num;
                            pos.column = ts.loc.end_column_num + 2;
                        }
                    }
                    else
                    {
                        pos.line = ts.loc.end_line_num;
                        pos.column = ts.loc.end_column_num + 2;
                    }
                    foreach (SymScope symsc in ts.members)
                    {
                        ProcScope proc = symsc as ProcScope;
                        if (proc != null && !proc.already_defined && !proc.is_abstract && symsc.loc != null)
                        {
                            meths.Add((ProcScope)proc.WithRefreshedDescription());
                        }
                    }
                }
                else if (ss is ProcScope)
                {
                    TypeScope ts = (ss as ProcScope).topScope as TypeScope;
                    if (ts != null && (ts.kind == SymbolKind.Class || ts.kind == SymbolKind.Struct))
                    {
                        if (ts.topScope is InterfaceUnitScope)
                        {
                            SymScope impl_scope = (ts.topScope as InterfaceUnitScope).impl_scope;
                            if (impl_scope != null)
                            {
                                pos.line = impl_scope.loc.end_line_num;
                                pos.column = impl_scope.loc.end_column_num + 2;
                            }
                            else
                            {
                                pos.line = ts.loc.end_line_num;
                                pos.column = ts.loc.end_column_num + 2;
                            }
                        }
                        else
                        {
                            pos.line = ts.loc.end_line_num;
                            pos.column = ts.loc.end_column_num + 2;
                        }
                        foreach (SymScope symsc in ts.members)
                        {
                            ProcScope proc = symsc as ProcScope;
                            if (proc != null && !proc.already_defined && !proc.is_abstract && symsc.loc != null)
                            {
                                meths.Add((ProcScope)proc.WithRefreshedDescription());
                            }
                        }
                    }
                    else if (ts == null && (ss as ProcScope).topScope is InterfaceUnitScope)
                    {
                        SymScope impl_scope = ((ss as ProcScope).topScope as InterfaceUnitScope).impl_scope;
                        if (impl_scope != null)
                        {
                            pos.line = impl_scope.loc.end_line_num;
                            pos.column = impl_scope.loc.end_column_num + 2;
                            if (!(ss as ProcScope).already_defined && ss.loc != null)
                                meths.Add(ss as ProcScope);
                        }
                    }
                }
                RestoreCurrentUsedAssemblies();
                if (meths.Count > 0) return meths.ToArray();
            }
            catch
            {

            }
            RestoreCurrentUsedAssemblies();
            return null;
        }

        /// <summary>
        /// Получение описания символа
        /// </summary>
        public IBaseScope GetSymDefinition(expression expr, int line, int col, KeywordKind keyword)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return GetSymDefinitionCore(expr, line, col, keyword);
            }
        }

        private IBaseScope GetSymDefinitionCore(expression expr, int line, int col, KeywordKind keyword)
        {
            if (visitor.cur_scope == null) return null;
            SymScope ss = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
            if (ss == null) return null;
            bool on_proc = false;
            if (keyword == KeywordKind.Function || keyword == KeywordKind.Constructor || keyword == KeywordKind.Destructor)
            {
                if (ss is ProcRealization)
                {
                    if (expr is ident)
                    {
                        if ((expr as ident).name == (ss as ProcRealization).def_proc.si.name) on_proc = true;
                    }
                    else on_proc = true;
                }
                else if (ss is ProcScope)
                {
                    if (expr is ident)
                    {
                        if ((expr as ident).name == (ss as ProcScope).si.name) on_proc = true;
                    }
                    else on_proc = true;
                }
            }
            //if (!((keyword == KeywordKind.kw_proc || keyword == KeywordKind.kw_constr || keyword == KeywordKind.kw_destr) && ss is ProcScope))
            if (!on_proc)
            {
                SetCurrentUsedAssemblies();
                ExpressionVisitor ev = new ExpressionVisitor(expr, ss, visitor);
                ss = ev.GetScopeOfExpression();
                RestoreCurrentUsedAssemblies();
            }
            return ss;
        }

        /// <summary>
        /// Нахождение области видимости по координатам курсора
        /// </summary>
        public SymScope FindScopeByLocation(int line, int col)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return FindScopeByLocationCore(line, col);
            }
        }

        private SymScope FindScopeByLocationCore(int line, int col)
        {
            if (visitor.entry_scope != null)
                return visitor.entry_scope.FindScopeByLocation(line, col);
            return null;
        }

        /// <summary>
        /// Получение списка пространств имен
        /// </summary>
        public SymInfo[] GetNamespaces()
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return Array.Empty<SymInfo>();
                return GetNamespacesCore();
            }
        }

        private SymInfo[] GetNamespacesCore()
        {
            SymInfo[] elems = visitor.entry_scope.GetNamesInAllTopScopes(true, null, false);
            List<SymInfo> result_names = new List<SymInfo>();
            result_names.AddRange(standard_units);
            if (elems == null) return null;
            for (int i = 0; i < elems.Length; i++)
            {
                if (elems[i].kind == SymbolKind.Namespace && !elems[i].IsUnitNamespace)
                    result_names.Add(elems[i]);
            }
            return result_names.ToArray();
        }

        /// <summary>
        /// Получение имен, начинающихся с pattern
        /// </summary>
        public SymInfo[] GetNameByPattern(string pattern, int line, int col, bool all_names, int nest_level)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return GetNameByPatternCore(pattern, line, col, all_names, nest_level);
            }
        }

        private SymInfo[] GetNameByPatternCore(string pattern, int line, int col, bool all_names, int nest_level)
        {
            if (visitor.cur_scope == null) return null;
            SymScope si = visitor.FindScopeByLocation(line + 1, col);
            if (si == null)
            {
                si = visitor.FindScopeByLocation(line, col + 1);
                if (si == null)
                    si = visitor.cur_scope;
            }

            SymInfo[] elems = null;
            if (si == null) return null;
            if (pattern == null || pattern == "")
                elems = si.GetNamesInAllTopScopes(all_names, new ExpressionVisitor(si, visitor), false);
            else
                elems = si.GetNamesInAllTopScopes(all_names, new ExpressionVisitor(si, visitor), false);
            List<SymInfo> result_names = new List<SymInfo>();
            if (elems == null) return null;
            for (int i = 0; i < elems.Length; i++)
                if (pattern == null || pattern == "")
                {
                    if (!elems[i].name.StartsWith("$") && !elems[i].name.StartsWith("<") && !elems[i].name.StartsWith("get_<>") && !elems[i].name.StartsWith("set_<>"))
                        if (all_names)
                        {
                            if (elems[i].kind != SymbolKind.Namespace || nest_level == 0)
                                result_names.Add(elems[i]);
                            else
                            {
                                string name = elems[i].name;
                                string tmp = name;
                                int num_dot = 0;
                                for (int j = 0; j < nest_level; j++)
                                {
                                    int pos = tmp.IndexOf('.');
                                    if (pos != -1)
                                    {
                                        num_dot++;
                                        tmp = tmp.Substring(pos + 1, tmp.Length - pos - 1);
                                    }
                                    else break;
                                }
                                if (num_dot < nest_level)
                                    result_names.Add(elems[i]);
                            }
                        }
                        else
                        {
                            if (elems[i].kind != SymbolKind.Namespace) result_names.Add(elems[i]);
                            else if (elems[i].name.IndexOf('.') == -1) result_names.Add(elems[i]);
                        }
                }
                else
                if (elems[i].name.StartsWith(pattern, true, System.Globalization.CultureInfo.CurrentCulture))
                    result_names.Add(elems[i]);
            return result_names.ToArray();
        }

        /// <summary>
        /// Получение типов, начинающихся с pattern
        /// </summary>
        public SymInfo[] GetTypeByPattern(string pattern, int line, int col, bool all_names, int nest_level)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return GetTypeByPatternCore(pattern, line, col, all_names, nest_level);
            }
        }

        private SymInfo[] GetTypeByPatternCore(string pattern, int line, int col, bool all_names, int nest_level)
        {
            if (visitor.cur_scope == null) return null;
            SymScope si = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
            SymInfo[] elems = null;
            if (si == null)
            {
                elems = visitor.entry_scope.GetNamesInAllTopScopes(all_names, null, false);
            }
            else
            if (pattern == null || pattern == "") elems = si.GetNamesInAllTopScopes(all_names, new ExpressionVisitor(si, visitor), false);
            else elems = si.GetNamesInAllTopScopes(all_names, new ExpressionVisitor(si, visitor), false);
            List<SymInfo> result_names = new List<SymInfo>();
            if (elems == null) return null;
            for (int i = 0; i < elems.Length; i++)
                if (pattern != null && pattern != "")
                {
                    if (!elems[i].name.StartsWith("$"))
                        if (all_names)
                        {
                            if (elems[i].kind == SymbolKind.Namespace || elems[i].kind == SymbolKind.Class || elems[i].kind == SymbolKind.Type
                                || elems[i].kind == SymbolKind.Struct || elems[i].kind == SymbolKind.Delegate || elems[i].kind == SymbolKind.Enum
                                || elems[i].kind == SymbolKind.Interface)
                                result_names.Add(elems[i]);
                        }
                }
            return result_names.ToArray();
        }

        /// <summary>
        /// Выдает все типы (используется после new)
        /// </summary>
        public SymInfo[] GetTypes(expression expr, int line, int col, out SymInfo out_si)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired)
                {
                    out_si = default;
                    return null;
                }
                return GetTypesCore(expr, line, col, out out_si);
            }
        }

        private SymInfo[] GetTypesCore(expression expr, int line, int col, out SymInfo out_si)
        {
            out_si = null;
            if (visitor.cur_scope == null) return null;
            SymScope si = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
            SymInfo[] elems = null;
            if (si == null) return null;
            elems = si.GetNamesInAllTopScopes(true, new ExpressionVisitor(si, visitor), false);
            if (expr != null)
            {
                ExpressionVisitor ev = new ExpressionVisitor(expr, si, visitor);
                si = ev.GetScopeOfExpression();
                // A procedure name can resolve to a procedural type. It cannot follow new.
                if (si is TypeScope type && !type.IsDelegate)
                    si = new ElementScope(si);
                else if (si is ElementScope element && element.sc is TypeScope elementType && elementType.IsDelegate)
                    si = null;
            }
            List<SymInfo> result_names = new List<SymInfo>();
            if (elems == null) return null;
            for (int i = 0; i < elems.Length; i++)
            {
                SymInfo elem_si = elems[i];
                if (!elem_si.name.StartsWith("$") && !elem_si.is_static && (elem_si.kind == SymbolKind.Class || elem_si.kind == SymbolKind.Struct || elem_si.kind == SymbolKind.Namespace) && elem_si.kind != SymbolKind.Interface)
                {
                    if (expr != null && si != null && si is ElementScope &&
                    string.Compare(elem_si.name, (si as ElementScope).sc.si.name, true) == 0)
                    {
                        out_si = elem_si;
                        //out_si = new SymInfo(elems[i].name,elems[i].kind,elems[i].describe);
                        if ((si as ElementScope).sc is CompiledScope)
                        {
                            Type t = ((si as ElementScope).sc as CompiledScope).ctn;
                            expression name_expr = new ident(out_si.name);
                            if (out_si.name.IndexOf("<") != -1)
                            {
                                template_param_list tpl = new template_param_list();
                                int num_params = out_si.name.Split(',').Length;
                                for (var j=0; j<num_params; j++)
                                    tpl.Add(new named_type_reference("T"));
                                name_expr = new ident_with_templateparams(new ident(out_si.name.Substring(0, out_si.name.IndexOf("<"))), tpl);
                            }
                                
                            ExpressionVisitor ev = new ExpressionVisitor(name_expr, visitor.FindScopeByLocation(line + 1, col + 1), visitor);
                            if (ev.GetScopeOfExpression() == null)
                            {
                                out_si.name = t.Namespace + "." + out_si.name;
                            }

                        }
                        string s = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetSimpleDescriptionWithoutNamespace((si as ElementScope).sc as ITypeScope);
                        if (s != out_si.name)
                            out_si.addit_name = s;
                    }
                    result_names.Add(elem_si);
                }
            }
            if (out_si == null && expr != null && si != null && si is ElementScope)
            {
                out_si = (si as ElementScope).sc.si;
                if (!out_si.name.StartsWith("$") && out_si.kind != SymbolKind.Interface)
                {
                    out_si.name = (si as ElementScope).sc.GetFullName();
                    if ((si as ElementScope).sc is CompiledScope)
                    {
                        Type t = ((si as ElementScope).sc as CompiledScope).ctn;
                        expression name_expr = new ident(out_si.name);
                        if (out_si.name.IndexOf("<") != -1)
                        {
                            template_param_list tpl = new template_param_list();
                            int num_params = out_si.name.Split(',').Length;
                            for (var j = 0; j < num_params; j++)
                                tpl.Add(new named_type_reference("T"));
                            name_expr = new ident_with_templateparams(new ident(out_si.name.Substring(0, out_si.name.IndexOf("<"))), tpl);
                        }
                        ExpressionVisitor ev = new ExpressionVisitor(name_expr, visitor.FindScopeByLocation(line + 1, col + 1), visitor);
                        if (ev.GetScopeOfExpression() == null)
                        {
                            out_si.name = t.Namespace + "." + out_si.name;
                        }

                    }
                    result_names.Add(out_si);
                }
                else
                {
                    out_si = null;
                }
            }
            return result_names.ToArray();
        }

        private string get_references(Type t, out int lines)
        {
            lines = 0;
            StringBuilder assemblies = new StringBuilder();
            if (t.Module.ScopeName != "CommonLanguageRuntimeLibrary")
            {
                assemblies.AppendLine("{$reference " + t.Module.ScopeName + "}");
                lines++;
            }
            AssemblyName[] assm_names = t.Assembly.GetReferencedAssemblies();
            for (int i = 0; i < assm_names.Length; i++)
                if (assm_names[i].Name != "mscorlib" && assm_names[i].Name != "CommonLanguageRuntimeLibrary")
                {
                    assemblies.AppendLine("{$reference " + assm_names[i].Name + ".dll}");
                    lines++;
                }
            return assemblies.ToString();
        }

        private string prepare_file_name(string name)
        {
            name = name.Replace('+', '_');
            int ind = name.IndexOf('`');
            if (ind != -1)
                name = name.Substring(0, ind);
            return name;
        }

        /// <summary>
        /// Получить определение expr
        /// </summary>
        public List<Position> GetDefinition(expression expr, int line, int col, KeywordKind keyword, bool only_check)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return GetDefinitionCore(expr, line, col, keyword, only_check);
            }
        }

        private List<Position> GetDefinitionCore(expression expr, int line, int col, KeywordKind keyword, bool only_check)
        {
            List<Position> poses = new List<Position>();
            Position pos = new Position(); pos.line = -1; pos.column = -1;
            try
            {
                if (visitor.cur_scope == null) return poses;
                SymScope ss = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
                if (ss == null) return poses;
                bool on_proc = false;
                SetCurrentUsedAssemblies();
                if (keyword == KeywordKind.Function || keyword == KeywordKind.Constructor || keyword == KeywordKind.Destructor)
                {
                    if (ss is ProcRealization)
                    {
                        if (expr is ident)
                        {
                            if ((expr as ident).name == (ss as ProcRealization).def_proc.si.name)
                                on_proc = true;
                        }
                        else
                            on_proc = true;
                    }
                    else if (ss is ProcScope)
                    {
                        if (expr is ident)
                        {
                            if ((expr as ident).name == (ss as ProcScope).si.name)
                                on_proc = true;
                        }
                        else
                            on_proc = true;
                    }
                }
                //if (!((keyword == KeywordKind.kw_proc || keyword == KeywordKind.kw_constr || keyword == KeywordKind.kw_destr) && ss is ProcScope))
                if (!on_proc)
                //if (!((keyword == KeywordKind.kw_proc || keyword == KeywordKind.kw_constr || keyword == KeywordKind.kw_destr) && ss is ProcRealization))
                {
                    ExpressionVisitor ev = new ExpressionVisitor(expr, ss, visitor);
                    ss = ev.GetScopeOfExpression();
                }
                else
                if (ss is ProcRealization)
                    ss = (ss as ProcRealization).def_proc;
                if (ss != null)
                {
                    if (ss.loc != null)
                    {
                        if (!(ss.is_static && ss is ProcScope && (ss as ProcScope).is_constructor))
                        {
                            pos.line = ss.loc.begin_line_num;
                            pos.column = ss.loc.begin_column_num;
                            pos.file_name = ss.loc.file_name;
                            poses.Add(pos);
                        }  
                    }
                    else if (ss is ProcScope && (ss as ProcScope).is_constructor)
                    {
                        ss = (ss as ProcScope).declaringType;
                        if (ss.loc != null)
                        {
                            pos.line = ss.loc.begin_line_num;
                            pos.column = ss.loc.begin_column_num;
                            pos.file_name = ss.loc.file_name;
                            poses.Add(pos);
                        }
                    }
                    else if (ss is CompiledScope)
                    {
                        pos.from_metadata = true;
                        pos.line = 1;
                        pos.column = 1;
                        CompiledScope cs = ss as CompiledScope;
                        pos.metadata_title = prepare_file_name(cs.CompiledType.Name);
                        pos.full_metadata_title = cs.CompiledType.FullName;
                        if (cs.CompiledType.IsInterface)
                            pos.metadata_type = MetadataType.Interface;
                        else if (cs.CompiledType.BaseType == typeof(Delegate) || cs.CompiledType.BaseType == typeof(MulticastDelegate))
                            pos.metadata_type = MetadataType.Delegate;
                        else if (cs.CompiledType.IsEnum)
                            pos.metadata_type = MetadataType.Enumeration;
                        else if (cs.CompiledType.IsValueType)
                            pos.metadata_type = MetadataType.Struct;
                        else
                            pos.metadata_type = MetadataType.Class;
                        if (!only_check)
                        {
                            pos.metadata = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetCompiledTypeRepresentation(cs.CompiledType, cs.CompiledType, ref pos.line, ref pos.column);
                            Type t = cs.CompiledType;
                            int lines = 0;
                            int ind = pos.metadata.IndexOf('\n');
                            pos.metadata = pos.metadata.Insert(ind + 1, get_references(t, out lines));
                            pos.line += lines;
                        }
                        poses.Add(pos);
                    }
                    else if (ss is CompiledFieldScope)
                    {
                        pos.from_metadata = true;
                        pos.line = 1;
                        pos.column = 1;
                        CompiledFieldScope cfs = ss as CompiledFieldScope;
                        if (cfs.CompiledField.DeclaringType.IsEnum)
                            pos.metadata_type = MetadataType.EnumerationMember;
                        else
                            pos.metadata_type = MetadataType.Field;
                        pos.metadata_title = prepare_file_name(cfs.CompiledField.DeclaringType.Name);
                        if (!only_check)
                        {
                            pos.metadata = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetCompiledTypeRepresentation(cfs.CompiledField.DeclaringType, cfs.CompiledField, ref pos.line, ref pos.column);
                            Type t = cfs.CompiledField.DeclaringType;
                            int lines = 0;
                            int ind = pos.metadata.IndexOf('\n');
                            pos.metadata = pos.metadata.Insert(ind + 1, get_references(t, out lines));
                            pos.line += lines;
                        }
                        pos.full_metadata_title = cfs.CompiledField.DeclaringType.FullName + "." + cfs.CompiledField.Name;
                        poses.Add(pos);
                    }
                    else if (ss is CompiledMethodScope || ss is ProcScope && (ss as ProcScope).original_function is CompiledMethodScope)
                    {
                        pos.from_metadata = true;
                        pos.line = 1;
                        pos.column = 1;
                        CompiledMethodScope cms = ss as CompiledMethodScope;
                        if (cms == null)
                            cms = (ss as ProcScope).original_function as CompiledMethodScope;
                        pos.metadata_title = prepare_file_name(cms.CompiledMethod.DeclaringType.Name);
                        pos.metadata_type = MetadataType.Method;
                        if (!only_check)
                        {
                            pos.metadata = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetCompiledTypeRepresentation(cms.CompiledMethod.DeclaringType, cms.CompiledMethod, ref pos.line, ref pos.column);
                            Type t = cms.CompiledMethod.DeclaringType;
                            int lines = 0;
                            int ind = pos.metadata.IndexOf('\n');
                            pos.metadata = pos.metadata.Insert(ind + 1, get_references(t, out lines));
                            pos.line += lines;
                        }
                        pos.full_metadata_title = cms.CompiledMethod.DeclaringType.FullName + "." + cms.CompiledMethod.Name;
                        poses.Add(pos);
                    }
                    else if (ss is CompiledPropertyScope)
                    {
                        pos.from_metadata = true;
                        CompiledPropertyScope cps = ss as CompiledPropertyScope;
                        pos.metadata_title = prepare_file_name(cps.CompiledProperty.DeclaringType.Name);
                        pos.line = 1;
                        pos.column = 1;
                        pos.metadata_type = MetadataType.Property;
                        if (!only_check)
                        {
                            pos.metadata = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetCompiledTypeRepresentation((ss as CompiledPropertyScope).CompiledProperty.DeclaringType, (ss as CompiledPropertyScope).CompiledProperty, ref pos.line, ref pos.column);
                            Type t = cps.CompiledProperty.DeclaringType;
                            int lines = 0;
                            int ind = pos.metadata.IndexOf('\n');
                            pos.metadata = pos.metadata.Insert(ind + 1, get_references(t, out lines));
                            pos.line += lines;
                        }
                        pos.full_metadata_title = cps.CompiledProperty.DeclaringType.FullName + "." + cps.CompiledProperty.Name;
                        poses.Add(pos);
                    }
                    else if (ss is CompiledConstructorScope)
                    {
                        CompiledConstructorScope ccs = ss as CompiledConstructorScope;
                        pos.from_metadata = true;
                        pos.line = 1;
                        pos.column = 1;
                        pos.metadata_title = prepare_file_name(ccs.CompiledConstructor.DeclaringType.Name);
                        pos.metadata_type = MetadataType.Constructor;
                        if (!only_check)
                        {
                            pos.metadata = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetCompiledTypeRepresentation(ccs.CompiledConstructor.DeclaringType, ccs.CompiledConstructor, ref pos.line, ref pos.column);
                            Type t = ccs.CompiledConstructor.DeclaringType;
                            int lines = 0;
                            int ind = pos.metadata.IndexOf('\n');
                            pos.metadata = pos.metadata.Insert(ind + 1, get_references(t, out lines));
                            pos.line += lines;
                        }
                        pos.full_metadata_title = ccs.CompiledConstructor.DeclaringType.FullName + "." + ccs.CompiledConstructor.DeclaringType.Name;
                        poses.Add(pos);
                    }
                    else if (ss is CompiledEventScope)
                    {
                        CompiledEventScope ces = ss as CompiledEventScope;
                        pos.from_metadata = true;
                        pos.line = 1;
                        pos.column = 1;
                        pos.metadata_title = prepare_file_name(ces.CompiledEvent.DeclaringType.Name);
                        pos.metadata_type = MetadataType.Event;
                        if (!only_check)
                        {
                            pos.metadata = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetCompiledTypeRepresentation(ces.CompiledEvent.DeclaringType, ces.CompiledEvent, ref pos.line, ref pos.column);
                            Type t = ces.CompiledEvent.DeclaringType;
                            int lines = 0;
                            int ind = pos.metadata.IndexOf('\n');
                            pos.metadata = pos.metadata.Insert(ind + 1, get_references(t, out lines));
                            pos.line += lines;
                        }
                        pos.full_metadata_title = ces.CompiledEvent.DeclaringType.FullName + "." + ces.CompiledEvent.Name;
                        poses.Add(pos);
                    }
                    else if (ss is NamespaceScope)
                    {
                        pos.from_metadata = true;
                        pos.line = 1;
                        pos.column = 1;
                        pos.metadata_title = prepare_file_name((ss as NamespaceScope).name);
                        pos.metadata_type = MetadataType.Event;
                        pos.full_metadata_title = (ss as NamespaceScope).GetFullName();
                        poses.Add(pos);
                    }
                }
            }
            catch (Exception e)
            {

            }
            RestoreCurrentUsedAssemblies();
            return poses;
        }

        /// <summary>
        /// Получить реализацию expr
        /// </summary>
        public List<Position> GetRealization(expression expr, int line, int col, KeywordKind keyword)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return GetRealizationCore(expr, line, col, keyword);
            }
        }

        private List<Position> GetRealizationCore(expression expr, int line, int col, KeywordKind keyword)
        {
            List<Position> poses = new List<Position>();
            Position pos = new Position(); pos.line = -1; pos.column = -1;
            try
            {
                if (visitor.cur_scope == null) return poses;
                SymScope ss = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
                if (ss == null) return poses;
                //if (!(expr is ident && string.Compare((expr as ident).name,ss.si.name) == 0))
                bool on_proc = false;
                SetCurrentUsedAssemblies();
                if (keyword == KeywordKind.Function || keyword == KeywordKind.Constructor || keyword == KeywordKind.Destructor)
                {
                    if (ss is ProcRealization)
                    {
                        if (expr is ident)
                        {
                            if ((expr as ident).name == (ss as ProcRealization).def_proc.si.name)
                                on_proc = true;
                        }
                        else
                            on_proc = true;
                    }
                    else if (ss is ProcScope)
                    {
                        if (expr is ident)
                        {
                            if ((expr as ident).name == (ss as ProcScope).si.name)
                                on_proc = true;
                        }
                        else
                            on_proc = true;
                    }
                }
                //if (!((keyword == KeywordKind.kw_proc || keyword == KeywordKind.kw_constr || keyword == KeywordKind.kw_destr) && ss is ProcScope))
                if (!on_proc)
                //if (keyword != KeywordKind.kw_proc && keyword != KeywordKind.kw_constr && keyword != KeywordKind.kw_destr)
                {
                    ExpressionVisitor ev = new ExpressionVisitor(expr, ss, visitor);
                    ss = ev.GetScopeOfExpression();
                }
                while (ss != null && ss is ProcScope && (ss as ProcScope).procRealization != null && (ss as ProcScope).procRealization.loc != null)
                {
                    ProcRealization pr = (ss as ProcScope).procRealization;
                    pos.line = pr.loc.begin_line_num;
                    pos.column = pr.loc.begin_column_num;
                    pos.file_name = pr.loc.file_name;
                    poses.Add(pos);
                    if (on_proc) break;
                    //ss = (ss as ProcScope).nextProc;
                    ss = null;
                }
            }
            catch (Exception)
            {

            }
            RestoreCurrentUsedAssemblies();
            return poses;
        }

        /// <summary>
        /// Получить описание элемента при наведении мышью
        /// </summary>
        public string GetDescription(expression expr, string FileName, string expr_without_brackets, int line, int col, KeywordKind keyword, bool header)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return GetDescriptionCore(expr, FileName, expr_without_brackets, line, col, keyword, header);
            }
        }

        private string GetDescriptionCore(expression expr, string FileName, string expr_without_brackets, int line, int col, KeywordKind keyword, bool header)
        {
            if (visitor.cur_scope == null) return null;
            SymScope ss = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
            if (ss == null) return null;
            if (!header && ss.IsInScope(ss.head_loc, line + 1, col + 1))
            {
                List<PascalABCCompiler.Errors.Error> Errors = new List<PascalABCCompiler.Errors.Error>();
                List<PascalABCCompiler.Errors.CompilerWarning> Warnings = new List<PascalABCCompiler.Errors.CompilerWarning>();
                expr = Languages.Facade.LanguageProvider.Instance.SelectLanguageByExtension(FileName).Parser.GetExpression("test" + Path.GetExtension(FileName), expr_without_brackets, Errors, Warnings);
                if (expr == null || Errors.Count > 0)
                    return null;
            }
            TypeScope hoverReceiver = null;
            bool on_proc = false;
            SetCurrentUsedAssemblies();
            if (keyword == KeywordKind.Function || keyword == KeywordKind.Constructor || keyword == KeywordKind.Destructor)
            {
                if (ss is ProcRealization)
                {
                    if (expr is ident)
                    {
                        if ((expr as ident).name == (ss as ProcRealization).def_proc.si.name) on_proc = true;
                    }
                    else on_proc = true;
                }
                else if (ss is ProcScope)
                {
                    if (expr is ident)
                    {
                        if ((expr as ident).name == (ss as ProcScope).si.name) on_proc = true;
                    }
                    else on_proc = true;
                }
            }
            //if (!((keyword == KeywordKind.kw_proc || keyword == KeywordKind.kw_constr || keyword == KeywordKind.kw_destr) && ss is ProcScope))
            if (!on_proc)
            {
                ExpressionVisitor ev = new ExpressionVisitor(expr, ss, visitor);
                ev.mouse_hover = true;
                ss = ev.GetScopeOfExpression();
                hoverReceiver = ev.HoverReceiver;
                if (ss == null && keyword == KeywordKind.SquareBracket && 
                    expr is ident && !(expr as ident).name.EndsWith("Attribute"))
                {
                    (expr as ident).name = (expr as ident).name + "Attribute";
                    ss = ev.GetScopeOfExpression();
                }
            }
            if (ss != null && ss.si != null)
            {
                if (ss.IsDocumentationHidden)
                {
                    RestoreCurrentUsedAssemblies();
                    return null;
                }

                // в случае операции преобразования типа эта ветка срабатывает
                if (ss is ElementScope && string.IsNullOrEmpty(ss.si.description) && (ss as ElementScope).sc is TypeScope)
                {
                    ss.si.description = (ss as ElementScope).sc.Description;
                }
                else if (ss is ProcScope procScope)
                {
                    ss = procScope.GetHoverSignature().WithRefreshedDescription();
                }
                else
                {
                    // обновление описания
                    ss = ss.WithRefreshedDescription();
                }

                try
                {
                    if (!ss.si.has_doc)
                    {
                        if (ss is CompiledScope)
                            ss.AddDocumentation(AssemblyDocCache.GetDocumentation((ss as CompiledScope).ctn));
                        else if (ss is CompiledMethodScope)
                            ss.AddDocumentation(AssemblyDocCache.GetDocumentation((ss as CompiledMethodScope).mi));
                        else if (ss is CompiledPropertyScope)
                            ss.AddDocumentation(AssemblyDocCache.GetDocumentation((ss as CompiledPropertyScope).pi));
                        else if (ss is CompiledFieldScope)
                            ss.AddDocumentation(AssemblyDocCache.GetDocumentation((ss as CompiledFieldScope).fi));
                        else if (ss is CompiledEventScope)
                            ss.AddDocumentation(AssemblyDocCache.GetDocumentation((ss as CompiledEventScope).ei));
                        else if (ss is CompiledConstructorScope)
                            ss.AddDocumentation(AssemblyDocCache.GetDocumentation((ss as CompiledConstructorScope).mi));
                        else if (ss is NamespaceScope)
                            ss.AddDocumentation(AssemblyDocCache.GetDocumentationForNamespace((ss as NamespaceScope).name));
                        else if (ss is TypeScope)
                            ss.AddDocumentation(UnitDocCache.GetDocumentation(ss as TypeScope));
                        else if (ss is ProcScope)
                        {
                            ProcScope ps = ss as ProcScope;
                            if (ps.is_constructor && ps.is_static)
                                return null;
                            if (ps.original_function != null)
                                ps = ps.original_function;
                            if (ps is CompiledMethodScope)
                                ss.AddDocumentation(AssemblyDocCache.GetDocumentation((ps as CompiledMethodScope).mi));
                            else
                                ss.AddDocumentation(UnitDocCache.GetDocumentation(ps));
                        }
                        else if (ss is InterfaceUnitScope)
                            ss.AddDocumentation(UnitDocCache.GetDocumentation(ss as InterfaceUnitScope));
                    }
                }
                catch (Exception e)
                {
#if DEBUG
                    File.AppendAllText("log.txt", e.Message + Environment.NewLine + e.StackTrace + Environment.NewLine);
#endif
                }
                RestoreCurrentUsedAssemblies();
                string description = hoverReceiver != null && ss is ProcScope extension && extension.IsExtension && !extension.HasInferredSignature
                    ? extension.GetExtensionCompletionInfo(hoverReceiver, requireComplete: true).description
                    : ss.si.description;
                if (description != null)
                {
                    description = description.Replace("!#", "");
                }
                return description;
            }
            RestoreCurrentUsedAssemblies();
            return null;
        }

        /// <summary>
        /// Получить подсказку индекса
        /// </summary>
        public string[] GetIndex(expression expr, int line, int col)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired) return null;
                return GetIndexCore(expr, line, col);
            }
        }

        private string[] GetIndexCore(expression expr, int line, int col)
        {
            if (visitor.cur_scope == null) return null;
            SymScope si = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
            if (si == null)
            {
                si = visitor.FindScopeByLocation(line, col + 1);
                if (si == null)
                    return null;
            }
            ExpressionVisitor ev = new ExpressionVisitor(expr, si, visitor);
            si = ev.GetScopeOfExpression(false, true);
            if (si is ProcScope)
            {
                ProcScope ps = si as ProcScope;
                if (ps.is_constructor)
                    si = new ElementScope(ps.declaringType);
            }
            string[] description = CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetIndexerString(si);
            if (description != null)
                for (int i = 0; i < description.Length; i++)
                {
                    var arr = si.si.description.Split(new string[1] { "\r\n" }, StringSplitOptions.None);
                    if (arr.Length > 1 && !string.IsNullOrEmpty(arr[1]))
                    {
                        description[i] += si.si.description.Substring(si.si.description.IndexOf("\r\n"));
                    }

                }
            return description;
        }

        /// <summary>
        /// Получить подсказку параметров метода
        /// </summary>
        public string[] GetNameOfMethod(expression expr, string str, int line, int col, int num_param, ref int defIndex, int choose_param_num, out int param_count)
        {
            lock (CodeCompletionController.ModelSyncRoot)
            {
                if (IsRetired)
                {
                    param_count = default;
                    return null;
                }
                return GetNameOfMethodCore(expr, str, line, col, num_param, ref defIndex, choose_param_num, out param_count);
            }
        }

        private string[] GetNameOfMethodCore(expression expr, string str, int line, int col, int num_param, ref int defIndex, int choose_param_num, out int param_count)
        {
            param_count = 0;
            if (visitor.cur_scope == null) return null;
            if (col + 1 > str.Length)
                col -= str.Length;
            SymScope si = visitor.FindScopeByLocation(line + 1, col + 1);//stv.cur_scope;
            if (si == null)
            {
                si = visitor.FindScopeByLocation(line, col + 1);
                if (si == null)
                    return null;
            }
            SetCurrentUsedAssemblies();
            try
            {
                ExpressionVisitor ev = new ExpressionVisitor(expr, si, visitor);
                List<ProcScope> scopes = ev.GetOverloadScopes();
                if (scopes == null)
                    return null;

                List<ProcScope> proc_defs = new List<ProcScope>();
                foreach (ProcScope ps in scopes)
                {
                    if (ps == null)
                        continue;
                    if (ps.acc_mod == access_modifer.private_modifer && !ev.IsInOneModule(ev.entry_scope, ps.topScope))
                        continue;
                    if (ps.acc_mod == access_modifer.protected_modifer && !ev.CheckForBaseAccess(ev.entry_scope, ps.topScope))
                        continue;

                    ps.WithRefreshedDescription();
                    if (ps is CompiledMethodScope)
                        ps.AddDocumentation(AssemblyDocCache.GetDocumentation((ps as CompiledMethodScope).mi));
                    else if (ps is CompiledConstructorScope)
                        ps.AddDocumentation(AssemblyDocCache.GetDocumentation((ps as CompiledConstructorScope).mi));
                    else if (!ps.si.has_doc)
                        ps.AddDocumentation(UnitDocCache.GetDocumentation(ps));

                    if (!ps.si.not_include && !equal_params(ps, proc_defs))
                        proc_defs.Add(ps);
                }

                if (proc_defs.Count == 0)
                    return null;

                ProcScope[] overloads = proc_defs.OrderBy(GetSignatureParameterCount).ToArray();
                if (defIndex < 0 || defIndex >= overloads.Length)
                    defIndex = 0;
                if (num_param > 1 && !AcceptsSignatureArgument(overloads[defIndex], num_param))
                {
                    int next = Array.FindIndex(overloads, overload => AcceptsSignatureArgument(overload, num_param));
                    if (next >= 0)
                        defIndex = next;
                }
                param_count = GetSignatureParameterCount(overloads[defIndex]);
                return overloads.Select(overload => GetSignatureSummary(overload.si.description)).ToArray();
            }
            finally
            {
                RestoreCurrentUsedAssemblies();
            }
        }

        private static int GetSignatureParameterCount(ProcScope overload)
        {
            return Math.Max(0, overload.GetParametersCount() - (overload.IsExtension ? 1 : 0));
        }

        private static bool AcceptsSignatureArgument(ProcScope overload, int argumentNumber)
        {
            int parameterCount = GetSignatureParameterCount(overload);
            return parameterCount >= argumentNumber ||
                (parameterCount > 0 && overload.parameters != null &&
                 overload.parameters.Count > 0 &&
                 overload.parameters[overload.parameters.Count - 1].param_kind == parametr_kind.params_parametr);
        }

        private static string GetSignatureSummary(string description)
        {
            if (string.IsNullOrEmpty(description))
                return description;

            int parameters = description.IndexOf("<params>", StringComparison.Ordinal);
            int returns = description.IndexOf("<returns>", StringComparison.Ordinal);
            int end = parameters < 0 ? returns : returns < 0 ? parameters : Math.Min(parameters, returns);
            return end < 0 ? description : description.Substring(0, end).TrimEnd();
        }

        private bool equal_params(ProcScope ps, List<ProcScope> procs)
        {
            foreach (ProcScope proc in procs)
            {
                if ((ps.IsOverride || proc.IsOverride) && ps.IsParamsEquals(proc))
                    return true;
            }
            return false;
        }

        private HashSet<Assembly> tmp_cur_used_assemblies;

        //kazhdaja programma mozhet imet svoj spisok podkluchaemyh sborok, 
        //poetomu nado sohranat i vosstanavlivat tekushij kesh sborok
        private void SetCurrentUsedAssemblies()
        {
            tmp_cur_used_assemblies = PascalABCCompiler.NetHelper.NetHelper.cur_used_assemblies;
            PascalABCCompiler.NetHelper.NetHelper.cur_used_assemblies = cur_used_assemblies;
        }

        private void RestoreCurrentUsedAssemblies()
        {
            if (tmp_cur_used_assemblies != null)
                PascalABCCompiler.NetHelper.NetHelper.cur_used_assemblies = tmp_cur_used_assemblies;
        }

        ~DomConverter()
        {

        }
    }

}
