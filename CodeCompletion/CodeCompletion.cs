// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using PascalABCCompiler.SyntaxTree;
using PascalABCCompiler.Contracts.Parsers;
using PascalABCCompiler.Errors;
using System.IO;
using Languages.Facade;
using System.Linq;

namespace CodeCompletion
{
    public class CodeCompletionController
    {
        private static readonly LanguageProvider LanguageProvider = LanguageProvider.Instance;
#if PABCNET_MODERN
        private NuGetIntelliSenseReferences packageReferences;
        private WpfReferenceIndex wpfReferences;
        private IReadOnlyList<string> preparedReferencePaths;
        private HashSet<string> preparedSourceFiles;
        private bool isDependencyController;
        public bool RestorePackagesAutomatically { get; set; } = true;
        public bool PackageRestoreRequired { get; private set; }

        internal CodeCompletionController CreateDependencyController()
        {
            return new CodeCompletionController {
                preparedReferencePaths = preparedReferencePaths,
                wpfReferences = wpfReferences,
                preparedSourceFiles = preparedSourceFiles,
                isDependencyController = true
            };
        }

        internal IntellisensePCUReader CreatePcuReader()
        {
            return new IntellisensePCUReader { PreparedReferencePaths = preparedReferencePaths };
        }
        // A headless consumer can release DOMs that hold the old collectible context.
        public event Action BeforeIntelliSenseReferenceReload;

        private void ReferenceContextChanged()
        {
            InvalidateSemanticHover();
            BeforeIntelliSenseReferenceReload?.Invoke();
        }

        public void RefreshReferenceAssemblies()
        {
            PascalABCCompiler.NetHelper.NetHelper.RegisterIntelliSenseReferencePaths(
                Array.Empty<string>(), ReferenceContextChanged);
        }
#else
        internal CodeCompletionController CreateDependencyController() { return new CodeCompletionController(); }
        internal IntellisensePCUReader CreatePcuReader() { return new IntellisensePCUReader(); }
#endif

        public Dictionary<syntax_tree_node, string> docs = new Dictionary<syntax_tree_node, string>();
		// static bool parsers_loaded=false;

        static CodeCompletionController()
        {
            //ParsersController.Reload();
        }
		
        
        public CodeCompletionController()
        {
        	/*if (!parsers_loaded)
        	{
        		//ParsersController.Reload();
        		parsers_loaded = true;
        	}*/
        	//dconv = new DomConverter(this);
        }

        public static PascalABCCompiler.Compiler comp;// = new PascalABCCompiler.Compiler();
        public static Dictionary<string, string> StandartDirectories = new Dictionary<string, string>();
        public static Hashtable comp_modules = Hashtable.Synchronized(new Hashtable(StringComparer.OrdinalIgnoreCase));
        // public static Hashtable parsers = new Hashtable(StringComparer.OrdinalIgnoreCase);
        public static Dictionary<string, InterfaceUnitScope> pabcNamespaces = new Dictionary<string, InterfaceUnitScope>();
         	
        public static string currentLanguageISO;
		// public static PascalABCCompiler.Parsers.IParser currentParser;
		// static string cur_ext = ".pas";
        private static ILanguage currentLanguage;

        /// <summary>
        /// Запоминает язык текущего открытого файла.
        /// Если язык файла не поддерживается в системе, то ошибка не выбрасывается,
        /// текущему языку присваивается null.
        /// </summary>
		public static void SetLanguage(string fileName)
		{
            currentLanguage = LanguageProvider.SelectLanguageByExtensionSafe(fileName);
		}
		
        public void ResetNamespaces()
        {
            InvalidateSemanticHover();
            pabcNamespaces.Clear();
        }
		
		public static ILanguage CurrentLanguage
		{
			get
			{
                return currentLanguage;
			}
		}

        /// <summary>
        /// Поддерживается ли Intellisense для текущего языка
        /// </summary>
        public static bool IntellisenseAvailable()
        {
            return !LegacyAnalysisSuspended && CurrentLanguage != null && CurrentLanguage.LanguageIntellisenseSupport != null;
        }

        // Session policy, independent of persistent user preferences and language selection.
        public static volatile bool LegacyAnalysisSuspended;

        private static readonly Regex IncompleteLambdaArgument = new Regex(
            @"[(,]\s*(?<parameter>[\p{L}_][\p{L}\p{Nd}_]*)\s*->\s*\k<parameter>\.(?!\.)" +
            @"(?=\s*(?<suffix>[),;]|end[ \t]*[.;]|\z))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        
        private static readonly Regex PascalParentheses = new Regex(
            @"//[^\r\n]*|\{[^}]*\}|\(\*[\s\S]*?\*\)|'(?:''|[^'\r\n])*'|[()]",
            RegexOptions.CultureInvariant);

        // Recover an unfinished member call as part of normal document analysis.
        // The parser already knows how to complete the remaining Pascal blocks.
        private static IEnumerable<(int NameEnd, int Opening)> UnfinishedMemberCalls(string text)
        {
            var openings = new Stack<int>();
            foreach (Match token in PascalParentheses.Matches(text))
            {
                if (token.Value == "(")
                    openings.Push(token.Index);
                else if (token.Value == ")" && openings.Count > 0)
                    openings.Pop();
            }

            foreach (int opening in openings)
            {
                int end = opening;
                while (end > 0 && char.IsWhiteSpace(text[end - 1])) end--;
                int start = end;
                while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_')) start--;
                int dot = start - 1;
                while (dot >= 0 && char.IsWhiteSpace(text[dot])) dot--;
                if (start < end && dot >= 0 && text[dot] == '.')
                    yield return (end, opening);
            }
        }

        private static readonly object compilationLock = new object();

        // Shared by document analysis and consumers of the mutable DOM.
        public static object ModelSyncRoot => compilationLock;

        // Optional editor requests must not queue behind a background compilation.
        // Keep the entire query under the gate, including any use of mutable scopes.
        public static T TryEditorQuery<T>(Func<T> query)
        {
            if (!System.Threading.Monitor.TryEnter(compilationLock))
                return default(T);
            try { return query(); }
            finally { System.Threading.Monitor.Exit(compilationLock); }
        }

        public static bool TryExtendScopeOnEnter(string fileName, int line, int column)
        {
            return TryEditorQuery(() =>
            {
                var scope = (comp_modules[fileName] as DomConverter)?.FindScopeByLocation(line, column);
                scope?.IncreaseEndLine();
                return scope != null;
            });
        }

        private static bool standardEnvironmentReady;

        // Служебная программа не попадает в редактор и не подменяет модель открытого файла.
        public static bool WarmupStandardEnvironment() => WarmupStandardEnvironment(false);

        public static bool WarmupStandardEnvironment(bool prepareWhileSuspended)
        {
            lock (compilationLock)
            {
                if ((LegacyAnalysisSuspended && !prepareWhileSuspended) || comp == null) return false;
                var options = comp.CompilerOptions;
                var previous = options.SourceFileName;
                var path = Path.Combine(Path.GetTempPath(), "__pabc_warmup_" + Guid.NewGuid().ToString("N") + ".pas");
                var timer = SemanticHoverDiagnostics.Enabled ? System.Diagnostics.Stopwatch.StartNew() : null;
                try
                {
                    StandardDomPacket.Restored = false;
                    StandardDomPacket.Incoming = StandardDomPacket.Current ?? StandardDomFile.Load(path);
                    var document = new CodeCompletionController().CompileOpenDocument(path, "begin end.", publishModule: false);
                    if (document.is_compiled)
                    {
                        if (StandardDomPacket.Restored)
                            StandardDomPacket.Current = StandardDomPacket.Incoming;
                        else if (StandardDomPacket.Current == null)
                        {
                            StandardDomPacket.Capture(document);
                            StandardDomFile.Save(path, StandardDomPacket.Current);
                        }
                    }
                    return document.is_compiled;
                }
                catch (Exception error)
                {
                    SemanticHoverDiagnostics.Write(path, "warmup-error", error.Message, timer?.ElapsedMilliseconds ?? 0);
                    return false;
                }
                finally
                {
                    StandardDomPacket.Incoming = null;
                    options.SourceFileName = previous;
                    if (timer != null)
                        SemanticHoverDiagnostics.Write(path, "stage-warmup", null, timer.ElapsedMilliseconds);
                }
            }
        }

        public static void InvalidateSemanticHover(string fileName = null)
        {
            SemanticHoverSnapshot.Invalidate(fileName);
        }

        public DomConverter CompileOpenDocument(string fileName, string text, bool publishModule = true)
            => CompileOpenDocument(fileName, text, publishModule, null);

        internal DomConverter CompileOpenDocument(string fileName, string text, bool publishModule, Func<bool> isCurrent)
        {
            var snapshot = new SemanticHoverSnapshot(fileName, text, isCurrent);
            lock (compilationLock)
            {
                var document = CompileWithHoverSnapshot(fileName, text, publishModule, snapshot);
                if (!standardEnvironmentReady && LanguageProvider.SelectLanguageByExtensionSafe(fileName) == LanguageProvider.MainLanguage)
                {
                    // A file can already contain unfinished code when it is first opened.
                    // In that case load the standard modules without publishing a model for the file.
                    if (!document.is_compiled)
                    {
                        string warmupFile = Path.Combine(Path.GetDirectoryName(fileName) ?? "", "__pabc_intellisense_warmup.pas");
                        var compilerOptions = comp?.CompilerOptions;
                        string previousSource = compilerOptions?.SourceFileName;
                        try
                        {
                            var warmup = new CodeCompletionController();
                            standardEnvironmentReady = warmup.CompileCore(warmupFile, "begin end.", ParseMode.Normal, false,
                                standardEnvironmentOnly: true).is_compiled;
                        }
                        finally
                        {
                            if (compilerOptions != null)
                                compilerOptions.SourceFileName = previousSource;
                        }
                    }
                    else
                        standardEnvironmentReady = true;
                }
                return document;
            }
        }

        public DomConverter Compile(string FileName, string Text)
        {
            var snapshot = new SemanticHoverSnapshot(FileName, Text);
            lock (compilationLock)
                return CompileWithHoverSnapshot(FileName, Text, true, snapshot);
        }

        public DomConverter CompileEditorDocument(string fileName, string text, bool publishModule, string[] openSources)
        {
            var snapshot = new SemanticHoverSnapshot(fileName, text);
            bool scheduled = false;
            try
            {
                lock (compilationLock)
                {
                    var dom = CompileCore(fileName, text, ParseMode.Normal, publishModule,
                        deferSemanticCorrection: true, snapshot: snapshot);
                    if (dom.is_compiled && dom.HoverSnapshot != null)
                    {
                        dom.SemanticReady = SemanticWorker.Schedule(snapshot, openSources ?? Array.Empty<string>());
                        scheduled = true;
                    }
                    return dom;
                }
            }
            finally { if (!scheduled) snapshot.AnalysisFinished(); }
        }

        private DomConverter CompileWithHoverSnapshot(string fileName, string text, bool publishModule,
            SemanticHoverSnapshot snapshot)
        {
            var timer = SemanticHoverDiagnostics.Enabled ? System.Diagnostics.Stopwatch.StartNew() : null;
            try
            {
                var document = CompileCore(fileName, text, ParseMode.Normal, publishModule, snapshot: snapshot);
                document.SemanticHoverDiagnosticStatus = snapshot.DiagnosticStatus;
                return document;
            }
            catch (Exception error)
            {
                snapshot.ReportException("analysis-exception", error);
                throw;
            }
            finally
            {
                snapshot.AnalysisFinished();
                snapshot.Log(timer?.ElapsedMilliseconds ?? 0);
            }
        }

        public DomConverter CompileForDotCompletion(string fileName, string text, int receiverEnd, bool tryWholeFile)
        {
            if (receiverEnd <= 0 || receiverEnd > text.Length)
                return null;
            lock (compilationLock)
            {
                if (tryWholeFile)
                {
                    var full = CompileCore(fileName, text, ParseMode.Normal, false);
                    if (full.is_compiled)
                        return full;
                }
                return CompileCore(fileName, text.Substring(0, receiverEnd), ParseMode.CompletionPrefix, false);
            }
        }

        public DomConverter CompileCompletionPrefix(string fileName, string text, int expressionEnd)
        {
            return CompileCallPrefix(this, fileName, text, expressionEnd, deferSemanticCorrection: true);
        }

        public DomConverter CompileIncompleteEditorDocument(string fileName, string text, int trigger)
        {
            // Replace the unfinished statement with an empty one, preserving all
            // coordinates, including declarations below the caret.
            int start = trigger;
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_' || text[start - 1] == '.'))
                start--;
            var repaired = text.Remove(start, trigger - start + 1).Insert(start, ";" + new string(' ', trigger - start));
            lock (compilationLock)
                return CompileCore(fileName, repaired, ParseMode.Normal, false, deferSemanticCorrection: true);
        }

        // A desktop query must not start a compilation while holding the UI's DOM gate.
        public static DomConverter GetEditorCompletionModel(DomConverter model, string file, string text,
            int offset, char trigger, ref int line, ref int column, bool recoverFromPrefix = false)
        {
            if (model == null || text == null) return model;
            if (model.TryMapCompletionPosition(text, offset, trigger, ref line, ref column)) return model;
            return recoverFromPrefix ? model.controller.CompileCompletionPrefix(file, text, offset) : null;
        }

        private static DomConverter CompileCallPrefix(CodeCompletionController controller, string fileName, string text,
            int calleeEnd, bool deferSemanticCorrection)
        {
            if (calleeEnd <= 0 || calleeEnd > text.Length)
                return null;
            lock (compilationLock)
            {
                var recovered = controller.CompileCore(fileName, text.Substring(0, calleeEnd), ParseMode.CompletionPrefix,
                    false, deferSemanticCorrection: deferSemanticCorrection);
                return recovered.is_compiled ? recovered : null;
            }
        }

        internal static DomConverter CompileCallPrefix(DomConverter previous, string fileName, string text, int calleeEnd,
            bool deferSemanticCorrection = false)
        {
            var controller = previous == null ? new CodeCompletionController() : previous.controller;
#if PABCNET_MODERN
            if (controller.PackageRestoreRequired)
                return null;
#endif
            return CompileCallPrefix(controller, fileName, text, calleeEnd, deferSemanticCorrection);
        }

        public static bool ApplyDeferredSemanticCorrection(DomConverter converter)
        {
            lock (compilationLock)
                return converter.ApplyDeferredSemanticCorrection();
        }

        private DomConverter CompileCore(string FileName, string Text, ParseMode mode, bool publishModule,
            bool standardEnvironmentOnly = false, bool deferSemanticCorrection = false, SemanticHoverSnapshot snapshot = null)
        {
            var stageTimer = snapshot != null && SemanticHoverDiagnostics.Enabled ? System.Diagnostics.Stopwatch.StartNew() : null;
#if PABCNET_MODERN
            RefreshReferenceAssemblies();
#endif
            List<Error> ErrorsList = new List<Error>();
            List<CompilerWarning> Warnings = new List<CompilerWarning>();
            compilation_unit cu = null;

            SetLanguage(FileName);
            ILanguage currentLanguage = LanguageProvider.SelectLanguageByExtension(FileName);

            try
            {
                cu = currentLanguage.Parser.GetCompilationUnit(FileName, Text, ErrorsList, Warnings, mode, false);

                if (cu == null || ErrorsList.Count != 0 || currentLanguage != LanguageProvider.MainLanguage)
                {
                    if (currentLanguage != LanguageProvider.MainLanguage)
                        snapshot?.Report("unsupported-language");
                    else
                        snapshot?.ReportErrors("syntax-error", ErrorsList);
                    snapshot = null;
                }
                if (cu == null && mode == ParseMode.Normal && currentLanguage == LanguageProvider.MainLanguage)
                {
                    // Keep the member access inside the lambda so normal overload resolution
                    // can infer the parameter type even before the member name is typed.
                    bool incompleteAtEof = false;
                    string recoveryText = IncompleteLambdaArgument.Replace(Text, match =>
                    {
                        string suffix = match.Groups["suffix"].Value;
                        incompleteAtEof |= suffix.Length == 0;
                        string completedMember = match.Value + "pabcCompletionMember";
                        if (suffix == ")" || suffix == ",")
                            return completedMember;
                        if (suffix == ";")
                            return completedMember + ")";
                        return completedMember + ");";
                    });
                    if (recoveryText != Text)
                    {
                        ErrorsList.Clear();
                        Warnings.Clear();
                        cu = currentLanguage.Parser.GetCompilationUnit(FileName, recoveryText, ErrorsList, Warnings, ParseMode.Normal, false);
                        if (incompleteAtEof && (cu == null || ErrorsList.Count != 0))
                        {
                            cu = currentLanguage.Parser.GetCompilationUnit(FileName, recoveryText,
                                ErrorsList, Warnings, ParseMode.CompletionPrefix, false);
                            if (cu == null || ErrorsList.Count != 0)
                                cu = currentLanguage.Parser.GetCompilationUnit(FileName, recoveryText + "\nend.",
                                    ErrorsList, Warnings, ParseMode.Normal, false);
                        }
                    }
                }
                
                ErrorsList.Clear();

                if (currentLanguage.DocParser != null)
                    BuildDocs(Text, cu, currentLanguage.DocParser);

            }
            catch (Exception e)
            {
                snapshot?.ReportException("syntax-exception", e);
#if DEBUG
                File.AppendAllText("log.txt", e.Message + Environment.NewLine + e.StackTrace + Environment.NewLine);
#endif
            }
            
            TypeScope.instance_cache.Clear();

            // очистка кэша и данных от старых компиляций, чтобы при новой компиляции не появились ссылки на старые данные
            TypeTable.Clear();

            DomConverter dconv = new DomConverter(this) { PublishModule = publishModule };
            if (standardEnvironmentOnly)
                dconv.visitor.parse_only_interface = true;
            dconv.AnalysisSourceText = Text;
#if PABCNET_MODERN
            preparedReferencePaths = null;
            preparedSourceFiles = null;
#endif
            if (cu != null)
            {
#if PABCNET_MODERN
                if (!standardEnvironmentOnly && !PreparePackageReferences(cu, dconv))
                {
                    if (dconv.LastConversionError is Exception referenceError)
                        snapshot?.ReportException("reference-error", referenceError);
                    else
                        snapshot?.Report("reference-error");
                    return dconv;
                }
#endif
                PascalABCCompiler.NetHelper.NetHelper.reset();
                if (stageTimer != null)
                    SemanticHoverDiagnostics.Write(FileName, "stage-parse-references", null, stageTimer.ElapsedMilliseconds);
                
                if (snapshot != null)
                {
                    if (snapshot.FileName == null)
                        snapshot.Report("invalid-file-name");
                    else if (!dconv.visitor.CanApplySemanticCorrection)
                        snapshot.Report("semantic-analysis-disabled");
                    else
                        dconv.HoverSnapshot = snapshot;
                }
                dconv.ConvertToDom(cu, deferSemanticCorrection);
            }
            // Попытка поменять текст программы ниже сработает только для PascalABC.NET
            else if (mode == ParseMode.Normal && currentLanguage == LanguageProvider.MainLanguage)
            {

                ErrorsList.Clear();
                Warnings.Clear();
                try
                {
                    if (!Text.TrimEnd().EndsWith("end."))
                    {
                        cu = currentLanguage.Parser.GetCompilationUnit(FileName, Text, ErrorsList, Warnings, ParseMode.Special, false);
                    }

                    if ((cu == null || ErrorsList.Count != 0) && !standardEnvironmentOnly)
                    {
                        foreach (var call in UnfinishedMemberCalls(Text))
                        {
                            ErrorsList.Clear();
                            Warnings.Clear();
                            // An empty unfinished argument list can be replaced without
                            // shifting the coordinates of the rest of the document.
                            string recoveredText = Text.Remove(call.Opening, 1).Insert(call.Opening, ";");
                            var recovered = currentLanguage.Parser.GetCompilationUnit(FileName, recoveredText,
                                ErrorsList, Warnings, ParseMode.Normal, false);
                            if (recovered != null && ErrorsList.Count == 0)
                            {
                                cu = recovered;
                                break;
                            }

                            // For a program with unfinished arguments, the existing
                            // prefix parser can still recover everything up to the call.
                            var prefix = currentLanguage.Parser.GetCompilationUnit(FileName, Text.Substring(0, call.NameEnd),
                                ErrorsList, Warnings, ParseMode.CompletionPrefix, false);
                            if (!(prefix is program_module) || ErrorsList.Count != 0) continue;
                            cu = prefix;
                            break;
                        }
                    }

                    if (cu == null || ErrorsList.Count != 0)
                    {
                        var recovered = currentLanguage.Parser.GetCompilationUnit(FileName, Text,
                            ErrorsList, Warnings, ParseMode.CompletionPrefix, false);
                        if (recovered != null && ErrorsList.Count == 0)
                            cu = recovered;
                    }

                    ErrorsList.Clear();
                    Warnings.Clear();

                    if (currentLanguage.DocParser != null)
                        BuildDocs(Text, cu, currentLanguage.DocParser);

                }
                catch (Exception e)
                {
#if DEBUG
                    File.AppendAllText("log.txt", e.Message + Environment.NewLine + e.StackTrace + Environment.NewLine);
#endif
                }
                if (cu != null)
                {
#if PABCNET_MODERN
                    if (!PreparePackageReferences(cu, dconv))
                        return dconv;
#endif
                    PascalABCCompiler.NetHelper.NetHelper.reset();
                    dconv.ConvertToDom(cu, deferSemanticCorrection);
                }
            }
            if (docs != null) docs.Clear();
            //if (dconv.is_compiled) comp_modules[file_name]=dconv;
            return dconv;
            //ConvertToDom(cu);
        }

#if PABCNET_MODERN
        private bool PreparePackageReferences(compilation_unit cu, DomConverter converter)
        {
            try
            {
                if (preparedReferencePaths == null)
                {
                    if (packageReferences == null) packageReferences = new NuGetIntelliSenseReferences();
                    preparedReferencePaths = packageReferences.Resolve(cu,
                        ReferenceContextChanged, RestorePackagesAutomatically);
                    wpfReferences = packageReferences.WpfReferences;
                    PackageRestoreRequired = packageReferences.RestoreRequired;
                    preparedSourceFiles = new HashSet<string>(packageReferences.SourceFiles, StringComparer.OrdinalIgnoreCase);
                    // Reuse an unchanged module only in the same package graph.
                    // In particular, preserve the last successful model while a
                    // dependency has a temporary syntax error during editing.
                    foreach (string source in preparedSourceFiles)
                    {
                        if (comp_modules[source] is DomConverter cached &&
                            cached.AnalysisReferencePaths.SequenceEqual(preparedReferencePaths, StringComparer.OrdinalIgnoreCase) &&
                            cached.AnalysisSourceText == comp.GetSourceFileText(source)) continue;
                        comp_modules.Remove(source);
                    }
                    if (preparedSourceFiles.Any(p => p.EndsWith(".pcu", StringComparison.OrdinalIgnoreCase)))
                        IntellisensePCUReader.ReleaseReferenceGeneration();
                }
                converter.ReferencedSourceFiles = preparedSourceFiles.ToArray();
                converter.AnalysisReferencePaths = preparedReferencePaths;
                // Implicit standard modules must not retain a user's package graph.
                if (!preparedSourceFiles.Contains(Path.GetFullPath(cu.file_name))) return true;
                converter.WpfReferences = wpfReferences;
                var paths = preparedReferencePaths;
                if (paths.Count == 0)
                    return true;

                if (cu.compiler_directives == null)
                    cu.compiler_directives = new List<compiler_directive>();
                foreach (string path in paths)
                    cu.compiler_directives.Add(new compiler_directive(
                        new token_info("reference"), new token_info(path)));
                return true;
            }
            catch (Exception error)
            {
                if (packageReferences != null)
                    converter.ReferencedSourceFiles = packageReferences.SourceFiles.ToArray();
                converter.SetPreparationError(error is SyntaxError ? error : error as PascalABCCompiler.Errors.PackageRestoreFailed ??
                    new PascalABCCompiler.Errors.PackageRestoreFailed(error.Message, cu.file_name, null));
                return false;
            }
        }
#endif

        private void BuildDocs(string Text, compilation_unit cu, IDocParser docParser)
        {
            documentation_comment_list dt = docParser.BuildTree(Text);
            PascalABCCompiler.DocumentationConstructor docconst = new PascalABCCompiler.DocumentationConstructor();
            if (cu != null)
                docs = docconst.Construct(cu, dt);
        }
        
        public compilation_unit ParseOnlySyntaxTree(string FileName, string Text)
        {
            var currentLanguage = LanguageProvider.SelectLanguageByExtensionSafe(FileName);

            if (currentLanguage == null)
                return null;

            lock (compilationLock)
                return currentLanguage.Parser.GetCompilationUnit(FileName, Text, new List<Error>(), new List<CompilerWarning>(), ParseMode.Normal, false);
        }

        public DomConverter CompileAllIfNeed(string FileName, bool parse_only_interface=false)
        {
            lock (compilationLock)
                return CompileAllIfNeedCore(FileName, parse_only_interface);
        }

        public DomConverter CompileNavigationHeaders(string fileName)
        {
            lock (compilationLock)
                return CompileAllIfNeedCore(fileName, true, navigationHeaders: true);
        }

        private DomConverter CompileAllIfNeedCore(string FileName, bool parse_only_interface, bool navigationHeaders = false)
        {
#if PABCNET_MODERN
            if (!isDependencyController) { preparedReferencePaths = null; preparedSourceFiles = null; }
#endif
            string Text = comp.GetSourceFileText(FileName);
            List<Error> ErrorsList = new List<Error>();
            List<CompilerWarning> Warnings = new List<CompilerWarning>();
            compilation_unit cu = null;

            DomConverter dconv = new DomConverter(this) { PublishModule = !navigationHeaders };
            dconv.visitor.IncludeImplementationHeaders = navigationHeaders;
            dconv.AnalysisSourceText = Text;

            ILanguage currentLanguage = LanguageProvider.SelectLanguageByExtensionSafe(FileName);
            
            if (currentLanguage == null)
                return dconv;
            
            if (Text != null)
            {
                cu = currentLanguage.Parser.GetCompilationUnit(FileName, Text, ErrorsList, Warnings, ParseMode.Normal, true);
            }
            ErrorsList.Clear();
            Warnings.Clear();

            if (currentLanguage.DocParser != null)
                BuildDocs(Text, cu, currentLanguage.DocParser);
            
            dconv.visitor.parse_only_interface = parse_only_interface;
            if (CodeCompletionTools.XmlDoc.LookupLocalizedXmlDocForUnitWithSources(FileName, CodeCompletionController.currentLanguageISO) != null)
            {
                dconv.visitor.add_doc_from_text = false;
            }

            if (cu != null)
            {
#if PABCNET_MODERN
                if (!PreparePackageReferences(cu, dconv)) return dconv;
#endif
                dconv.ConvertToDom(cu);
            }
            // Попытка поменять текст программы ниже сработает только для PascalABC.NET
            else if (currentLanguage == LanguageProvider.MainLanguage)
            {
                ErrorsList.Clear();
                Warnings.Clear();

                if (comp_modules[FileName] == null)
                {
                    if (!Text.TrimEnd().EndsWith("end."))
                    {
                        cu = currentLanguage.Parser.GetCompilationUnit(FileName, Text, ErrorsList, Warnings, ParseMode.Special, true);
                    }

                    if (cu == null || ErrorsList.Count != 0)
                    {
                        var recovered = currentLanguage.Parser.GetCompilationUnit(FileName, Text,
                            ErrorsList, Warnings, ParseMode.CompletionPrefix, true);
                        if (recovered != null && ErrorsList.Count == 0)
                            cu = recovered;
                    }

                    ErrorsList.Clear();
                    Warnings.Clear();
                }

                if (currentLanguage.DocParser != null)
                    BuildDocs(Text, cu, currentLanguage.DocParser);

                if (CodeCompletionTools.XmlDoc.LookupLocalizedXmlDocForUnitWithSources(FileName, CodeCompletionController.currentLanguageISO) != null)
                {
                    dconv.visitor.add_doc_from_text = false;
                }

                if (cu != null)
                {
#if PABCNET_MODERN
                    if (!PreparePackageReferences(cu, dconv)) return dconv;
#endif
                    dconv.ConvertToDom(cu);
                }
            }
            if (dconv.is_compiled && !navigationHeaders) comp_modules[FileName] = dconv;
            if (docs != null) docs.Clear();
            //comp_modules[file_name] = dconv;
            // GC.Collect();
            return dconv;
        }
    }

    public class CodeCompletionNameHelper
    {
        public static readonly string system_unit_file_name = PascalABCCompiler.StringConstants.pascalSystemUnitName;
        public static string system_unit_file_full_name;
        private static CodeCompletionNameHelper helper;

        private CodeCompletionNameHelper()
        {
        }

        public KeywordKind GetKeywordKind(string name)
        {
            if (CodeCompletionController.IntellisenseAvailable())
            	return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.GetKeywordKind(name);
            return KeywordKind.None;
        }

        public bool IsKeyword(string name)
        {
            if (CodeCompletionController.IntellisenseAvailable())
            {
                return CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IsKeyword(name);
            }
            return false;
        }

        public IList<string> GetKeywords()
        {
            if (CodeCompletionController.IntellisenseAvailable())
                return CodeCompletionController.CurrentLanguage.LanguageInformation.KeywordsStorage.KeywordsForIntellisenseList;
            return new List<string>();
        }

        public IList<string> GetTypeKeywords()
        {
            if (CodeCompletionController.IntellisenseAvailable())
                return CodeCompletionController.CurrentLanguage.LanguageInformation.KeywordsStorage.TypeKeywords;
            return new List<string>();
        }

        const string LibSourceDirectoryIdent = "%LIBSOURCEDIRECTORY%";
        public static string FindSourceFileName(string unit_name, out int found_dir_ind, ILanguage currentUnitLanguage, params string[] ddirs)
        {
            // TODO: check error in older version
            List<string> Dirs = new List<string>();
            Dirs.AddRange(ddirs);
            if (CodeCompletionController.comp != null)
                Dirs.AddRange(CodeCompletionController.comp.GetCurrentSearchDirectories(currentUnitLanguage));
            // Надо как-то проверять, что мы не в инсталированной версии EVA
            if (CodeCompletionController.comp?.CompilerOptions.StandardLibrarySourceDirectory == null && MainLibSourceDirectoryExists())
                Dirs.AddRange(GetLibSourceDirectories(currentUnitLanguage));
            return CodeCompletionController.comp.FindSourceFileNameInDirs(unit_name, out found_dir_ind, currentUnitLanguage, Dirs.ToArray());
        }

        public static bool MainLibSourceDirectoryExists()
        {
            return CodeCompletionController.StandartDirectories.ContainsKey(LibSourceDirectoryIdent) 
                && Directory.Exists(CodeCompletionController.StandartDirectories[LibSourceDirectoryIdent]);
        }

        private static string[] GetLibSourceDirectories(ILanguage currentUnitLanguage)
        {
            return LanguageProvider.Instance.Languages
                                        .Where(lang => lang == currentUnitLanguage)
                                        .Concat(LanguageProvider.Instance.Languages.Where(lang => lang != currentUnitLanguage))
                                        .Select(lang => Path.Combine(CodeCompletionController.StandartDirectories[LibSourceDirectoryIdent],
                                                lang.Name.Replace(PascalABCCompiler.StringConstants.pascalLanguageName, ""))) // для PascalABC.NET прямо в LibSource, остальные во внутренних папках
                                        .Where(dir => Directory.Exists(dir))
                                        .ToArray();
        }

        public static CodeCompletionNameHelper Helper
        {
            get
            {
                if (helper == null) helper = new CodeCompletionNameHelper();
                return helper;
            }
        }
    }
    
    public class ParsersHelper
    {
    	string src;
    	static StringBuilder sb = new StringBuilder();
    	
    	public static string GetModifiedProgramm(string src)
    	{
    		sb.Remove(0,sb.Length);
    		if (!src.TrimEnd().EndsWith("end."))
    		{
    			sb.AppendLine(src);
    			sb.AppendLine();
    			sb.Append("end.");
    			return sb.ToString();
    		}
    		return null;
    	}
    }
}
