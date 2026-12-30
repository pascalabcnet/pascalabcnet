using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using PascalABCCompiler.CoreUtils;

namespace CodeCompletion
{
    // One isolated compiler per host. Only strings and primitive arrays cross the boundary.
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
        private delegate object[] Analyze(string file, string text, string iso, string[] directories, string[] sources);

        private static Analyze Create()
        {
            var type = typeof(SemanticWorker);
#if PABCNET_MODERN
            var context = new WorkerContext();
            var isolated = context.LoadFromAssemblyPath(type.Assembly.Location).GetType(type.FullName, true);
            var run = (Analyze)isolated.GetMethod(nameof(Run)).CreateDelegate(typeof(Analyze), Activator.CreateInstance(isolated));
            return (file, text, iso, dirs, sources) =>
            {
                using (context.EnterContextualReflection())
                    return run(file, text, iso, dirs, sources);
            };
#else
            var domain = AppDomain.CreateDomain("IntelliSense.Semantics", null, AppDomain.CurrentDomain.SetupInformation);
            var worker = (SemanticWorker)domain.CreateInstanceFromAndUnwrap(type.Assembly.Location, type.FullName);
            return worker.Run;
#endif
        }

        private readonly CodeCompletionController controller = new CodeCompletionController();
        public object[] Run(string file, string text, string iso, string[] directories, string[] sources)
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
                var model = controller.CompileOpenDocument(file, text, false);
                var snapshot = model.HoverSnapshot;
                return snapshot?.Index?.Export(snapshot) ?? new object[] { model.SemanticHoverDiagnosticStatus, snapshot?.DiagnosticDetail };
            }
            finally { compiler.SourceFilesProvider = provider; }
        }

        private static readonly Lazy<Analyze> analyze = new Lazy<Analyze>(Create);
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
                        var result = analyze.Value(snapshot.FileName, snapshot.Text, iso, dirs, sources);
                        if (result.Length == 2) snapshot.Report((string)result[0], (string)result[1]);
                        else snapshot.Import(result);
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
