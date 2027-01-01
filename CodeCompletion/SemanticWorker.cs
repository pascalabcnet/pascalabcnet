using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Languages.Facade;
using PascalABCCompiler.Contracts.CodeCompletion;
using PascalABCCompiler.Contracts.Parsers;
using PascalABCCompiler.CoreUtils;

namespace CodeCompletion
{
    // One isolated compiler per host. The version check runs against the host's snapshot.
    // The compiler and DOM share mutable static type tables, even for "read-only" queries.
    public sealed class SemanticWorker : MarshalByRefObject
    {
#if PABCNET_MODERN
        private sealed class WorkerContext : System.Runtime.Loader.AssemblyLoadContext
        {
            protected override Assembly Load(AssemblyName name)
            {
                var path = Path.Combine(Path.GetDirectoryName(typeof(SemanticWorker).Assembly.Location), name.Name + ".dll");
                return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
            }
        }
#else
        public override object InitializeLifetimeService() => null;
#endif
        private delegate object[] Analyze(string file, string text, string iso, string[] directories, string[] sources, Func<bool> isCurrent, byte[] standardDom);

#if !PABCNET_MODERN
        // Keep the snapshot in the host AppDomain. Only the callback target crosses by reference.
        private sealed class VersionProbe : MarshalByRefObject
        {
            private readonly SemanticHoverSnapshot snapshot;
            internal VersionProbe(SemanticHoverSnapshot snapshot) { this.snapshot = snapshot; }
            public bool IsCurrent() => snapshot.IsCurrent();
            public override object InitializeLifetimeService() => null;
        }
#endif

        private sealed class Slot
        {
            internal Analyze Analyze;
            internal bool RestoredStandardDom;
            internal Func<string, string, int, char, object[]> Query;
            internal readonly object Gate = new object();
        }

        private static Slot Create()
        {
            var type = typeof(SemanticWorker);
#if PABCNET_MODERN
            var context = new WorkerContext();
            var isolated = context.LoadFromAssemblyPath(type.Assembly.Location).GetType(type.FullName, true);
            var instance = Activator.CreateInstance(isolated);
            var run = (Analyze)isolated.GetMethod(nameof(RunWithStandardDom)).CreateDelegate(typeof(Analyze), instance);
            var query = (Func<string, string, int, char, object[]>)isolated.GetMethod(nameof(Query))
                .CreateDelegate(typeof(Func<string, string, int, char, object[]>), instance);
            return new Slot
            {
                Analyze = (file, text, iso, dirs, sources, isCurrent, standardDom) =>
                {
                    using (context.EnterContextualReflection())
                        return run(file, text, iso, dirs, sources, isCurrent, standardDom);
                },
                Query = (file, text, offset, trigger) =>
                {
                    using (context.EnterContextualReflection())
                        return query(file, text, offset, trigger);
                }
            };
#else
            var domain = AppDomain.CreateDomain("IntelliSense.Semantics", null, AppDomain.CurrentDomain.SetupInformation);
            var worker = (SemanticWorker)domain.CreateInstanceFromAndUnwrap(type.Assembly.Location, type.FullName);
            return new Slot { Analyze = worker.RunWithStandardDom, Query = worker.Query };
#endif
        }

        private readonly CodeCompletionController controller = new CodeCompletionController();
        private DomConverter model;
        private string modelFile;

        // Only detached display data crosses the AppDomain / load-context boundary.
        public object[] Query(string file, string text, int offset, char trigger)
        {
            if (model == null || !string.Equals(file, modelFile, StringComparison.OrdinalIgnoreCase)) return null;
            var language = LanguageProvider.Instance.MainLanguage;
            string old = model.AnalysisSourceText;
            int mapped = trigger == '\0' ? HoverService.MapUnchangedLine(old, text, offset)
                : model.PreviousCompletionOffset(text, offset, trigger);
            if (mapped < 0) return null;
            int line = 0;
            for (int i = 0; i < mapped; i++)
                if (old[i] == '\n') line++;
            int column = mapped - (mapped == 0 ? 0 : old.LastIndexOf('\n', mapped - 1) + 1);
            if (trigger == '\0')
            {
                var description = HoverService.GetFallbackDescription(language, model, file, old, mapped, line, column);
                return description == null ? null : new object[] { description };
            }
            if (trigger == '(')
            {
                var help = SignatureHelpService.GetEditorSignatureHelp(language, model, file, text,
                    offset, line, column, trigger, 1, 1, prepared: true);
                return help?.Signatures?.Length > 0
                    ? new object[] { help.Signatures, help.DefaultIndex, help.CurrentParameter, help.ParameterCount } : null;
            }
            var context = new CompletionTriggerContext { DotPressed = true };
            var info = CompletionExpressionService.Analyze(offset, text.Substring(0, offset), line, column,
                language.LanguageIntellisenseSupport, context, KeywordKind.None);
            var parsed = CompletionExpressionService.Parse(language.Parser, file, info.ExpressionText, context);
            if (parsed.ShouldAbortCompletion || parsed.Expression == null) return null;
            var symbols = CompletionSymbolService.GetSymbols(model, line, column, context, language.CaseSensitive,
                info.ExpressionText, false, false, info.Pattern, parsed.Expression, info.Keyword, true, 0).Symbols;
            if (symbols == null || symbols.Length == 0) return null;
            AssemblyDocCache.CompleteDocumentation();
            UnitDocCache.CompleteDocumentation();
            return symbols.Where(s => s != null && !s.not_include).Select(s => (object)new object[]
                { s.name, s.aliasName, s.addit_name, s.description, (int)s.kind, (int)s.acc_mod }).ToArray();
        }

        private static readonly Lazy<Slot> first = new Lazy<Slot>(Create);
        private static readonly Lazy<Slot> second = new Lazy<Slot>(Create);
        private static Slot published;

        private static object[] TryQuery(string file, string text, int offset, char trigger)
        {
            var slot = Volatile.Read(ref published);
            if (slot == null || text == null || offset < 0 || offset > text.Length || !Monitor.TryEnter(slot.Gate))
                return null;
            try { return slot == Volatile.Read(ref published) ? slot.Query(SemanticHoverSnapshot.FullPath(file), text, offset, trigger) : null; }
            catch (Exception) { return null; }
            finally { Monitor.Exit(slot.Gate); }
        }

        public static string PreviousHover(string file, string text, int offset) =>
            TryQuery(file, text, offset, '\0')?[0] as string;

        public static SymInfo[] PreviousMembers(string file, string text, int offset)
        {
            return TryQuery(file, text, offset, '.')?.Cast<object[]>().Select(s =>
                new SymInfo((string)s[0], (SymbolKind)(int)s[4], (string)s[3])
                {
                    aliasName = (string)s[1], addit_name = (string)s[2],
                    acc_mod = (PascalABCCompiler.SyntaxTree.access_modifer)(int)s[5]
                }).ToArray();
        }

        public static SignatureHelpResult PreviousSignature(string file, string text, int offset)
        {
            var result = TryQuery(file, text, offset, '(');
            return result == null ? null : new SignatureHelpResult((string[])result[0],
                (int)result[1], (int)result[2], (int)result[3]);
        }

        internal static void Invalidate(string file)
        {
            if (file == null || string.Equals(file, publishedFile, StringComparison.OrdinalIgnoreCase))
                Volatile.Write(ref published, null);
        }

        private static string publishedFile;
        public object[] Run(string file, string text, string iso, string[] directories, string[] sources, Func<bool> isCurrent)
            => (object[])RunWithStandardDom(file, text, iso, directories, sources, isCurrent, null)[0];

        internal static bool PublishedFromStandardDom => Volatile.Read(ref published)?.RestoredStandardDom == true;

        public object[] RunWithStandardDom(string file, string text, string iso, string[] directories, string[] sources, Func<bool> isCurrent, byte[] standardDom)
        {
            Assembly.Load("PascalABCLanguageInfo").GetType("Languages.Pascal.PascalLanguageRegistration", true)
                .GetMethod("RegisterPascalLanguage").Invoke(null, null);
            CodeCompletionBootstrap.Initialize(iso);
            DomSyntaxTreeVisitor.use_semantic_for_intellisense = true;
#if PABCNET_MODERN
            controller.RestorePackagesAutomatically = false;
#endif
            var dirs = CodeCompletionController.StandartDirectories;
            dirs.Clear();
            for (int i = 0; i < directories.Length; i += 2) dirs[directories[i]] = directories[i+1];
            var open = new Dictionary<string, string>(Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            for (int i = 0; i < sources.Length; i += 2)
                if (sources[i+1] != null) open[Path.GetFullPath(sources[i])] = sources[i+1];
            var compiler = CodeCompletionController.comp;
            var provider = compiler.SourceFilesProvider;
            compiler.SourceFilesProvider = (path, operation) =>
            {
                if (open.TryGetValue(Path.GetFullPath(path), out var source))
                    switch (operation)
                    {
                        case SourceFileOperation.GetText: return source;
                        case SourceFileOperation.Exists: return true;
                        case SourceFileOperation.GetLastWriteTime: return DateTime.MaxValue;
                        case SourceFileOperation.FileEncoding: return System.Text.Encoding.UTF8;
                    }
                return provider(path, operation);
            };
            try
            {
                StandardDomPacket.Incoming = standardDom;
                StandardDomPacket.Restored = false;
                model = controller.CompileOpenDocument(file, text, false, isCurrent);
                modelFile = file;
                var snapshot = model.HoverSnapshot;
                var result = snapshot?.Index?.Export(snapshot) ?? new object[] { model.SemanticHoverDiagnosticStatus, snapshot?.DiagnosticDetail };
                return new object[] { result, StandardDomPacket.Restored };
            }
            finally { compiler.SourceFilesProvider = provider; StandardDomPacket.Incoming = null; }
        }

        private static readonly object queue = new object();
        private static Task tail = Task.CompletedTask;

        internal static Task Enqueue(Action action)
        {
            lock (queue)
                return tail = tail.ContinueWith(_ => action(), TaskScheduler.Default);
        }

        internal static Task Schedule(SemanticHoverSnapshot snapshot, string[] sources)
        {
            var dirs = CodeCompletionController.StandartDirectories.SelectMany(p => new[] {p.Key, p.Value}).ToArray();
            var iso = CodeCompletionController.currentLanguageISO;
            return Enqueue(() =>
                {
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        if (!snapshot.IsCurrent()) return;
#if PABCNET_MODERN
                        Func<bool> isCurrent = snapshot.IsCurrent;
#else
                        Func<bool> isCurrent = new VersionProbe(snapshot).IsCurrent;
#endif
                        var slot = first.IsValueCreated && Volatile.Read(ref published) == first.Value ? second.Value : first.Value;
                        lock (slot.Gate)
                        {
                            var response = slot.Analyze(snapshot.FileName, snapshot.Text, iso, dirs, sources, isCurrent, StandardDomPacket.Current);
                            var result = (object[])response[0];
                            slot.RestoredStandardDom = (bool)response[1];
                            if (result.Length == 2) snapshot.Report((string)result[0], (string)result[1]);
                            else snapshot.Import(result);
                            if (snapshot.Index != null)
                                snapshot.PublishIfCurrent(() =>
                                {
                                    publishedFile = snapshot.FileName;
                                    Volatile.Write(ref published, slot);
                                });
                        }
                    }
                    catch (Exception ex) { snapshot.ReportException("worker-error", ex); }
                    finally
                    {
                        snapshot.AnalysisFinished();
                        snapshot.Log(timer.ElapsedMilliseconds);
                    }
                });
        }
    }
}
