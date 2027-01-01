// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Threading;

using ICSharpCode.TextEditor;
using ICSharpCode.TextEditor.Gui;
using ICSharpCode.TextEditor.Document;
using ICSharpCode.TextEditor.Gui.CompletionWindow;
using ICSharpCode.TextEditor.Gui.InsightWindow;
using PascalABCCompiler.Contracts.Parsers;

namespace VisualPascalABC
{

    class CodeCompletionKeyHandler
    {
        public TextEditorControl editor;
        public PABCNETCodeCompletionWindow codeCompletionWindow;
        public PABCNETInsightWindow insightWindow;
        public CodeCompletionProvider completionDataProvider;
        private int completionTicket;
        private int pendingCaret = -1;

        private static Hashtable ht = new Hashtable();

        private CodeCompletionKeyHandler(TextEditorControl editor)
        {
            this.editor = editor;
        }

        public static CodeCompletionKeyHandler Attach(TextEditorControl editor)
        {
            CodeCompletionKeyHandler h = new CodeCompletionKeyHandler(editor);
            ht[editor] = h;
            editor.ActiveTextAreaControl.TextArea.KeyEventHandler += h.TextAreaKeyEventHandler;
            editor.ActiveTextAreaControl.TextArea.Caret.PositionChanged += h.CaretPositionChangedEventHandler;
            //editor.ActiveTextAreaControl.TextArea.KeyDown += new System.Windows.Forms.KeyEventHandler(TextArea_KeyDown);
            //editor.ActiveTextAreaControl.KeyDown += h.TextControlEventHandler;
            // When the editor is disposed, close the code completion window
            editor.Disposed += h.OnCodeCompletionWindowClosed;
            return h;
        }

        public static void Detach(TextEditorControl editor)
        {
            if (ht.ContainsKey(editor))
                ht.Remove(editor);
        }

        void CaretPositionChangedEventHandler(object sender, EventArgs e)
        {
            if (pendingCaret >= 0 && editor.ActiveTextAreaControl.TextArea.Caret.Offset != pendingCaret)
            {
                completionTicket++;
                pendingCaret = -1;
            }
            if (!VisualPABCSingleton.MainForm.UserOptions.HighlightOperatorBrackets || WorkbenchServiceFactory.DebuggerManager.IsRunning)
                return;
            CodeCompletionHighlighter.Highlight(editor.ActiveTextAreaControl.TextArea);
        }

        /// <summary>
        /// Return true to handle the keypress, return false to let the text area handle the keypress
        /// </summary>
        bool TextAreaKeyEventHandler(char key)
        {
            completionTicket++;
            pendingCaret = -1;
            if (CodeCompletionAllNamesAction.PackageDirectiveAtCaret?.Invoke(editor.ActiveTextAreaControl.TextArea) == true)
            {
                var automaticWindow = codeCompletionWindow;
                automaticWindow?.Close();
                var oldWindow = CodeCompletionShiftSpaceActions.comp_windows[editor.ActiveTextAreaControl.TextArea] as PABCNETCodeCompletionWindow;
                if (oldWindow != automaticWindow)
                    oldWindow?.Close();
                return false;
            }
            if (!WorkbenchServiceFactory.Workbench.UserOptions.AllowCodeCompletion || !VisualPABCSingleton.MainForm.VisualEnvironmentCompiler.compilerLoaded)
                return false;
            if (!CodeCompletion.CodeCompletionController.IntellisenseAvailable()) return false;
            if (codeCompletionWindow != null)
            {
                // If completion window is open and wants to handle the key, don't let the text area
                // handle it
                if (codeCompletionWindow.ProcessKeyEvent(key))
                    return true;
            }
            else
            {
                PABCNETCodeCompletionWindow ccw = CodeCompletionShiftSpaceActions.comp_windows[editor.ActiveTextAreaControl.TextArea] as PABCNETCodeCompletionWindow;

                if (ccw != null && CodeCompletionShiftSpaceActions.is_begin)
                {
                    CodeCompletionShiftSpaceActions.is_begin = false;
                    if (key != ' ')
                        ccw.ProcessKeyEvent(key);
                    else
                    {
                        ccw.ProcessKeyEvent('_');
                        ccw.Close();
                    }
                        
                }
                else if (ccw != null && ccw.ProcessKeyEvent(key))
                    return true;
            }
            if (key == '.')
            {
                var selection = editor.ActiveTextAreaControl.SelectionManager;
                if (!string.IsNullOrEmpty(selection.SelectedText))
                {
                    editor.ActiveTextAreaControl.Caret.Position = selection.SelectionCollection[0].StartPosition;
                    selection.RemoveSelectedText();
                }
                    
                if (WorkbenchServiceFactory.Workbench.UserOptions.CodeCompletionDot)
                {
                    CodeCompletionParserController.DotTiming("dot key");
                    if (!ShowDot(null) || completionDataProvider.Provisional) RetryAfterDom(key);
                }
            }
            else if (key == '(' || key == '[' || key == ',')
            {
                if (VisualPABCSingleton.MainForm.UserOptions.CodeCompletionParams)
                {
                    var initialAnalysis = WorkbenchServiceFactory.CodeCompletionParserController.InitialPascalAnalysis;
                    if (key == '(' && !initialAnalysis.IsCompleted &&
                        string.Equals(System.IO.Path.GetExtension(editor.FileName), ".pas", StringComparison.OrdinalIgnoreCase))
                        RetryAfterDom(key);
                    else if (!ShowInsight(key) && key == '(')
                        RetryAfterDom(key);
                }
            }
            else if (key == ' ')
            {
                if (VisualPABCSingleton.MainForm.UserOptions.CodeCompletionDot)
                {
                    KeywordKind keyw = KeywordChecker.TestForKeyword(editor.Document.TextContent, editor.ActiveTextAreaControl.TextArea.Caret.Offset - 1);
                    if (keyw == KeywordKind.New || keyw == KeywordKind.Uses)
                    {
                        completionDataProvider = new CodeCompletionProvider();
                        codeCompletionWindow = PABCNETCodeCompletionWindow.ShowCompletionWindow(
                            VisualPABCSingleton.MainForm,					// The parent window for the completion window
                            editor, 					// The text editor to show the window for
                            editor.FileName,		// Filename - will be passed back to the provider
                            completionDataProvider,		// Provider to get the list of possible completions
                            ' ',							// Key pressed - will be passed to the provider
                            true,
                            false,
                            keyw
                        );
                        CodeCompletionShiftSpaceActions.comp_windows[editor.ActiveTextAreaControl.TextArea] = codeCompletionWindow;
                        if (codeCompletionWindow != null)
                            codeCompletionWindow.Closed += new EventHandler(OnCodeCompletionWindowClosed);
                        //return true;
                    }
                }
            }
            else if (key == '\n')
            {
                if (VisualPABCSingleton.MainForm.UserOptions.AllowCodeCompletion)
                {
                    try
                    {
                        var caret = editor.ActiveTextAreaControl.TextArea.Caret;
                        CodeCompletion.CodeCompletionController.TryExtendScopeOnEnter(editor.FileName, caret.Line + 1, caret.Column + 1);
                    }
                    catch
                    {

                    }
                }
            }
            else if (codeCompletionWindow == null && VisualPABCSingleton.MainForm.UserOptions.EnableSmartIntellisense && (char.IsLetter(key) || key == '_'))
            {
                if (VisualPABCSingleton.MainForm.UserOptions.CodeCompletionDot)
                {
                    KeywordKind keyw = KeywordChecker.TestForKeyword(editor.Document.TextContent, editor.ActiveTextAreaControl.TextArea.Caret.Offset - 1);
                    if (CodeCompletion.CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IsDefinitionIdentifierAfterKeyword(keyw))
                        return false;

                    // если не первый символ выражения (предыдущий тоже буква или "_"), то не открываем новое окно
                    if (editor.ActiveTextAreaControl.TextArea.Caret.Offset > 0 && (char.IsLetterOrDigit(editor.Document.TextContent[editor.ActiveTextAreaControl.TextArea.Caret.Offset - 1]) || editor.Document.TextContent[editor.ActiveTextAreaControl.TextArea.Caret.Offset - 1] == '_'))
                        return false;
                    
                    completionDataProvider = new CodeCompletionProvider();
                    codeCompletionWindow = PABCNETCodeCompletionWindow.ShowCompletionWindowWithFirstChar(
                        VisualPABCSingleton.MainForm,					// The parent window for the completion window
                        editor, 					// The text editor to show the window for
                        editor.FileName,		// Filename - will be passed back to the provider
                        completionDataProvider,		// Provider to get the list of possible completions
                        key,						// Key pressed - will be passed to the provider
                        keyw
                    );
                    CodeCompletionShiftSpaceActions.comp_windows[editor.ActiveTextAreaControl.TextArea] = codeCompletionWindow;
                    if (codeCompletionWindow != null)
                        codeCompletionWindow.Closed += new EventHandler(OnCodeCompletionWindowClosed);

                }
            }
            /*else if (codeCompletionWindow == null && key == '\n')
            {
            	if (mainForm.UserOptions.AllowCodeFormatting)
                {
            		string bracket = CodeCompletion.CodeCompletionController.currentParser.LanguageInformation.GetBodyStartBracket();
            		string end_bracket = CodeCompletion.CodeCompletionController.currentParser.LanguageInformation.GetBodyEndBracket();
            		if (bracket != null)
            		{
            			int i = editor.ActiveTextAreaControl.TextArea.Caret.Offset-1;
            			int j = bracket.Length-1;
            			bool eq=true;
            			while (i >= 0 && j >= 0)
            			{
            				if (editor.Document.TextContent[i] != bracket[j])
            				{
            					eq = false;
            					break;
            				}
            				i--; j--;
            			}
            			if (eq && j<0)
            			{
            				TextArea textArea = editor.ActiveTextAreaControl.TextArea;
            				int col = textArea.Caret.Column-bracket.Length;
							textArea.InsertString("\n\n"+end_bracket);
							textArea.Caret.Column = 0;
							textArea.Caret.Line = textArea.Caret.Line-1;
							textArea.Caret.Column = VisualPABCSingleton.MainForm.UserOptions.CursorTabCount+col;
							return true;
            			}
            		}
            	}
            }*/

            return false;
        }

        private bool ShowDot(CodeCompletion.DomConverter prepared, bool mapPosition = false)
        {
            bool inserted = prepared != null;
            completionDataProvider = new CodeCompletionProvider { PreparedModel = prepared, MapPreparedPosition = mapPosition };
            try
            {
                codeCompletionWindow = PABCNETCodeCompletionWindow.ShowCompletionWindow(
                    editor.FindForm() ?? VisualPABCSingleton.MainForm, editor, editor.FileName, completionDataProvider,
                    inserted ? '_' : '.', !inserted, true, KeywordKind.None);
            }
            finally
            {
                completionDataProvider.PreparedModel = null;
                completionDataProvider.MapPreparedPosition = false;
            }
            CodeCompletionShiftSpaceActions.is_begin = !inserted && codeCompletionWindow != null;
            CodeCompletionShiftSpaceActions.comp_windows[editor.ActiveTextAreaControl.TextArea] = codeCompletionWindow;
            if (codeCompletionWindow == null) return false;
            CodeCompletionParserController.DotTiming("dot window");
            codeCompletionWindow.Closed += OnCodeCompletionWindowClosed;
            return true;
        }

        // The key handler runs before the editor inserts the trigger. Only the
        // parser thread may build a new model or recover an incomplete prefix.
        private async void RetryAfterDom(char key)
        {
            var area = editor.ActiveTextAreaControl.TextArea;
            var document = editor.Document;
            var file = editor.FileName;
            int offset = area.Caret.Offset;
            int ticket = completionTicket;
            var previousWindow = key == '.' && completionDataProvider?.Provisional == true ? codeCompletionWindow : null;
            var previousInsight = key == '(' && insightWindow?.InsightProviderStackLength > 0 &&
                insightWindow.GetInsightProvider() is DefaultInsightDataProvider hint && hint.Provisional
                ? insightWindow : null;
            await System.Threading.Tasks.Task.Yield();
            bool Current() => ticket == completionTicket && !editor.IsDisposed && area.Focused &&
                editor.Document == document && editor.FileName == file && area.Caret.Offset == offset + 1 &&
                offset < document.TextLength && document.GetCharAt(offset) == key &&
                CodeCompletion.CodeCompletionController.IntellisenseAvailable() &&
                WorkbenchServiceFactory.Workbench.UserOptions.AllowCodeCompletion &&
                (key == '.' ? WorkbenchServiceFactory.Workbench.UserOptions.CodeCompletionDot :
                    VisualPABCSingleton.MainForm.UserOptions.CodeCompletionParams);
            if (!Current()) return;
            pendingCaret = offset + 1;
            string text = document.TextContent;
            var parser = WorkbenchServiceFactory.CodeCompletionParserController;
            try
            {
                // Для точки сначала пробуем готовый DOM, затем обычный разбор и разбор до курсора.
                for (int attempt = key == '.' ? -1 : 0; attempt < 2; attempt++)
                {
                    bool reuse = attempt < 0;
                    if (key == '.') CodeCompletionParserController.DotTiming("dot queue " + attempt);
                    var model = await parser.RequestCompletion(file, text, offset, prefixOnly: attempt > 0, tryExisting: reuse);
                    if (key == '.') CodeCompletionParserController.DotTiming("dot resumed " + attempt + " model=" + (model != null));
                    if (reuse && model == null && Current() && document.TextContent == text) continue;
                    if (model == null) return;
                    while (Current() && document.TextContent == text)
                    {
                        bool? shown = CodeCompletion.CodeCompletionController.TryEditorQuery<bool?>(() =>
                        {
                            if (previousInsight != null && previousInsight != insightWindow)
                                return true; // The user dismissed the provisional window.
                            if (previousWindow != null)
                            {
                                if (previousWindow != codeCompletionWindow) return true;
                                var fresh = new CodeCompletionProvider { PreparedModel = model, MapPreparedPosition = reuse };
                                var items = fresh.GenerateCompletionDataWithKeyword(file, area, '_', KeywordKind.None);
                                fresh.PreparedModel = null;
                                if (items == null || items.Length == 0) return false;
                                previousWindow.RefreshItems(fresh, items, false);
                                CodeCompletionParserController.DotTiming("dot refreshed");
                                return true;
                            }
                            if (previousInsight != null && previousInsight == insightWindow)
                            {
                                previousInsight.Close();
                                previousInsight = null;
                            }
                            if (key == '.' && (codeCompletionWindow != null ||
                                CodeCompletionShiftSpaceActions.comp_windows[area] != null)) return true;
                            return key == '.' ? ShowDot(model, reuse) : ShowInsight(key, offset, model);
                        });
                        if (shown == true) return;
                        if (shown == false) break;
                        await System.Threading.Tasks.Task.Delay(25);
                    }
                    if (!Current() || document.TextContent != text) return;
                }
            }
            finally { if (ticket == completionTicket) pendingCaret = -1; }
        }

        private bool ShowInsight(char key, int insertedTriggerOffset = -1, CodeCompletion.DomConverter prepared = null)
        {
            var provider = new DefaultInsightDataProvider(insertedTriggerOffset, false, key, insertedTriggerOffset >= 0)
                { PreparedModel = prepared };
            if (insightWindow == null || insightWindow.InsightProviderStackLength == 0)
            {
                insightWindow = new PABCNETInsightWindow(editor.FindForm() ?? VisualPABCSingleton.MainForm, editor);
                insightWindow.Font = new Font(Constants.CompletionInsightWindowFontName, insightWindow.Font.Size);
                insightWindow.Closed += new EventHandler(OnInsightWindowClosed);
            }
            else if (insightWindow.GetInsightProvider() is DefaultInsightDataProvider previous)
            {
                provider.defaultIndex = insightWindow.GetCurrentData();
                provider.cur_param_num = previous.param_count;
            }
            try { insightWindow.AddInsightDataProvider(provider, editor.FileName); }
            finally { provider.PreparedModel = null; }
            if (provider.InsightDataCount == 0)
            {
                if (insightWindow.InsightProviderStackLength == 0)
                    OnInsightWindowClosed(insightWindow, EventArgs.Empty);
                return false;
            }
            insightWindow.ShowInsightWindow();
            return !provider.Provisional;
        }

        void OnInsightWindowClosed(object sender, EventArgs e)
        {
            if (insightWindow != null)
            {
                insightWindow.Closed -= new EventHandler(OnInsightWindowClosed);
                insightWindow.Dispose();
                insightWindow = null;
            }
        }

        void OnCodeCompletionWindowClosed(object sender, EventArgs e)
        {
            if (codeCompletionWindow != null)
            {
                codeCompletionWindow.Closed -= new EventHandler(OnCodeCompletionWindowClosed);
                CodeCompletionProvider.disp.Reset();
                CodeCompletion.AssemblyDocCache.Reset();
                CodeCompletion.UnitDocCache.Reset();
                codeCompletionWindow.Dispose();
                CodeCompletionShiftSpaceActions.comp_windows[editor.ActiveTextAreaControl.TextArea] = null;
                codeCompletionWindow = null;
            }
        }
    }
}

