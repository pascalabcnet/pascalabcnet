// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Collections.Generic;

using ICSharpCode.TextEditor;

namespace VisualPascalABC
{
    class DefaultInsightDataProvider : ICSharpCode.TextEditor.Gui.InsightWindow.IInsightDataProvider
    {
        private string fileName = null;
        private ICSharpCode.TextEditor.Document.IDocument document = null;
        private TextArea textArea = null;
        private string[] methods; //= new List<CodeCompletion.ProcScope>();
        private int lookupOffset;
        private bool setupOnlyOnce;
        private int initialOffset;
        private char pressed_key;
        private readonly bool triggerAlreadyInserted;
        internal CodeCompletion.DomConverter PreparedModel;
        internal bool Provisional;
        public int defaultIndex = 0;
        public int num_param = 1;
        public int cur_param_num = 1;
        public int param_count;

        public DefaultInsightDataProvider(int lookupOffset, bool setupOnlyOnce, char pressed_key, bool triggerAlreadyInserted = false)
        {
            this.lookupOffset = lookupOffset;
            this.setupOnlyOnce = setupOnlyOnce;
            this.pressed_key = pressed_key;
            this.triggerAlreadyInserted = triggerAlreadyInserted;
        }

        private string FindExpression(int off, string Text, int line, int col)
        {
            if (CodeCompletion.CodeCompletionController.IntellisenseAvailable())
                return CodeCompletion.CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.FindExpressionForMethod(off, Text, line, col, pressed_key, ref num_param);
            return null;
        }

        public void SetupDataProvider(string fileName, TextArea textArea)
        {
            try
            {
                if (setupOnlyOnce && this.textArea != null)
                {
                    if (CodeCompletion.CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.IsMethodCallParameterSeparator(pressed_key))
                    {
                        FindExpression(textArea.Caret.Offset, textArea.Document.TextContent.Substring(0, textArea.Caret.Offset),
                                              textArea.Caret.Line, textArea.Caret.Column);
                        num_param++;
                        return;
                    }
                    else return;
                }
                this.fileName = fileName;
                this.textArea = textArea;
                this.document = textArea.Document;
                int useOffset = (lookupOffset < 0) ? textArea.Caret.Offset : lookupOffset;
                initialOffset = useOffset;
                int i = initialOffset - 1;
                int off = triggerAlreadyInserted ? lookupOffset : textArea.Caret.Offset;
                int line = textArea.Caret.Line;
                int col = textArea.Caret.Column - (triggerAlreadyInserted ? 1 : 0);

                var language = Languages.Facade.LanguageProvider.Instance.SelectLanguageByExtensionSafe(fileName);
                var dconv = PreparedModel ?? (CodeCompletion.DomConverter)CodeCompletion.CodeCompletionController.comp_modules[fileName];
                var result = CodeCompletion.CodeCompletionController.TryEditorQuery(() =>
                    CodeCompletion.SignatureHelpService.GetEditorSignatureHelp(
                        language,
                        dconv,
                        fileName,
                        textArea.Document.TextContent,
                        off,
                        line,
                        col,
                        pressed_key,
                        num_param,
                        cur_param_num, prepared: PreparedModel != null));

                if (pressed_key == '(' && PreparedModel == null && !(result?.Signatures?.Length > 0))
                {
                    result = CodeCompletion.SemanticWorker.PreviousSignature(fileName, textArea.Document.TextContent, off);
                    Provisional = result != null;
                }
                if (result == null)
                    return;

                methods = result.Signatures;
                defaultIndex = result.DefaultIndex;
                num_param = result.CurrentParameter;
                param_count = result.ParameterCount;
            }
            catch (Exception e)
            {

            }
        }

        public bool CaretOffsetChanged()
        {
            return CodeCompletion.SignatureHelpService.ShouldClose(
                document.TextContent, initialOffset, textArea.Caret.Offset);
        }

        public string GetInsightData(int number)
        {
            if (number >= methods.Length)
                number = methods.Length - 1;
            return methods[number];
        }

        public int InsightDataCount
        {
            get
            {
                if (methods != null)
                    return methods.Length;
                return 0;
            }
        }

        public int DefaultIndex
        {
            get
            {
                return Math.Min(defaultIndex, InsightDataCount-1);
            }
        }
    }
}

