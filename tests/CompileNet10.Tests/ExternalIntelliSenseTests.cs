using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;
using ICSharpCode.TextEditor;
using VisualPascalABC;
using VisualPascalABCPlugins;

internal static partial class Program
{
    private static ExternalIntelliSenseSession TestIntelliSenseUI(Form parent)
    {
        if (parent == null) parent = new Form();
        var session = new ExternalIntelliSenseSession(parent);
        parent.Disposed += (sender, e) => session.Dispose();
        testHintParents.Add(parent);
        return session;
    }
    private static readonly System.Collections.Generic.List<Form> testHintParents = new System.Collections.Generic.List<Form>();

    private static void CheckExternalCompletionKeys()
    {
        var singleton = typeof(VisualPABCSingleton).GetField("mainForm", BindingFlags.NonPublic | BindingFlags.Static);
        var previous = singleton.GetValue(null);
        var shell = (Form1)FormatterServices.GetUninitializedObject(typeof(Form1));
        shell.UserOptions = new UserOptions { ShowCompletionInfoByGroup = true, EnableSmartIntellisense = true };
        singleton.SetValue(null, shell);
        try
        {
            foreach (var key in new[] { Keys.Enter, Keys.Tab, Keys.Escape })
            using (var parent = new Form { ShowInTaskbar = false, Opacity = 0 })
            using (var document = new EditorDocument { FileName = System.IO.Path.GetFullPath("SessionCompletion.pas") })
            using (var session = new ExternalIntelliSenseSession(parent))
            {
                parent.Controls.Add(document.TextEditor);
                var area = document.TextEditor.ActiveTextAreaControl.TextArea;
                document.TextEditor.Document.TextContent = "s.Su";
                area.Caret.Position = document.TextEditor.Document.OffsetToPosition(4);
                int closed = 0;
                session.Closed += hint => { throw new InvalidOperationException("test subscriber failure"); };
                session.Closed += hint => { if (hint == IntelliSenseHint.Completion) closed++; };
                parent.Show(); area.Focus();
                session.ShowCompletion(document, new Net10CompletionProvider(CompletionResponse(), session, "Su"));
                Check(area.ExecuteDialogKey(key) && document.TextEditor.Document.TextContent ==
                    (key == Keys.Escape ? "s.Su" : "s.Substring") && closed == 1,
                    "session preserves native completion insertion/cancellation: " + key);
                session.Hide(IntelliSenseHint.Completion);
                Check(closed == 1 && !session.ProcessCompletionKey('x'), "closed completion leaves the next editor key unhandled");
            }

            using (var parent = new Form { ShowInTaskbar = false, Opacity = 0 })
            using (var document = new EditorDocument { FileName = System.IO.Path.GetFullPath("RangeCompletion.pas") })
            using (var session = new ExternalIntelliSenseSession(parent))
            {
                var events = new WorkbenchDocumentEventSource(() => new List<ICodeFileDocument> { document });
                var client = new FakeLanguageClient();
                using (var sync = new Net10LanguageDocuments(events, () => client, text => { }))
                using (var completion = new Net10Completion(parent, events, sync, () => true, session))
                {
                    parent.Controls.Add(document.TextEditor);
                    var editor = document.TextEditor;
                    var area = editor.ActiveTextAreaControl.TextArea;
                    const string source = "if s[i] in 'a'.";
                    editor.Document.TextContent = source;
                    area.Caret.Position = editor.Document.OffsetToPosition(source.Length);
                    int closed = 0;
                    session.Closed += hint => { if (hint == IntelliSenseHint.Completion) closed++; };
                    parent.Show();
                    area.Focus();
                    completion.SetActive(true);
                    var items = new[] { new Dictionary<string, object> { ["label"] = "CompareTo", ["kind"] = 2 } };
                    session.ShowCompletion(document, new Net10CompletionProvider(items, session, ""));
                    area.SimulateKeyPress('.');
                    Check(editor.Document.TextContent == source + "." && closed == 1,
                        "second dot types a range and closes completion without inserting CompareTo");

                    sync.SetActive(true);
                    sync.WhenIdleAsync().GetAwaiter().GetResult();
                    client.Completion = (parameters, token) => System.Threading.Tasks.Task.FromResult<object>(CompletionResponse());
                    editor.Document.TextContent = "s.";
                    area.Caret.Position = editor.Document.OffsetToPosition(2);
                    session.ShowCompletion(document, new Net10CompletionProvider(CompletionResponse(), session, ""));
                    area.ExecuteDialogKey(Keys.Escape);
                    bool reopened = false;
                    completion.Opening += () => reopened = true;
                    Check(area.ExecuteDialogKey(Keys.Control | Keys.Space), "Ctrl+Space consumes the key after a dot");
                    var timeout = System.Diagnostics.Stopwatch.StartNew();
                    while (!reopened && timeout.ElapsedMilliseconds < 5000)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(1);
                    }
                    Check(reopened && editor.Document.TextContent == "s." && area.Focused,
                        "Ctrl+Space reopens the member list without editing the document");
                    reopened = false;
                    int closedBeforeReady = closed;
                    const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                    var windowField = typeof(ExternalIntelliSenseSession).GetField("completion", fields);
                    var window = windowField.GetValue(session);
                    var dataField = window.GetType().GetField("completionData", fields);
                    var original = dataField.GetValue(window);
                    session.RefreshCompletion(document, new Net10CompletionProvider(CompletionResponse(), session, ""), false);
                    Check(ReferenceEquals(original, dataField.GetValue(window)), "identical items keep the original list");
                    client.Completion = (parameters, token) => System.Threading.Tasks.Task.FromResult<object>(
                        new object[] { new Dictionary<string, object> { ["label"] = "Substring", ["insertText"] = "NewSubstring", ["kind"] = 2 } });
                    client.Ready(new Uri(document.FileName).AbsoluteUri, 2);
                    timeout.Restart();
                    while (ReferenceEquals(original, dataField.GetValue(window)) && timeout.ElapsedMilliseconds < 3000)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(1);
                    }
                    Check(!ReferenceEquals(original, dataField.GetValue(window)) && ReferenceEquals(window, windowField.GetValue(session)) &&
                        !reopened && closed == closedBeforeReady && area.Focused, "the ready model updates the existing window");
                    area.SimulateKeyPress('S');
                    area.SimulateKeyPress('u');
                    area.ExecuteDialogKey(Keys.Enter);
                    Check(editor.Document.TextContent == "s.NewSubstring", "the updated list inserts the new text once");
                    editor.Document.TextContent = "s.";
                    area.Caret.Position = editor.Document.OffsetToPosition(2);
                    client.Completion = (parameters, token) => System.Threading.Tasks.Task.FromResult<object>(null);
                    reopened = false;
                    area.ExecuteDialogKey(Keys.Control | Keys.Space);
                    var waiting = typeof(Net10Completion).GetField("waitingForModel", BindingFlags.NonPublic | BindingFlags.Instance);
                    timeout.Restart();
                    while (waiting.GetValue(completion) == null && timeout.ElapsedMilliseconds < 3000)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(1);
                    }
                    Check(!reopened && waiting.GetValue(completion) != null, "empty completion waits for the new model");
                    client.Completion = (parameters, token) => System.Threading.Tasks.Task.FromResult<object>(CompletionResponse());
                    client.Ready(new Uri(document.FileName).AbsoluteUri, 2);
                    Application.DoEvents();
                    Check(!reopened, "a late notification cannot reopen the member list");
                    client.Ready(new Uri(document.FileName).AbsoluteUri, 3);
                    timeout.Restart();
                    while (!reopened && timeout.ElapsedMilliseconds < 3000)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(1);
                    }
                    Check(reopened, "the current model supplies the missing member list");
                    area.ExecuteDialogKey(Keys.Escape);
                    client.Completion = (parameters, token) => System.Threading.Tasks.Task.FromResult<object>(
                        new Dictionary<string, object> { ["items"] = new object[] {
                            new Dictionary<string, object> { ["label"] = "Sleep", ["kind"] = 3 },
                            new Dictionary<string, object> { ["label"] = "SleepMore", ["kind"] = 3 }
                        } });
                    editor.Document.TextContent = "Sle";
                    area.Caret.Position = editor.Document.OffsetToPosition(3);
                    reopened = false;
                    Check(area.ExecuteDialogKey(Keys.Control | Keys.Space), "Ctrl+Space handles an ordinary prefix");
                    timeout.Restart();
                    while (!reopened && timeout.ElapsedMilliseconds < 5000)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(1);
                    }
                    Check(reopened, "Ctrl+Space opens completion for Sle");
                    var popup = windowField.GetValue(session);
                    var beforeEnter = editor.Document.TextContent;
                    int caretBeforeEnter = area.Caret.Offset;
                    bool handled = area.ExecuteDialogKey(Keys.Enter);
                    Check(editor.Document.TextContent == "Sleep", "completion replaces Sle exactly once" +
                        $"; before=[{beforeEnter}], caret={caretBeforeEnter}, popup={popup != null}, " +
                        $"handled={handled}, after=[{editor.Document.TextContent}], caret={area.Caret.Offset}");
                    sync.SetActive(false);
                }
            }
        }
        finally { singleton.SetValue(null, previous); }
    }

    private static void CheckExternalIntelliSenseOwnership()
    {
        using (var parent = new Form { ShowInTaskbar = false, Opacity = 0 })
        using (var document = new EditorDocument { FileName = System.IO.Path.GetFullPath("OwnedHints.pas") })
        using (var old = new ExternalIntelliSenseSession(parent))
        using (var current = new ExternalIntelliSenseSession(parent))
        {
            parent.Controls.Add(document.TextEditor);
            document.TextEditor.Document.TextContent = "begin end.";
            var area = document.TextEditor.ActiveTextAreaControl.TextArea;
            var field = typeof(TooltipServiceManager).GetField("dvw", BindingFlags.Static | BindingFlags.NonPublic);
            var position = new TextLocation(1, 0);
            old.ShowHover(document, position, Point.Empty, "old description");
            current.ShowHover(document, position, Point.Empty, "new description");
            old.Hide(IntelliSenseHint.Hover);
            var popup = (ICSharpCode.TextEditor.Gui.CompletionWindow.DeclarationViewWindow)field.GetValue(null);
            Check(popup.Description == "new description", "an old session cannot hide another session's hover");
            old.Dispose(); old.Dispose();
            old.ShowHover(document, position, Point.Empty, "late reply");
            Check(popup.Description == "new description" && !old.ProcessCompletionKey('\n'),
                "disposed session ignores late replies and consumes no editor keys");
            TooltipServiceManager.ShowExternalHint(area, Point.Empty, position, "legacy description");
            current.Dispose();
            Check(popup.Description == "legacy description", "disposing modern hints cannot hide a later legacy tooltip");
            TooltipServiceManager.hideToolTip();
            // Shared providers reference only the common contract/editor, not the old EXE interface.
            Check(typeof(Net10SignatureProvider).GetInterface(typeof(IExternalParameterInfo).FullName) != null &&
                typeof(Net10SignatureProvider).GetInterface("ICSharpCode.TextEditor.Gui.InsightWindow.IExternalInsightDataProvider") == null,
                "external signature provider uses only the shared parameter contract");
        }
    }
}
