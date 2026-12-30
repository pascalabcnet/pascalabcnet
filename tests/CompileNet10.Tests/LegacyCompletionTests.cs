using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using CodeCompletion;
using ICSharpCode.TextEditor;
using ICSharpCode.TextEditor.Gui.CompletionWindow;
using ICSharpCode.TextEditor.Gui.InsightWindow;
using VisualPascalABC;

internal static partial class Program
{
    // Dedicated STA test. Only the editor's host form owns a native window.
    // Do not start the IDE, its compiler process or a persistent parser thread.
    private static void CheckLegacyCompletion()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Exception uiError = null;
        Application.ThreadException += (sender, args) => uiError = args.Exception;
        // The test executable normally lives under tests/.../bin, away from LibSource.
        string layout = Path.GetFullPath(Path.Combine("bin", "LibraryPaths.ini"));
        if (File.Exists(layout) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PABC_LIBRARY_PATHS_FILE")))
            Environment.SetEnvironmentVariable("PABC_LIBRARY_PATHS_FILE", layout);
        Languages.Pascal.PascalLanguageRegistration.RegisterPascalLanguage();
        CodeCompletionBootstrap.Initialize("en");
        DomSyntaxTreeVisitor.use_semantic_for_intellisense = true;
        var parser = WorkbenchServiceFactory.CodeCompletionParserController;
        var main = (Form1)FormatterServices.GetUninitializedObject(typeof(Form1));
        VisualPABCSingleton.MainForm = main;
        main.UserOptions = new UserOptions { HighlightOperatorBrackets = false };
        var compiler = (VisualEnvironmentCompiler)FormatterServices.GetUninitializedObject(typeof(VisualEnvironmentCompiler));
        var openDocuments = typeof(VisualEnvironmentCompiler).GetField("OpenDocuments", flags);
        openDocuments.SetValue(compiler, Activator.CreateInstance(openDocuments.FieldType));
        compiler.compilerLoaded = true;
        compiler.UserOptions = main.UserOptions;
        main.VisualEnvironmentCompiler = parser.visualEnvironmentCompiler = compiler;
        var parse = parser.GetType().GetMethod("ParseInThread", flags);
        var pending = (IDictionary)parser.GetType().GetField("completionRequests", flags).GetValue(parser);
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pas");
        try
        {
            using (var host = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-2500, -2500) })
            using (var editor = new TextEditorControl { Dock = DockStyle.Fill, FileName = file })
            {
                host.Controls.Add(editor);
                host.Show();
                var area = editor.ActiveTextAreaControl.TextArea;
                area.Focus();
                Application.DoEvents();
                Check(area.Focused, "legacy editor receives keyboard input");
                var handlerType = typeof(Form1).Assembly.GetType("VisualPascalABC.CodeCompletionKeyHandler", true);
                var handler = handlerType.GetMethod("Attach", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, new object[] { editor });
                var controller = new CodeCompletionController();
                parser.RegisterFileForParsing(file);
                editor.Document.DocumentChanged += (sender, args) => parser.SetAsChanged(file);

                void PumpUntil(Func<bool> done, string message)
                {
                    var timeout = Stopwatch.StartNew();
                    while (!done() && timeout.ElapsedMilliseconds < 5000 && uiError == null)
                    {
                        Application.DoEvents();
                        Thread.Sleep(10);
                    }
                    if (uiError != null) throw uiError;
                    Check(done(), message);
                }

                foreach (var scenario in new[] { "changed type", "dot", "signature", "move", "type" })
                {
                    bool dot = scenario != "signature";
                    bool provisional = scenario == "dot" || scenario == "signature";
                    var initial = controller.CompileEditorDocument(file, "begin\n  var x := 'abc';\n  x.Substring(0, 1);\nend.",
                        true, Array.Empty<string>());
                    var ready = (Task)typeof(DomConverter).GetField("SemanticReady", flags).GetValue(initial);
                    Check(ready.Wait(15000), "initial model is available");
                    if (!provisional) CodeCompletionController.InvalidateSemanticHover(file);
                    string prefix = dot ? "begin\n  var x := Arr(1,2);\n  x" : "begin\n  var x := 'abc';\n  x.Substring";
                    editor.Document.TextContent = prefix + ";\nend.";
                    area.Caret.Position = editor.Document.OffsetToPosition(prefix.Length);
                    var popup = handlerType.GetField(dot ? "codeCompletionWindow" : "insightWindow", flags);
                    var caret = handlerType.GetField("pendingCaret", flags);
                    using (var entered = new ManualResetEventSlim())
                    using (var release = new ManualResetEventSlim())
                    {
                        bool holdGate = scenario != "changed type";
                        var busy = holdGate ? Task.Run(() =>
                        {
                            lock (CodeCompletionController.ModelSyncRoot)
                            {
                                entered.Set();
                                release.Wait(5000);
                            }
                        }) : Task.CompletedTask;
                        Task analysis;
                        try
                        {
                            if (holdGate) Check(entered.Wait(2000), "background owns the DOM");
                            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                            area.SimulateKeyPress(dot ? '.' : '(');
                            Check((!holdGate || !busy.IsCompleted) && area.Caret.Offset == prefix.Length + 1 &&
                                (popup.GetValue(handler) != null) == provisional, "trigger inserted before new analysis");
                            File.WriteAllText(file, editor.Document.TextContent);
                            PumpUntil(() => pending.Contains(file), "completion bypasses the debounce");
                            analysis = Task.Run(() => parse.Invoke(parser, null));
                            PumpUntil(() => !pending.Contains(file), "parser accepts the request");
                            if (scenario == "move") area.Caret.Position = editor.Document.OffsetToPosition(0);
                            if (scenario == "type") area.SimulateKeyPress('a');
                            if (holdGate)
                                Check(!busy.IsCompleted && (popup.GetValue(handler) != null) == provisional,
                                    "editor remains responsive while the old popup is available");
                        }
                        finally { release.Set(); busy.Wait(); }
                        PumpUntil(() =>
                        {
                            if (analysis.IsCompleted && pending.Contains(file))
                                analysis = Task.Run(() => parse.Invoke(parser, null));
                            return analysis.IsCompleted && (int)caret.GetValue(handler) == -1;
                        }, "completion finishes after analysis");
                    }
                    var window = (Form)popup.GetValue(handler);
                    if (scenario == "move" || scenario == "type")
                    {
                        Check(window == null, "no stale popup after " + scenario);
                        continue;
                    }
                    Check(window != null && window.Visible, "popup opens after " + scenario);
                    if (dot)
                    {
                        var items = (ICompletionData[])window.GetType().GetField("completionData", flags).GetValue(window);
                        Check(items.Any(item => item.Text == "Sum") && !items.Any(item => item.Text == "Substring"),
                            "dot uses the updated array type");
                    }
                    else
                    {
                        var insight = (PABCNETInsightWindow)window;
                        Check(insight.InsightProviderStackLength == 1 &&
                            insight.GetInsightProvider().GetInsightData(0).Contains("Substring"), "one signature popup");
                    }
                    window.Close();
                    area.Focus();
                }
            }
        }
        finally
        {
            parser.CloseFile(file);
            if (File.Exists(file)) File.Delete(file);
        }
    }
}
