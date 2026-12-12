using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ICSharpCode.TextEditor.Document;
using ICSharpCode.TextEditor;
using System.Text.RegularExpressions;
using System.Drawing.Imaging;

namespace VisualPascalABC
{
    public partial class Form1
    {
        string Spaces(int n) => new string(' ', n);
        string GetLine(int lineNum)
        {
            var ta = CurrentCodeFileDocument.TextEditor.ActiveTextAreaControl.TextArea;
            var doc = ta.Document;
            if (lineNum < doc.TotalNumberOfLines)
                return TextUtilities.GetLineAsString(doc, lineNum);
            else return null;
        }

        void GetCurNextLines(out string Current, out string Next, out string Prev) // Next - следующая непустая строка
        {
            var ta = CurrentCodeFileDocument.TextEditor.ActiveTextAreaControl.TextArea;
            Current = GetLine(ta.Caret.Line);

            var i = ta.Caret.Line + 1;
            do
            {
                Next = GetLine(i);
                i++;
            } while (Next != null && Next.Trim() == "");

            Prev = null;
            if (ta.Caret.Line == 0)
                return;
            var j = ta.Caret.Line;
            do
            {
                j--;
                Prev = GetLine(j);
            } while (j > 0 && Prev.Trim() == "");
            if (Prev.Trim() == "")
                Prev = null;
        }

        int Indent(string s)
        {
            return Array.FindIndex(s.ToCharArray(), c => c != ' ');
        }

        private static readonly Regex RoutineHeaderRegex = new Regex(
            @"^(?:(?:class|static|async|public|private|protected|internal|generic)\s+)*(?:procedure|function|constructor|destructor|operator)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Возвращает true, если строка начинается с end. — завершающего
        /// end. программы/модуля, а не с обычного закрывающего end блока.
        /// </summary>
        private static bool IsProgramEndLine(string line)
        {
            if (line == null)
                return false;
            var text = line.TrimStart();
            if (!text.StartsWith("end.", StringComparison.OrdinalIgnoreCase))
                return false;
            return text.Length == 4 || !(char.IsLetterOrDigit(text[4]) || text[4] == '_');
        }

        /// <summary>
        /// Определяет, открывает ли begin в строке beginLine тело процедуры/функции,
        /// а не главный блок программы/модуля. Для тела процедуры/функции
        /// завершающий end. не является закрывающим end этого begin.
        /// </summary>
        private bool BeginStartsRoutineBody(int beginLine, int beginIndent)
        {
            // begin может стоять в одной строке с заголовком: "procedure Foo; begin"
            var currentLine = GetLine(beginLine);
            if (currentLine != null)
            {
                var header = currentLine.TrimEnd();
                if (header.EndsWith("begin", StringComparison.OrdinalIgnoreCase))
                    header = header.Substring(0, header.Length - "begin".Length);
                if (RoutineHeaderRegex.IsMatch(header.TrimStart()))
                    return true;
            }

            // Поднимаемся по разделу объявлений routine'а (var/const/type/label,
            // объявления переменных, комментарии) до его заголовка.
            for (int line = beginLine - 1; line >= 0; line--)
            {
                var text = GetLine(line);
                if (text == null)
                    return false;
                var trimmed = text.Trim();
                if (trimmed.Length == 0)
                    continue;
                var lower = trimmed.ToLowerInvariant();
                if (lower.StartsWith("//") || lower.StartsWith("{") || lower.StartsWith("(*"))
                    continue; // комментарии и директивы
                if (lower == "var" || lower == "const" || lower == "type" || lower == "label" || lower == "resourcestring")
                    continue; // заголовки разделов объявлений
                if (RoutineHeaderRegex.IsMatch(lower))
                    return true;
                if (lower.StartsWith("begin") || lower.StartsWith("end") || lower.StartsWith("until"))
                {
                    // Закрытый вложенный блок пропускаем, а end предыдущего
                    // объявления — это уже граница раздела.
                    if (Indent(text) > beginIndent)
                        continue;
                    return false;
                }
                if (lower.StartsWith("implementation") || lower.StartsWith("interface") ||
                    lower.StartsWith("program") || lower.StartsWith("unit") || lower.StartsWith("library") ||
                    lower.StartsWith("namespace") || lower.StartsWith("initialization") ||
                    lower.StartsWith("finalization") || lower.StartsWith("uses"))
                    return false;
                // строка раздела объявлений, например "x: integer;" — продолжаем поиск
            }
            return false;
        }

        /// <summary>
        /// Нужно ли автоматически вставить end после открытого в строке begin.
        /// Если следующая строка уже содержит закрывающий end, вставка не нужна.
        /// Исключение — завершающий end. программы/модуля: он не закрывает
        /// begin тела процедуры/функции, поэтому для такого begin нужен end;.
        /// </summary>
        private bool ShouldInsertEnd(string next, int icur, int beginLine)
        {
            if (next == null || Indent(next) < icur)
                return true;
            if (Indent(next) > icur)
                return false;
            var trimmed = next.TrimStart();
            if (!trimmed.ToLowerInvariant().StartsWith("end"))
                return true;
            return IsProgramEndLine(trimmed) && BeginStartsRoutineBody(beginLine, icur);
        }

        int CurrentOffset()
        {
            var editor = VisualPascalABCProgram.MainForm.CurrentCodeFileDocument.TextEditor;
            var ta = editor.ActiveTextAreaControl.TextArea;
            var tl_beg = new TextLocation(ta.Caret.Column, ta.Caret.Line);
            return editor.ActiveTextAreaControl.TextArea.Document.PositionToOffset(tl_beg);
        }
        private bool TextArea_KeyEventHandler(char ch)
        {
            if (!tsAutoInsertCode.Checked)
                return false;
            try
            {
                var editor = VisualPascalABCProgram.MainForm.CurrentCodeFileDocument.TextEditor;
                var ta = editor.ActiveTextAreaControl.TextArea;
                var doc = ta.Document;

                /*if (ch == ' ')
                {
                    var caret1 = editor.ActiveTextAreaControl.Caret;
                    int start1 = TextUtilities.FindPrevWordStart(editor.Document, caret1.Offset);
                    var Text1 = editor.Document.GetText(start1, caret1.Offset - start1).TrimEnd();

                    if (Text1.ToLower().StartsWith("for") || Text1.ToLower().StartsWith("foreach"))
                    {
                        var curline = TextUtilities.GetLineAsString(editor.Document, caret1.Line);
                        var len = curline.TrimEnd().Length;
                        if (ta.Caret.Column == len)
                        {
                            doc.Replace(CurrentOffset(), curline.Length - len, " var");
                            ta.Caret.Column = ta.Caret.Column + 4;
                        }
                    }
                    return false;
                }*/
                /*if (ch == '(')
                {
                    var tl_beg = new TextLocation(ta.Caret.Column, ta.Caret.Line);
                    int offset = doc.PositionToOffset(tl_beg);
                    doc.Insert(offset, ")");
                    return false;
                }*/
                if (ch != '\n')
                    return false;
                var caret = editor.ActiveTextAreaControl.Caret;
                int start = TextUtilities.FindPrevWordStart(editor.Document, caret.Offset);
                // Нужно, чтобы в Text было последнее слово в строке !!! Исключение - когда в следующей надо сделать просто сдвиг
               
                var Text = editor.Document.GetText(start, caret.Offset - start).TrimEnd();
                var TextToLower = Text.ToLower();
                //var curStrEnd = TextUtilities.GetLineAsString(editor.Document, caret.Line).Substring(caret.Column);

                if (TextToLower == "begin")
                {
                    string cur, next, prev;
                    GetCurNextLines(out cur, out next, out prev);
                    // Ничего не надо делать если begin - не последнее слово в строке
                    var curStrEnd = cur.Substring(caret.Column);
                    if (!string.IsNullOrWhiteSpace(curStrEnd))
                        return false;
                    // анализ предыдущей
                    var icur = Indent(cur);
                    var beginLine = ta.Caret.Line;
                    if (cur.Trim().ToLower() == "begin" && (next == null || Indent(next) < icur || Indent(next) == icur && !next.TrimStart().ToLower().StartsWith("end"))) // значит, это единственное слово begin в строке
                    {
                        // Проанализируем предыдущий оператор по первому слову
                        var pst = prev?.TrimStart().ToLower();
                        if (pst != null)
                            //if (pst.StartsWith("if") || pst.StartsWith("for") || pst.StartsWith("loop") || pst.StartsWith("with") || pst.StartsWith("on") || pst.StartsWith("while") || pst.StartsWith("else") || pst.StartsWith("foreach")) // потом улучшу - для нескольких выборов
                            if (Regex.IsMatch(pst, "^(if|else|for|loop|while|foreach|with|on)"))
                            {
                                // Надо удалить в текущей строке пробелы чтобы выровнять begin по if
                                var iprev = Indent(prev);
                                var tl_beg = new TextLocation(ta.Caret.Column, ta.Caret.Line);
                                int offset = doc.PositionToOffset(tl_beg);

                                var cls = doc.GetLineSegment(ta.Caret.Line);

                                // надо удалить всю строчку с begin и сформировать новую
                                doc.Replace(cls.Offset, cls.Length , Spaces(iprev)+"begin");
                                ta.Caret.Column = iprev + 5;
                                icur = iprev;
                            }
                    }

                    ta.InsertString("\n" + Spaces(icur + 2));
                    if (ShouldInsertEnd(next, icur, beginLine))
                    {
                        string whole_text = editor.Document.TextContent.Trim();
                        var tl_beg = new TextLocation(ta.Caret.Column, ta.Caret.Line);
                        int offset = doc.PositionToOffset(tl_beg);
                        var send = "\n" + Spaces(icur) + "end";
                        bool is_short = false;
                        int ind = whole_text.IndexOf("##");
                        if (ind != -1 && ind + 2 < whole_text.Length - 1 && (whole_text[ind + 2] == '\r' || whole_text[ind + 2] == '\n' || whole_text[ind + 2] == ' '))
                            is_short = true;
                        if (!is_short && next == null && (prev == null || !RoutineHeaderRegex.IsMatch(prev.TrimStart())))
                            send += ".";
                        else send += ";";
                        doc.Insert(offset, send);
                    }
                    return true;
                }

                else if (TextToLower == "repeat") // repeat .. until
                {
                    string cur, next, prev;
                    GetCurNextLines(out cur, out next, out prev);
                    if (!string.IsNullOrWhiteSpace(cur.Substring(caret.Column)))
                        return false;
                    var icur = Indent(cur);
                    ta.InsertString("\n" + Spaces(icur + 2));
                    if (next == null || Indent(next) < icur || Indent(next) == icur && !next.TrimStart().ToLower().StartsWith("until"))
                    {
                        var tl_beg = new TextLocation(ta.Caret.Column, ta.Caret.Line);
                        int offset = doc.PositionToOffset(tl_beg);
                        var send = "\n" + Spaces(icur) + "until ;";
                        doc.Insert(offset, send);
                    }
                    return true;
                }

                else if (Regex.IsMatch(TextToLower,"class|record")) // class .. end, record .. end
                {
                    string cur, next, prev;
                    GetCurNextLines(out cur, out next, out prev);
                    if (!string.IsNullOrWhiteSpace(cur.Substring(caret.Column)))
                        return false;
                    var icur = Indent(cur);
                    ta.InsertString("\n" + Spaces(icur + 2));
                    if (next == null || Indent(next) < icur || Indent(next) == icur && !Regex.IsMatch(next.TrimStart(), @"^end\b(?!\s*\.)", RegexOptions.IgnoreCase))
                    {
                        var tl_beg = new TextLocation(ta.Caret.Column, ta.Caret.Line);
                        int offset = doc.PositionToOffset(tl_beg);
                        var send = "\n" + Spaces(icur) + "end;";
                        doc.Insert(offset, send);
                    }
                    return true;
                }

                else if (TextToLower == "of")
                {
                    string cur, next, prev;
                    GetCurNextLines(out cur, out next, out prev);
                    if (!string.IsNullOrWhiteSpace(cur.Substring(caret.Column)))
                        return false;
                    var icur = Indent(cur);
                    ta.InsertString("\n" + Spaces(icur + 2));
                    if (cur.TrimStart().ToLower().StartsWith("case") && next == null || Indent(next) < icur || Indent(next) == icur && !next.TrimStart().ToLower().StartsWith("end"))
                    {
                        var tl_beg = new TextLocation(ta.Caret.Column, ta.Caret.Line);
                        int offset = doc.PositionToOffset(tl_beg);
                        var send = "\n" + Spaces(icur) + "end;";
                        doc.Insert(offset, send);
                    }
                    return true;
                }

                else if (TextToLower == "with")
                {
                    string cur, next, prev;
                    GetCurNextLines(out cur, out next, out prev);
                    if (!string.IsNullOrWhiteSpace(cur.Substring(caret.Column)))
                        return false;
                    var icur = Indent(cur);
                    ta.InsertString("\n" + Spaces(icur + 2));
                    if (cur.TrimStart().ToLower().StartsWith("match") && next == null || Indent(next) < icur || Indent(next) == icur && !next.TrimStart().ToLower().StartsWith("end"))
                    {
                        var tl_beg = new TextLocation(ta.Caret.Column, ta.Caret.Line);
                        int offset = doc.PositionToOffset(tl_beg);
                        var send = "\n" + Spaces(icur) + "end;";
                        doc.Insert(offset, send);
                    }
                    return true;
                }

                else if (Regex.IsMatch(TextToLower, "then|else|do|try|except|finally|var"))
                {
                    if (ta.Caret.Line > 0 && TextToLower == "else")
                    {
                        var prevSeg = doc.GetLineSegment(ta.Caret.Line - 1);
                        var prev = GetLine(ta.Caret.Line - 1).TrimEnd();

                        if (prev[prev.Length-1] == ';')
                        {
                            doc.Replace(prevSeg.Offset + prevSeg.Length - 1, 1, "");
                        }
                    }

                    var cur = GetLine(ta.Caret.Line);
                    var icur = Indent(cur);
                    ta.InsertString("\n" + Spaces(icur + 2));

                    return true;
                }

                else
                {
                    string cur, next, prev;
                    GetCurNextLines(out cur, out next, out prev);
                    if (ta.Caret.Column >= cur.Length && prev != null)
                    {
                        var prevTrimEnd = prev.TrimEnd();
                        // если prev заканчивается на then, а cur не начинается с begin, то отступ назад
                        if ((prevTrimEnd.EndsWith("then",StringComparison.InvariantCultureIgnoreCase) ||
                            prevTrimEnd.EndsWith("else", StringComparison.InvariantCultureIgnoreCase) ||
                            prevTrimEnd.EndsWith("do", StringComparison.InvariantCultureIgnoreCase))
                            &&
                            !(cur.TrimStart().StartsWith("begin", StringComparison.InvariantCultureIgnoreCase)))
                        {
                            var iprev = Indent(prev);
                            ta.InsertString("\n" + Spaces(iprev));
                            return true;
                        }

                        /* if (Regex.IsMatch(curline, @"^\s*\w+\s*:=", RegexOptions.IgnoreCase)) // пока тут добавление ; после присваивания. Плохо перед else! И плохо если выражение продолжается на следующей строке! Убираем.
                        {
                            if (curline.Length > 0)
                            {
                                var last = curline[curline.Length - 1];
                                if (!char.IsLetterOrDigit(last) && last != ']' && last != ')')
                                    return false;
                            }

                            var curlinenew = Regex.Replace(curline, @"(\s*)(\S+)(\s*):=(\s*)([^;]+)(\s*)(;?)$", @"$1$2 := $5;", RegexOptions.IgnoreCase);
                            while (curlinenew.EndsWith(";;"))
                                curlinenew = curlinenew.Remove(curlinenew.Length - 1);
                            doc.Replace(seg.Offset, curline.Length, curlinenew);
                            ta.Caret.Column = curlinenew.Length;
                            return false;
                        } */
                    }
                }
                return false;
            }
            catch (Exception e)
            {

            }
            return false;
        }
    }
}
