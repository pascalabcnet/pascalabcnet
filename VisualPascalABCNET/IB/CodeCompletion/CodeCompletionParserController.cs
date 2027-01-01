// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PascalABCCompiler.CoreUtils;
using PascalABCCompiler.Contracts.CodeCompletion;

namespace VisualPascalABC
{
    public delegate void ParseInformationUpdatedDelegate(object obj, string fileName);

    public class CodeCompletionParserController : VisualPascalABCPlugins.ICodeCompletionService
    {
        public static ConcurrentDictionary<string, bool> filesToParse = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public VisualEnvironmentCompiler visualEnvironmentCompiler;
        private System.Threading.Thread th = null;
        private CodeCompletionProvider ccp;
        private readonly AutoResetEvent parseRequested = new AutoResetEvent(false);
        private const int AnalysisDebounceMilliseconds = 200;
        private static readonly object parseQueueGate = new object();
        private static readonly Dictionary<string, long> editDeadlines = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private sealed class CompletionRequest
        {
            internal string Text;
            internal int Offset;
            internal bool PrefixOnly;
            internal bool TryExisting;
            internal readonly TaskCompletionSource<CodeCompletion.DomConverter> Ready =
                new TaskCompletionSource<CodeCompletion.DomConverter>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private readonly Dictionary<string, CompletionRequest> completionRequests =
            new Dictionary<string, CompletionRequest>(StringComparer.OrdinalIgnoreCase);

        // The editor has already inserted the trigger. Wake the regular parser
        // immediately, preserving the usual debounce for ordinary edits.
        internal Task<CodeCompletion.DomConverter> RequestCompletion(string file, string text, int offset, bool prefixOnly, bool tryExisting = false)
        {
            lock (parseQueueGate)
            {
                if (CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended ||
                    string.IsNullOrEmpty(file) || !filesToParse.ContainsKey(file) || offset <= 0 || offset >= text.Length)
                    return Task.FromResult<CodeCompletion.DomConverter>(null);
                CancelCompletion(file);
                var request = new CompletionRequest { Text = text, Offset = offset, PrefixOnly = prefixOnly, TryExisting = tryExisting };
                completionRequests[file] = request;
                editDeadlines.Remove(file);
                filesToParse[file] = true;
                parseRequested.Set();
                return request.Ready.Task;
            }
        }

        private void CancelCompletion(string file)
        {
            if (!completionRequests.TryGetValue(file, out var request)) return;
            completionRequests.Remove(file);
            request.Ready.TrySetResult(null);
        }
        private readonly TaskCompletionSource<bool> initialPascalAnalysis =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        public event ParseInformationUpdatedDelegate ParseInformationUpdated;
        internal Task InitialPascalAnalysis { get { return initialPascalAnalysis.Task; } }

        public void StopParseThread()
        {
            try
            {
                if (th != null)
                {
                    th.Abort();
                    th.Join(); // Это обязательно. По большому счету вообще Abort надо заменить на современное завершение потоков
                }
            }
            catch
            {
            }
        }

        public CodeCompletionParserController()
        {
            this.th = new System.Threading.Thread(new System.Threading.ThreadStart(ParseInThread));
            ccp = new CodeCompletionProvider();
        }

        public ICodeCompletionDomConverter GetConverter(string fileName)
        {
            return CodeCompletion.CodeCompletionController.comp_modules[fileName] as ICodeCompletionDomConverter;
        }

        public static string CurrentTwoLetterISO
        {
            get
            {
                return CodeCompletion.CodeCompletionController.currentLanguageISO;
            }
            set
            {
                CodeCompletion.CodeCompletionController.currentLanguageISO = value;
            }
        }

        public void Init(bool waitForPlatform = false)
        {
            waitingForPlatform = waitForPlatform;
            //LanguageProvider.Instance.SourceFilesProvider = visualEnvironmentCompiler.SourceFilesProvider;
            CodeCompletion.CodeCompletionController.currentLanguageISO = PascalABCCompiler.StringResourcesLanguage.CurrentTwoLetterISO;
            // Поток разбора может стартовать раньше инициализации компилятора.
            parseRequested.Set();
        }

        public void RenameFile(string OldFileName, string NewFileName)
        {
            if (string.Compare(OldFileName, NewFileName, true) != 0)
            {
                lock (CodeCompletion.CodeCompletionController.ModelSyncRoot)
                {
                    var modules = CodeCompletion.CodeCompletionController.comp_modules;
                    if (modules.ContainsKey(OldFileName))
                    {
                        modules[NewFileName] = modules[OldFileName];
                        modules.Remove(OldFileName);
                    }
                    else
                        modules.Remove(NewFileName); // Do not retain a stale model for the destination.

                    // A file opened while legacy analysis is suspended (.NET 10),
                    // or disabled by the user, may never have entered this queue.
                    // Save As must still succeed and leave the new name ready for analysis.
                    lock (parseQueueGate)
                    {
                        CancelCompletion(OldFileName);
                        CancelCompletion(NewFileName);
                        if (!filesToParse.TryGetValue(OldFileName, out bool pending)) pending = true;
                        filesToParse[NewFileName] = pending;
                        filesToParse.TryRemove(OldFileName, out _);
                        editDeadlines.Remove(NewFileName);
                        if (pending && editDeadlines.TryGetValue(OldFileName, out long deadline))
                            editDeadlines[NewFileName] = deadline;
                        editDeadlines.Remove(OldFileName);
                    }
                }
                parseRequested.Set();
            }
        }

        public void RegisterFileForParsing(string FileName)
        {
            DotTiming("enqueue register " + Path.GetFileName(FileName));
            lock (parseQueueGate)
            {
                if (!filesToParse.ContainsKey(FileName))
                    editDeadlines.Remove(FileName);
                filesToParse[FileName] = true;
            }
            parseRequested.Set();
        }

        public void CloseFile(string FileName)
        {
            CodeCompletion.CodeCompletionController.InvalidateSemanticHover(FileName);
            lock (parseQueueGate)
            {
                CancelCompletion(FileName);
                filesToParse.TryRemove(FileName, out _);
                editDeadlines.Remove(FileName);
            }
            lock (CodeCompletion.CodeCompletionController.ModelSyncRoot)
                CodeCompletion.CodeCompletionController.comp_modules.Remove(FileName);
            parseRequested.Set();
        }

        public void SetAsChanged(string FileName)
        {
            if (FileName == null) return;
            DotTiming("enqueue edit " + Path.GetFileName(FileName));
            CodeCompletion.HoverService.DocumentEdited(FileName,
                CodeCompletion.CodeCompletionController.comp_modules[FileName] as CodeCompletion.DomConverter);
            lock (parseQueueGate)
            {
                if (!filesToParse.ContainsKey(FileName)) return;
                CancelCompletion(FileName);
                editDeadlines[FileName] = Stopwatch.GetTimestamp() +
                    Stopwatch.Frequency * AnalysisDebounceMilliseconds / 1000;
                filesToParse[FileName] = true;
            }
            parseRequested.Set();
        }

        public void SetAllInProjectChanged()
        {
            CodeCompletion.CodeCompletionController.InvalidateSemanticHover();
            try
            {
                foreach (string s in filesToParse.Keys.ToArray())
                {
                    if (ProjectFactory.Instance.CurrentProject.ContainsSourceFile(s))
                        filesToParse.TryUpdate(s, true, false);
                }
            }
            catch (Exception) { }
            parseRequested.Set();
        }

        public void InvalidateAllFiles()
        {
            DotTiming("enqueue invalidate all");
            foreach (string fileName in filesToParse.Keys)
                filesToParse.TryUpdate(fileName, true, false);
            parseRequested.Set();
        }

        private volatile bool waitingForPlatform;
        private volatile bool prewarm;
        private readonly TaskCompletionSource<bool> warmed =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        internal void PlatformSelected()
        {
            waitingForPlatform = false;
            parseRequested.Set();
        }

        internal Task WarmupFrameworkAsync()
        {
            prewarm = true;
            parseRequested.Set();
            return warmed.Task;
        }

        internal static void DotTiming(string stage)
        {
            try
            {
                var path = Environment.GetEnvironmentVariable("PABC_FRAMEWORK_TIMING");
                if (string.IsNullOrEmpty(path)) return;
                var time = Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
                lock (typeof(CodeCompletionParserController))
                    File.AppendAllText(path, $"{time:F1} {stage}{Environment.NewLine}");
            }
            catch (Exception) { }
        }

        public void ResumeForOpenDocuments(IEnumerable<string> fileNames)
        {
            foreach (string fileName in fileNames)
                if (!string.IsNullOrEmpty(fileName)) RegisterFileForParsing(fileName);
            InvalidateAllFiles();
        }

        /// <summary>
        /// Запуск потока с Intellisence
        /// </summary>
        public void SwitchOnIntellisence()
        {
            if (th != null && th.IsAlive)
                return;
            th = new System.Threading.Thread(InternalParsing);
            th.Priority = System.Threading.ThreadPriority.BelowNormal;
            th.IsBackground = true;
            th.Start();
        }

        public void StopParsing()
        {
            try
            {
                VisualPABCSingleton.MainForm.StopTimer();
            }
            catch
            {

            }
        }

        private void InternalParsing()
        {
            while (true)
            {
                ParseInThread();
                parseRequested.WaitOne(GetNextParseDelay());
            }
        }

        private int GetNextParseDelay()
        {
            if (waitingForPlatform || CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended)
                return Timeout.Infinite;

            lock (parseQueueGate)
            {
                long now = Stopwatch.GetTimestamp();
                long next = long.MaxValue;
                foreach (var file in filesToParse)
                {
                    if (!file.Value) continue;
                    if (!editDeadlines.TryGetValue(file.Key, out long deadline) || deadline <= now)
                        return 0;
                    next = Math.Min(next, deadline);
                }

                return next == long.MaxValue ? Timeout.Infinite :
                    (int)Math.Ceiling((next - now) * 1000.0 / Stopwatch.Frequency);
            }
        }

        private bool TryTakeFile(string fileName, long now, bool dependency = false)
        {
            lock (parseQueueGate)
            {
                if (dependency && completionRequests.ContainsKey(fileName))
                    return false;
                if (!filesToParse.TryGetValue(fileName, out bool pending) || (!pending && !dependency))
                    return false;
                if (editDeadlines.TryGetValue(fileName, out long deadline) && deadline > now)
                    return false;
                if (!filesToParse.TryUpdate(fileName, false, pending))
                    return false;
                editDeadlines.Remove(fileName);
                return true;
            }
        }

        private long mem_delta = 0;

        internal void ParseInThread()
        {
            bool suspended = CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended;
            if (waitingForPlatform || suspended && !prewarm) return;
            // Сбой прогрева не должен останавливать разбор открытых документов или всю IDE.
            try
            {
                if (CodeCompletion.CodeCompletionController.comp != null &&
                    visualEnvironmentCompiler?.UserOptions?.AllowCodeCompletion == true &&
                    !warmed.Task.IsCompleted)
                {
                    DotTiming(suspended ? "prewarm start" : "warmup start");
                    try
                    {
                        bool success = CodeCompletion.CodeCompletionController.WarmupStandardEnvironment(suspended);
                        warmed.TrySetResult(success);
                        DotTiming("warmup success=" + success);
                    }
                    finally { DotTiming("warmup end"); }
                }
            }
            catch (Exception error)
            {
                warmed.TrySetResult(false);
                System.Diagnostics.Trace.TraceError("IntelliSense warmup: {0}", error);
            }
            if (CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended) return;
            try
            {
                HashSet<string> recomp_files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool is_comp = false;
                string[] files;
                lock (parseQueueGate)
                    files = filesToParse.Keys.OrderByDescending(file => completionRequests.ContainsKey(file)).ToArray();
                foreach (string FileName in files)
                {
                    CompletionRequest request;
                    lock (parseQueueGate)
                    {
                        if (!TryTakeFile(FileName, Stopwatch.GetTimestamp())) continue;
                        completionRequests.TryGetValue(FileName, out request);
                        completionRequests.Remove(FileName);
                    }
                    is_comp = true;
                    if (AnalyzeFile(FileName, request))
                        recomp_files.Add(FileName);
                }
                if (recomp_files.Count > 0)
                {
                    foreach (string FileName in filesToParse.Keys.ToArray()) // копирование ключей обязательно, иначе будет InvalidOperationException EVA
                    {
                        CodeCompletion.DomConverter dc = CodeCompletion.CodeCompletionController.comp_modules[FileName] as CodeCompletion.DomConverter;

                        if (dc != null)
                        {
                            CodeCompletion.SymScope watchedUnitScope = dc.visitor.entry_scope;
                            if (watchedUnitScope != null)
                            {
                                var usedUnitsTransitive = watchedUnitScope.GetRealUsedUnitsTransitive();

                                for (int i = 0; i < usedUnitsTransitive.Length; i++)
                                {
                                    string usedUnitFileName = usedUnitsTransitive[i].file_name;

                                    // Если какая-то из зависимостей была перекомпилирована
                                    if (recomp_files.Contains(usedUnitFileName))
                                    {
                                        // Помечаем нужные модули для будущей перекомпиляции
                                        InvalidateDependentModules(usedUnitsTransitive, usedUnitFileName, filesToParse, FileName);

                                        // A pending editor change must also respect its debounce when a dependency changes.
                                        if (!TryTakeFile(FileName, Stopwatch.GetTimestamp(), dependency: true))
                                            continue;

                                        // Перекомпилируем текущий модуль
                                        is_comp = true;
                                        string text = visualEnvironmentCompiler.SourceFilesProvider(FileName, SourceFileOperation.GetText) as string;

                                        // Здесь третий параметр false, потому что старые данные компиляции еще могут пригодиться до новой перекомпиляции  EVA
                                        if (CompileWatchedFile(FileName, text, false))
                                        {
                                            // успешная компиляция
                                            recomp_files.Add(FileName);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                
                if (is_comp && mem_delta > 20000000 /*&& mem_delta > 10000000*/)
                //postavil delta dlja pamjati, posle kototoj delaetsja sborka musora
                {
                    mem_delta = 0;
                    GC.Collect();
                }
            }
            catch (Exception) { }

        }

        private readonly Dictionary<string, string> previousTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private bool AnalyzeFile(string file, CompletionRequest request)
        {
            try
            {
                string text = visualEnvironmentCompiler.SourceFilesProvider(file, SourceFileOperation.GetText) as string;
                if (string.IsNullOrEmpty(text)) text = "begin end.";
                bool matches = request != null && request.Text == text;
                if (request?.TryExisting == true)
                {
                    // Пока точка ждала в очереди, предыдущий разбор мог уже завершиться.
                    // Оставляем обычный разбор в очереди, но сначала даём редактору
                    // возможность показать подсказку по готовому DOM.
                    lock (parseQueueGate)
                    {
                        if (!CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended &&
                            filesToParse.TryUpdate(file, true, false))
                        {
                            editDeadlines[file] = Stopwatch.GetTimestamp() +
                                Stopwatch.Frequency * AnalysisDebounceMilliseconds / 1000;
                            parseRequested.Set();
                            if (matches)
                            {
                                DotTiming("existing DOM ready");
                                request.Ready.TrySetResult(CodeCompletion.CodeCompletionController.comp_modules[file] as CodeCompletion.DomConverter);
                            }
                        }
                    }
                    return false;
                }
                bool compiled = false;
                if (!matches || !request.PrefixOnly)
                {
                    if (Environment.GetEnvironmentVariable("PABC_FRAMEWORK_TIMING") != null)
                    {
                        // Сравниваем снимки редактора, не записывая исходный текст в журнал.
                        string comparison = previousTexts.TryGetValue(file, out var previous)
                            ? (previous == text ? "same" : "changed") : "first";
                        previousTexts[file] = text;
                        DotTiming("parse start " + Path.GetFileName(file) + " text=" + comparison);
                    }
                    try { compiled = CompileWatchedFile(file, text, true); }
                    finally { DotTiming("parse end " + Path.GetFileName(file) + " success=" + compiled); }
                }
                if (matches && !CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended &&
                    filesToParse.TryGetValue(file, out bool pending) && !pending)
                {
                    if (!compiled) DotTiming("prefix start");
                    var model = compiled
                        ? CodeCompletion.CodeCompletionController.comp_modules[file] as CodeCompletion.DomConverter
                        : new CodeCompletion.CodeCompletionController().CompileCompletionPrefix(file, text, request.Offset);
                    DotTiming("request ready full=" + compiled + " model=" + (model != null));
                    request.Ready.TrySetResult(model);
                }
                return compiled;
            }
            finally
            {
                request?.Ready.TrySetResult(null);
                if (request?.TryExisting != true && !CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended &&
                    string.Equals(Path.GetExtension(file), ".pas", StringComparison.OrdinalIgnoreCase))
                    initialPascalAnalysis.TrySetResult(true);
            }
        }

        // Only a successful full document analysis is published to the editor and its dependents.
        private bool CompileWatchedFile(string fileName, string fileText, bool clearOldScope)
        {
            if (CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended) return false;
            var sources = filesToParse.Keys.Where(path => !string.Equals(path, fileName, StringComparison.OrdinalIgnoreCase))
                .SelectMany(path => new[] { path, visualEnvironmentCompiler.SourceFilesProvider(path, SourceFileOperation.GetText) as string })
                .ToArray();
            CodeCompletion.DomConverter dc;
            lock (CodeCompletion.CodeCompletionController.ModelSyncRoot)
            {
                if (CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended) return false;
                var tmp = CodeCompletion.CodeCompletionController.comp_modules[fileName] as CodeCompletion.DomConverter;
                long cur_mem = Environment.WorkingSet;
                var controller = new CodeCompletion.CodeCompletionController();
                dc = controller.CompileEditorDocument(fileName, fileText, false, sources);
                if (CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended || !filesToParse.ContainsKey(fileName)) return false;
                mem_delta += Environment.WorkingSet - cur_mem;

                if (dc.is_compiled)
                {
                    if (clearOldScope && tmp != null && !ReferenceEquals(tmp, dc))
                        tmp.Retire();
                    CodeCompletion.CodeCompletionController.comp_modules[fileName] = dc;
                }
                else if (tmp == null)
                    CodeCompletion.CodeCompletionController.comp_modules[fileName] = dc;
            }

            // UI notification may use the DOM, so never invoke it while holding the gate.
            if (dc.is_compiled)
                ParseInformationUpdated?.Invoke(dc.visitor.entry_scope, fileName);
            return dc.is_compiled;
        }

        /// <summary>
        /// Помечает модули из candidateModulesToCheck и watchedFiles для будущей перекомпиляции, если они завивисимы от модуля с именем recompiledDependencyName
        /// </summary>
        private void InvalidateDependentModules(CodeCompletion.SymScope[] candidateModulesToCheck, string recompiledDependencyName, ConcurrentDictionary<string, bool> watchedFiles, string currentFileForRecompiling)
        {
            // Скоупы модулей, соответствующих watchedFiles
            var compiledWatchedScopes = watchedFiles.Where(watchedFile => watchedFile.Key != currentFileForRecompiling)
                                                    .Select(watchedFile => CodeCompletion.CodeCompletionController.comp_modules[watchedFile.Key])
                                                    .SelectMany(converter => converter is CodeCompletion.DomConverter dc ?
                                                                             new CodeCompletion.SymScope[] { dc.visitor.entry_scope, dc.visitor.impl_scope }
                                                                             : Enumerable.Empty<CodeCompletion.SymScope>())
                                                    .Where(sc => sc != null);

            var scopesToCheck = compiledWatchedScopes.Concat(candidateModulesToCheck).Distinct();

            foreach (var scope in scopesToCheck)
            {
                string scopeFileName = scope.file_name;

                if (scope is CodeCompletion.ImplementationUnitScope)
                    scopeFileName = ((CodeCompletion.SymScope)scope.TopScope).file_name;

                if (scopeFileName == recompiledDependencyName)
                    continue;

                var usedUnitsForUnit = scope.GetRealUsedUnitsTransitive();

                // Если в зависимостях скоупа есть recompiledDependency
                if (usedUnitsForUnit.FirstOrDefault(u => u.file_name == recompiledDependencyName) != null)
                {
                    var unitOldConverter = CodeCompletion.CodeCompletionController.comp_modules[scopeFileName];

                    if (unitOldConverter != null)
                    {
                        // Помечаем для перекомпиляции
                        if (watchedFiles.TryGetValue(scopeFileName, out bool pending))
                        {
                            if (!pending)
                                watchedFiles.TryUpdate(scopeFileName, true, false);
                        }
                        else
                        {
                            CodeCompletion.CodeCompletionController.comp_modules.Remove(scopeFileName);
                        }
                    }
                }
            }
        }

        public bool IsParsing()
        {
            return th != null && th.ThreadState == System.Threading.ThreadState.Running;
        }

        public void ParseAllFiles()
        {
            if (!CodeCompletion.CodeCompletionController.LegacyAnalysisSuspended && visualEnvironmentCompiler.UserOptions.AllowCodeCompletion)
            {
                SwitchOnIntellisence();
                parseRequested.Set();
            }
        }
    }
}
