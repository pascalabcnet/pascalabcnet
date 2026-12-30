// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Collections.Generic;
using System.Text;
using PascalABCCompiler.SyntaxTree;
using PascalABCCompiler.Contracts.CodeCompletion;
using PascalABCCompiler.Contracts.Parsers;
using PascalABCCompiler.Errors;
using System.IO;
using PascalABCCompiler;
using Languages.Facade;
//using ICSharpCode.SharpDevelop.Dom;

namespace CodeCompletion
{
	//#if (DEBUG)
    public class CodeCompletionTester
    {
        [ThreadStatic]
        private static List<string> reportedFailures;

        public static string[] GetIntellisenseFailures(string dir)
        {
            var previous = reportedFailures;
            var failures = new List<string>();
            reportedFailures = failures;
            try
            {
                try
                {
                    Test();
                }
                catch (Exception error)
                {
                    failures.Add("Expression extraction: " + error.Message);
                }
                TestIntellisense(dir);
                return failures.ToArray();
            }
            finally { reportedFailures = previous; }
        }
    	
    	public static void Test()
    	{
    		TestExpressionExtract();
    		TestLexicalContent();
            //TestVBNETExpressionExtract();
            //TestIntellisense(Path.Combine(@"c:\Work\Miks\_PABCNETGitHub\TestSuite", "intellisense_tests"));
    	}
    	
        public static void TestIntellisense(string dir)
        {
            if (!Directory.Exists(dir))
                throw new DirectoryNotFoundException(dir);

            // Every invocation gets a clean copy of the Pascal fixtures. Never
            // resolve references against DLLs left beside the original tests.
            string workDir = Path.Combine(Path.GetTempPath(), "pabc-intellisense-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);
            try
            {
#if PABCNET_MODERN
                var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var testDirectory = new DirectoryInfo(dir);
                var exclusions = Path.Combine(testDirectory.Parent.FullName, "modern-excluded.txt");
                if (File.Exists(exclusions))
                {
                    foreach (var line in File.ReadLines(exclusions))
                    {
                        var entry = line.Trim().Replace('\\', '/');
                        if (entry.StartsWith(testDirectory.Name + "/", StringComparison.OrdinalIgnoreCase))
                            excluded.Add(entry.Substring(testDirectory.Name.Length + 1));
                    }
                }
#endif
                foreach (string file in Directory.GetFiles(dir, "*.pas"))
                {
#if PABCNET_MODERN
                    if (excluded.Contains(Path.GetFileName(file))) continue;
#endif
                    File.Copy(file, Path.Combine(workDir, Path.GetFileName(file)));
                }
                RunIntellisenseTests(workDir, Path.GetFullPath(dir));
            }
            finally
            {
                Directory.Delete(workDir, recursive: true);
            }
        }

        private static void RunIntellisenseTests(string dir, string sourceDir)
        {
            var comp = new PascalABCCompiler.Compiler();
            var controller = new CodeCompletion.CodeCompletionController();
            CodeCompletion.DomSyntaxTreeVisitor.use_semantic_for_intellisense = true;
            CodeCompletion.CodeCompletionController.comp = comp;
            CodeCompletion.CodeCompletionController.SetLanguage(StringConstants.pascalSourceFileExtension);
            IParser parser = LanguageProvider.Instance.MainLanguage.Parser;

            var files = Directory.GetFiles(dir, "*.pas");
            for (int i = 0; i < files.Length; i++)
            {
                var FileName = files[i];
                var testFileName = Path.Combine(sourceDir, Path.GetFileName(FileName));

                try
                {
                // Position helpers below count Environment.NewLine characters.
                // Git fixtures can contain LF even when the runner uses Windows.
                var content = File.ReadAllText(FileName).Replace("\r\n", "\n")
                    .Replace("\r", "\n").Replace("\n", Environment.NewLine);
                var dc = controller.Compile(FileName, content);
                
                string expr_without_brackets = null;
                var tmp = content;
                var ind = -1;
                ind = tmp.IndexOf("{@");
                while (ind != -1)
                {
                    var lines = tmp.Split(new string[] { System.Environment.NewLine }, System.StringSplitOptions.None);
                    var pos = ind-1;
                    var line = GetLineByPos(lines, pos);
                    var col = GetColByPos(lines, pos);
                    // A marker between Cast and &<T> breaks extraction of the explicit type arguments.
                    int afterMarker = tmp.IndexOf("@}") + 2;
                    var hoverText = tmp.IndexOf("&<", afterMarker, StringComparison.Ordinal) == afterMarker
                        ? tmp.Remove(ind, afterMarker - ind) : tmp;
                    var desc = HoverService.GetDescription(CodeCompletionController.CurrentLanguage,
                        dc, FileName, hoverText, pos, line, col);
                    var should_desc = tmp.Substring(ind + 2, tmp.IndexOf("@}") - ind - 2);
                    // A fixture can specify Framework||.NET 10 when the runtime types differ.
                    int targetSeparator = should_desc.IndexOf("||", StringComparison.Ordinal);
                    if (targetSeparator >= 0)
                    {
#if PABCNET_MODERN
                        should_desc = should_desc.Substring(targetSeparator + 2);
#else
                        should_desc = should_desc.Substring(0, targetSeparator);
#endif
                    }
                    if (desc == null)
                        desc = "";
                    desc = desc.Split(new string[] { "\n"},StringSplitOptions.None)[0].Trim();
                    assert(string.Compare(desc.Replace(", ", ","), should_desc.Replace(", ", ","), true) == 0, testFileName+", should: "+should_desc+", is: "+desc);
                    // The DOM still uses the original coordinates. Mask consumed markers
                    // without shifting subsequent names on the same line.
                    var masked = tmp.ToCharArray();
                    for (int j = ind; j < afterMarker; j++)
                        if (masked[j] != '\r' && masked[j] != '\n') masked[j] = ' ';
                    tmp = new string(masked);
                    ind = tmp.IndexOf("{@");
                }

                ind = tmp.IndexOf("{[");
                while (ind != -1)
                {
                    var lines = tmp.Split(new string[] { System.Environment.NewLine }, System.StringSplitOptions.None);
                    var pos = ind - 1;
                    var line = GetLineByPos(lines, pos);
                    var col = GetColByPos(lines, pos);
                    var desc = CodeCompletion.CodeCompletionTester.GetIndexDescription(pos, tmp, line, col, FileName, dc, parser);
                    var should_desc = tmp.Substring(ind + 2, tmp.IndexOf("]}") - ind - 2);
                    if (desc == null)
                        desc = "";
                    desc = desc.Split(new string[] { "\n" }, StringSplitOptions.None)[0].Trim();
                    assert(string.Compare(desc.Replace(", ", ","), should_desc.Replace(", ", ","), true) == 0, testFileName + ", should: " + should_desc + ", is: " + desc);
                    tmp = tmp.Remove(ind, tmp.IndexOf("]}") + 2 - ind);
                    ind = tmp.IndexOf("{[");
                }

                ind = tmp.IndexOf("{(");
                while (ind != -1)
                {
                    var lines = tmp.Split(new string[] { System.Environment.NewLine }, System.StringSplitOptions.None);
                    var pos = ind - 1;
                    var line = GetLineByPos(lines, pos);
                    var col = GetColByPos(lines, pos);
                    var desc = CodeCompletion.CodeCompletionTester.GetMethodDescription(pos, tmp, line, col, FileName, dc, 1, 1, parser);
                    var should_desc = tmp.Substring(ind + 2, tmp.IndexOf(")}") - ind - 2);
                    if (desc == null)
                        desc = "";
                    desc = desc.Split(new string[] { "\n" }, StringSplitOptions.None)[0].Trim();
                    assert(string.Compare(desc.Replace(", ", ","), should_desc.Replace(", ", ","), true) == 0, testFileName + ", should: " + should_desc + ", is: " + desc);
                    tmp = tmp.Remove(ind, tmp.IndexOf(")}") + 2 - ind);
                    ind = tmp.IndexOf("{(");
                }
                }
                catch (Exception error) when (reportedFailures != null)
                {
                    reportedFailures.Add(testFileName + ": " + error.Message);
                }
            }
        }

        public static void TestRename(string dir)
        {
            //string dir = Path.Combine(@"c:\Work\Miks\_PABCNETGitHub\TestSuite", "intellisense_tests");
            var comp = new PascalABCCompiler.Compiler();
            var controller = new CodeCompletion.CodeCompletionController();
            CodeCompletion.CodeCompletionController.comp = comp;
            
            CodeCompletion.CodeCompletionController.SetLanguage(StringConstants.pascalSourceFileExtension);
            IParser parser = LanguageProvider.Instance.MainLanguage.Parser;

            var files = Directory.GetFiles(dir, "*.pas");
            for (int i = 0; i < files.Length; i++)
            {
                var FileName = files[i];

                var content = File.ReadAllText(FileName);
                var dc = controller.Compile(FileName, content);

                var tmp = content;
                var ind = -1;
                ind = content.IndexOf("{!}");
                var shouldPositions = new List<Position>();
                var lines = content.Split(new string[] { System.Environment.NewLine }, System.StringSplitOptions.None);
                var cu = controller.ParseOnlySyntaxTree(FileName, content);

                while (ind != -1)
                {
                    var pos = ind + 3;
                    var line = GetLineByPos(lines, pos);
                    var col = GetColByPos(lines, pos);
                    shouldPositions.Add(new Position(line+1, col+1, 0, 0, null));
                    ind = content.IndexOf("{!}", pos);
                }
                ind = content.IndexOf("{@}");
                if (ind != -1)
                {
                    var pos = ind + 3;
                    var line = GetLineByPos(lines, pos);
                    var col = GetColByPos(lines, pos);
                    shouldPositions.Add(new Position(line + 1, col + 1, 0, 0, null));
                    string expr_without_brackets = null;
                    KeywordKind keyw = KeywordKind.None;
                    string full_expr = CodeCompletion.CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.FindExpressionFromAnyPosition(pos, content, line, col, out keyw, out expr_without_brackets);
                    List<PascalABCCompiler.Errors.Error> Errors = new List<PascalABCCompiler.Errors.Error>();
                    var errors = new List<PascalABCCompiler.Errors.Error>();
                    expression expr = parser.GetExpression("test" + System.IO.Path.GetExtension(FileName), full_expr, errors, new List<PascalABCCompiler.Errors.CompilerWarning>());
                    //expression expr = new ident(expr_without_brackets.Replace("{@}","").Replace("new ","").Trim());
                    var fnd_scope = dc.GetSymDefinition(expr, line, col, keyw);
                    var rf = new CodeCompletion.ReferenceFinder(fnd_scope, dc.visitor.entry_scope, cu, FileName, true);
                    var positions = rf.FindPositions();
                    compare_positions(FileName, shouldPositions.ToArray(), positions);
                }

                ind = content.IndexOf("{@@}");
                if (ind != -1)
                {
                    var pos = ind + 5;
                    var line = GetLineByPos(lines, pos);
                    var col = GetColByPos(lines, pos);
                    shouldPositions.Add(new Position(line + 1, col, 0, 0, null));
                    string expr_without_brackets = null;
                    KeywordKind keyw = KeywordKind.None;
                    string full_expr = CodeCompletion.CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.FindExpressionFromAnyPosition(pos, content, line, col, out keyw, out expr_without_brackets);
                    List<PascalABCCompiler.Errors.Error> Errors = new List<PascalABCCompiler.Errors.Error>();
                    var errors = new List<PascalABCCompiler.Errors.Error>();
                    expression expr = parser.GetExpression("test" + System.IO.Path.GetExtension(FileName), full_expr, errors, new List<PascalABCCompiler.Errors.CompilerWarning>());
                    //expression expr = new ident(expr_without_brackets.Replace("{@}","").Replace("new ","").Trim());
                    var fnd_scope = dc.GetSymDefinition(expr, line, col, keyw);
                    var rf = new CodeCompletion.ReferenceFinder(fnd_scope, dc.visitor.entry_scope, cu, FileName, true);
                    var positions = rf.FindPositions();
                    compare_positions(FileName, shouldPositions.ToArray(), positions);
                }
            }
        }

        private static int position_comparer(Position x, Position y)
        {
            if (x.line > y.line)
                return 1;
            if (x.line < y.line)
                return -1;
            if (x.column > y.column)
                return 1;
            if (x.column < y.column)
                return -1;
            return 0;
        }

        private static void compare_positions(string FileName, Position[] shouldPositions, Position[] isPositions)
        {
            Array.Sort(shouldPositions, position_comparer);
            Array.Sort(isPositions, position_comparer);
            assert(isPositions.Length == shouldPositions.Length, FileName + ", should: " + shouldPositions.Length + ", is: " + isPositions.Length);
            if (isPositions.Length == shouldPositions.Length)
                for (int i = 0; i < shouldPositions.Length; i++)
                {
                    assert(isPositions[i].line == shouldPositions[i].line && isPositions[i].column == shouldPositions[i].column,
                        FileName + ", should: " + "(" + shouldPositions[i].line + "," + shouldPositions[i].column + ")" + ", is: " + "(" + isPositions[i].line + "," + isPositions[i].column + ")" + isPositions.Length);
                }
        }

        private static int GetLineByPos(string[] lines, int pos)
        {
            var cum_pos = 0;
            for (int i = 0; i<lines.Length; i++)
            { 
                for (int j=0; j<lines[i].Length; j++)
                {
                    if (cum_pos == pos)
                    {
                        return i;// i + 1 ;
                    }
                    cum_pos++;
                }
                cum_pos += Environment.NewLine.Length;
            }
            return -1;
        }

        private static int GetColByPos(string[] lines, int pos)
        {
            var cum_pos = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                for (int j = 0; j < lines[i].Length; j++)
                {
                    if (cum_pos == pos)
                    {
                        return j;// + 1;
                    }
                    cum_pos++;
                }
                cum_pos += Environment.NewLine.Length;
            }
            return -1;
        }

        // CrossTargetTestRunner calls this public entry point from Pascal.
        public static string GetDescription(int pos, string content, int line, int col, string FileName, DomConverter dc, IParser parser)
        {
            return HoverService.GetDescription(CodeCompletionController.CurrentLanguage,
                dc, FileName, content, pos, line, col);
        }

        public static string GetIndexDescription(int pos, string content, int line, int col, string FileName, DomConverter dc, IParser parser)
        {
            string expr_without_brackets = null;
            KeywordKind keyw;
            var expr = CodeCompletion.CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.FindExpressionFromAnyPosition(pos, content, line, col, out keyw, out expr_without_brackets);
            if (expr == null)
                expr = expr_without_brackets;
            var errors = new List<PascalABCCompiler.Errors.Error>();
            var warnings = new List<CompilerWarning>();
            var tree = parser.GetExpression("test" + Path.GetExtension(FileName), expr, errors, warnings);
            var desc = dc.GetIndex(tree, line, col);
            if (desc != null && desc.Length > 0)
                return desc[0];
            return "";
        }

        public static string GetMethodDescription(int pos, string content, int line, int col, string FileName, DomConverter dc,
                                                int num_param, int cur_param_num, IParser parser)
        {
            string expr_without_brackets = null;
            KeywordKind keyw;
            var expr = CodeCompletion.CodeCompletionController.CurrentLanguage.LanguageIntellisenseSupport.FindExpressionFromAnyPosition(pos, content, line, col, out keyw, out expr_without_brackets);
            if (expr == null)
                expr = expr_without_brackets;
            var errors = new List<PascalABCCompiler.Errors.Error>();
            var warnings = new List<CompilerWarning>();
            var tree = parser.GetExpression("test" + Path.GetExtension(FileName), expr, errors, warnings);
            int defaultIndex = 0;
            int param_count = 0;
            var desc = dc.GetNameOfMethod(tree, expr, line, col, num_param, ref defaultIndex, cur_param_num, out param_count);
            if (desc != null && desc.Length > 0)
                return desc[0];
            return "";
        }

        private static void assert(bool cond, string message=null,
            [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    	{
            if (cond) return;
            if (reportedFailures != null)
            {
                reportedFailures.Add(message ?? ("Expression extraction assertion at Testing.cs:" + line));
                return;
            }
#if NETFRAMEWORK
            message = message ?? ("Expression extraction assertion at Testing.cs:" + line);
#endif
#if DEBUG
            if (message != null)
    		    System.Diagnostics.Debug.Assert(cond, message);
            else
                System.Diagnostics.Debug.Assert(cond);
#elif NETFRAMEWORK
            if (!cond)
                throw new InvalidOperationException(message);
#else
            //if (!cond)
            //    throw new Exception(message);
            /*if (message != null)
                System.Diagnostics.Trace.Assert(cond, message);
            else
                System.Diagnostics.Trace.Assert(cond);*/
#endif

        }

        /*private static void TestVBNETExpressionExtract()
    	{
    		string s;
    		int off=0;
    		int line=0;
    		int col=0;
    		KeywordKind keyw;
    		IParser parser = CodeCompletionController.ParsersController.SelectParser(".vb");
    		
    		string test_str = "System.Console";
    		off = test_str.Length;
    		s = parser.LanguageInformation.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "System(2+3,-Test34).Console";
    		off = test_str.Length;
    		s = parser.LanguageInformation.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "(a+b*c-e)";
    		off = test_str.Length;
    		s = parser.LanguageInformation.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "If test";
    		off = test_str.Length;
    		s = parser.LanguageInformation.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim(' ','\n','\t')=="test");
    		
    		test_str = "test\r\n (abc)";
    		off = test_str.Length;
    		s = parser.LanguageInformation.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim(' ','\n','\t')=="(abc)");
    	}*/

        private static void CheckLexicalContent(ILanguageIntellisenseSupport support, string text, int offset,
            LexicalContent expected, string message)
        {
            var actual = support.GetLexicalContent(text, offset);
            assert(actual == expected, message + ": expected " + expected + ", actual " + actual);
        }

        private static void TestLexicalContent()
        {
            var support = LanguageProvider.Instance.MainLanguage.LanguageIntellisenseSupport;

            // Код и границы offset
            CheckLexicalContent(support, "x := 1;", 7, LexicalContent.Code, "code");
            CheckLexicalContent(support, null, 0, LexicalContent.Code, "null text");
            CheckLexicalContent(support, "", 0, LexicalContent.Code, "empty text");
            CheckLexicalContent(support, "x := 1;", -1, LexicalContent.Code, "negative offset");
            CheckLexicalContent(support, "x := 1;", 100, LexicalContent.Code, "offset past end");
            CheckLexicalContent(support, "// comment", 100, LexicalContent.LineComment, "offset past end inside comment");

            // Строчные комментарии
            CheckLexicalContent(support, "//", 0, LexicalContent.Code, "before comment");
            CheckLexicalContent(support, "//", 1, LexicalContent.Code, "between slashes");
            CheckLexicalContent(support, "//", 2, LexicalContent.LineComment, "right after //");
            CheckLexicalContent(support, "x := 1; // comment", 8, LexicalContent.Code, "before // after code");
            CheckLexicalContent(support, "x := 1; // comment", 10, LexicalContent.LineComment, "after // after code");
            CheckLexicalContent(support, "x := 1; // comment", 19, LexicalContent.LineComment, "end of line comment");
            CheckLexicalContent(support, "// comment\nx := 1;", 10, LexicalContent.LineComment, "before newline in comment");
            CheckLexicalContent(support, "// comment\nx := 1;", 11, LexicalContent.Code, "after newline");
            CheckLexicalContent(support, "// c\r\nx", 4, LexicalContent.LineComment, "before CR in CRLF comment");
            CheckLexicalContent(support, "// c\r\nx", 6, LexicalContent.Code, "after CRLF");
            CheckLexicalContent(support, "/// doc", 3, LexicalContent.LineComment, "triple slash");
            CheckLexicalContent(support, "// ' quote", 10, LexicalContent.LineComment, "quote inside line comment");

            // Блочные комментарии { }
            CheckLexicalContent(support, "{ c } x", 0, LexicalContent.Code, "before brace comment");
            CheckLexicalContent(support, "{ c } x", 1, LexicalContent.BlockComment, "right after {");
            CheckLexicalContent(support, "{ c } x", 4, LexicalContent.BlockComment, "before closing }");
            CheckLexicalContent(support, "{ c } x", 5, LexicalContent.Code, "after closing }");
            CheckLexicalContent(support, "{ c } x", 6, LexicalContent.Code, "code after brace comment");
            CheckLexicalContent(support, "{}", 1, LexicalContent.BlockComment, "empty brace comment inside");
            CheckLexicalContent(support, "{}", 2, LexicalContent.Code, "empty brace comment after");
            CheckLexicalContent(support, "{ line1\nline2 }", 9, LexicalContent.BlockComment, "multiline brace comment");
            CheckLexicalContent(support, "{ line1\nline2 }", 15, LexicalContent.Code, "after multiline brace comment");
            CheckLexicalContent(support, "{ a ' b } x", 5, LexicalContent.BlockComment, "quote inside brace comment");
            CheckLexicalContent(support, "{ a ' b } x", 8, LexicalContent.BlockComment, "before } after quote");
            CheckLexicalContent(support, "{ a ' b } x", 9, LexicalContent.Code, "after } after quote");
            CheckLexicalContent(support, "{ a { b } c", 8, LexicalContent.BlockComment, "nested brace before first }");
            CheckLexicalContent(support, "{ a { b } c", 9, LexicalContent.Code, "nested brace after first }");
            CheckLexicalContent(support, "{ abc", 5, LexicalContent.BlockComment, "unterminated brace comment");
            CheckLexicalContent(support, "{ abc", 100, LexicalContent.BlockComment, "unterminated brace past end");
            CheckLexicalContent(support, "{ ' // (* x } y", 12, LexicalContent.BlockComment, "comment markers inside brace comment");

            // Директивы {$...}
            CheckLexicalContent(support, "{$mode objfpc}", 0, LexicalContent.Code, "before directive");
            CheckLexicalContent(support, "{$mode objfpc}", 2, LexicalContent.Directive, "right after {$");
            CheckLexicalContent(support, "{$mode objfpc}", 6, LexicalContent.Directive, "inside directive");
            CheckLexicalContent(support, "{$mode objfpc}", 13, LexicalContent.Directive, "before } of directive");
            CheckLexicalContent(support, "{$mode objfpc}", 14, LexicalContent.Code, "after directive");
            CheckLexicalContent(support, "{$mode", 6, LexicalContent.Directive, "unterminated directive");
            CheckLexicalContent(support, "{ $mode }", 5, LexicalContent.BlockComment, "braced space dollar is comment");
            CheckLexicalContent(support, "{$ifdef X} x", 5, LexicalContent.Directive, "ifdef directive inside");
            CheckLexicalContent(support, "{$ifdef X} x", 9, LexicalContent.Directive, "ifdef directive before }");
            CheckLexicalContent(support, "{$ifdef X} x", 10, LexicalContent.Code, "ifdef directive after }");
            CheckLexicalContent(support, "(*$mode*)", 5, LexicalContent.BlockComment, "paren-star dollar is comment");

            // Блочные комментарии (* *)
            CheckLexicalContent(support, "(* comment *)", 0, LexicalContent.Code, "before paren comment");
            CheckLexicalContent(support, "(* comment *)", 2, LexicalContent.BlockComment, "right after (*");
            CheckLexicalContent(support, "(* comment *)", 5, LexicalContent.BlockComment, "inside paren comment");
            CheckLexicalContent(support, "(* comment *)", 11, LexicalContent.BlockComment, "before closing *");
            CheckLexicalContent(support, "(* comment *)", 12, LexicalContent.BlockComment, "between * and )");
            CheckLexicalContent(support, "(* comment *)", 13, LexicalContent.Code, "after paren comment");
            CheckLexicalContent(support, "(**)", 2, LexicalContent.BlockComment, "empty-ish paren comment");
            CheckLexicalContent(support, "(**)", 3, LexicalContent.BlockComment, "paren comment between * and )");
            CheckLexicalContent(support, "(**)", 4, LexicalContent.Code, "paren comment after");
            CheckLexicalContent(support, "(* a * b *) x", 9, LexicalContent.BlockComment, "star not closing paren comment");
            CheckLexicalContent(support, "(* a * b *) x", 11, LexicalContent.Code, "after paren comment with star");
            CheckLexicalContent(support, "(* abc", 6, LexicalContent.BlockComment, "unterminated paren comment");

            // Обычные строки
            CheckLexicalContent(support, "'abc'", 0, LexicalContent.Code, "before string");
            CheckLexicalContent(support, "'abc'", 1, LexicalContent.StringLiteral, "right after opening quote");
            CheckLexicalContent(support, "'abc'", 4, LexicalContent.StringLiteral, "before closing quote");
            CheckLexicalContent(support, "'abc'", 5, LexicalContent.Code, "after string");
            CheckLexicalContent(support, "''", 1, LexicalContent.StringLiteral, "inside empty string");
            CheckLexicalContent(support, "''", 2, LexicalContent.Code, "after empty string");
            CheckLexicalContent(support, "'it''s'", 5, LexicalContent.StringLiteral, "inside escaped quote string");
            CheckLexicalContent(support, "'it''s'", 6, LexicalContent.StringLiteral, "before closing after escape");
            CheckLexicalContent(support, "'it''s'", 7, LexicalContent.Code, "after escaped quote string");
            CheckLexicalContent(support, "'a' + 'b'", 2, LexicalContent.StringLiteral, "before closing first string");
            CheckLexicalContent(support, "'a' + 'b'", 4, LexicalContent.Code, "between strings");
            CheckLexicalContent(support, "'a' + 'b'", 8, LexicalContent.StringLiteral, "inside second string");
            CheckLexicalContent(support, "'a' + 'b'", 9, LexicalContent.Code, "after second string");
            CheckLexicalContent(support, "'// not comment'", 5, LexicalContent.StringLiteral, "slashes inside string");
            CheckLexicalContent(support, "'// not comment'", 16, LexicalContent.Code, "after string with slashes");
            CheckLexicalContent(support, "'{ } (* *)'", 3, LexicalContent.StringLiteral, "comment markers inside string");
            CheckLexicalContent(support, "'abc\nx'", 4, LexicalContent.StringLiteral, "before newline in string");
            CheckLexicalContent(support, "'abc\nx'", 5, LexicalContent.Code, "after newline unterminated string");
            CheckLexicalContent(support, "'abc", 4, LexicalContent.StringLiteral, "unterminated string");
            CheckLexicalContent(support, "'abc'", 100, LexicalContent.Code, "string offset past end");

            // Многострочные строки '''...'''
            CheckLexicalContent(support, "'''\nabc\n'''", 3, LexicalContent.StringLiteral, "after opening triple before newline");
            CheckLexicalContent(support, "'''\nabc\n'''", 4, LexicalContent.StringLiteral, "just after opening newline");
            CheckLexicalContent(support, "'''\nabc\n'''", 8, LexicalContent.StringLiteral, "before closing triple");
            CheckLexicalContent(support, "'''\nabc\n'''", 10, LexicalContent.StringLiteral, "inside closing triple");
            CheckLexicalContent(support, "'''\nabc\n'''", 11, LexicalContent.Code, "after closing triple");
            CheckLexicalContent(support, "'''  \nabc\n'''", 6, LexicalContent.StringLiteral, "multiline with spaces after opening");
            CheckLexicalContent(support, "'''  \nabc\n'''", 13, LexicalContent.Code, "after multiline with spaces");
            CheckLexicalContent(support, "'''  \r\nabc\r\n'''", 7, LexicalContent.StringLiteral, "multiline with CRLF after opening");
            CheckLexicalContent(support, "'''  \r\nabc\r\n'''", 17, LexicalContent.Code, "after CRLF multiline");
            CheckLexicalContent(support, "'''\t\nabc'''", 5, LexicalContent.Code, "tab after triple is not multiline");
            CheckLexicalContent(support, "'''\nabc", 7, LexicalContent.StringLiteral, "unterminated multiline string");
            CheckLexicalContent(support, "'''\nit's ok\n'''", 7, LexicalContent.StringLiteral, "single quote inside multiline string");
            CheckLexicalContent(support, "'''\nit's ok\n'''", 15, LexicalContent.Code, "after multiline with single quote");
            CheckLexicalContent(support, "'''abc'''", 4, LexicalContent.StringLiteral, "triple without newline is ordinary string");
            CheckLexicalContent(support, "'''abc'''", 9, LexicalContent.Code, "triple without newline after string");

            // Смешанные случаи
            CheckLexicalContent(support, "x := 'a'; // c", 8, LexicalContent.Code, "before line comment after string");
            CheckLexicalContent(support, "x := 'a'; // c", 12, LexicalContent.LineComment, "line comment after string");
            CheckLexicalContent(support, "x := { c } 'a'", 6, LexicalContent.BlockComment, "block comment before string");
            CheckLexicalContent(support, "x := { c } 'a'", 12, LexicalContent.StringLiteral, "string after block comment");
            CheckLexicalContent(support, "{$x} {y}", 2, LexicalContent.Directive, "directive before block comment");
            CheckLexicalContent(support, "{$x} {y}", 3, LexicalContent.Directive, "directive before }");
            CheckLexicalContent(support, "{$x} {y}", 4, LexicalContent.Code, "between directive and comment");
            CheckLexicalContent(support, "{$x} {y}", 6, LexicalContent.BlockComment, "block comment after directive");
            CheckLexicalContent(support, "{c}x", 2, LexicalContent.BlockComment, "brace comment before }");
            CheckLexicalContent(support, "{c}x", 3, LexicalContent.Code, "code right after brace comment");
            CheckLexicalContent(support, "(*c*)x", 4, LexicalContent.BlockComment, "paren comment between * and )");
            CheckLexicalContent(support, "(*c*)x", 5, LexicalContent.Code, "code right after paren comment");
        }


        private static void TestExpressionExtract()
    	{
    		string s;
    		int off=0;
    		int line=0;
    		int col=0;
    		KeywordKind keyw;
            //LanguageIntegration.LanguageIntegrator.ReloadAllParsers();
            var languageIntellisenseSupport = LanguageProvider.Instance.MainLanguage.LanguageIntellisenseSupport;
    		
    		string test_str = "System.Console";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "System(2+3,-Test34).Console";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "(a+b*c-e)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "a[2,3+b[2-3*b(2*Test-&var,nil)]][56,89,(44)]";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "begin test";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim(' ','\n','\t')=="test");
    		
    		test_str = "begin test[4]";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim(' ','\n','\t')=="test[4]");
    		
    		test_str = "begin sin(2)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim(' ','\n','\t')=="sin(2)");
    		
    		test_str = "repeat test";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim(' ','\n','\t')=="test");
    		
    		test_str = "while test";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim(' ','\n','\t')=="test");
    		
    		test_str = "Test(new Text2, new Text3(2,3),inherited Create).a[new Text3]";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "Test[new Text2, new Text3(2,3),inherited Create].a[new Text3]";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "Str(a:2)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "Str(a:2:5)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "&Begin.&Var.&else.&for";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "a[s<5]";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "a[s>5]";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "a(s<5)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "a(s>5)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "ab{2 hsdjsdh 'ddd'}";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "TClass&<integer>.abc";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "TClass&<integer>";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "Test[new {dsdsdsd} Text2, new Text3{sdsd}(2,{''''''} 3),inherited {zez snj }Create]{...}.a{^^}[new Text3]";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "begin \n \t\t \n bb     \t";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="bb");
    		
    		test_str = "Test\n[new {dsdsdsd\n} Text2, new \t Text3(2,{''''''} 3),inherited {zez snj }Create]{...}.a{^^}[new Text3]";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "test//abcd\ntest.abcd";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="test.abcd");
            test_str = "test//abcd\r\ntest.abcd";
            s = languageIntellisenseSupport.FindExpression(test_str.Length, test_str, line, col, out keyw);
            assert(s.Trim() == "test.abcd", "CRLF after a line comment must not join two expressions");

            test_str = "obj. // comment\nMember";
            s = languageIntellisenseSupport.FindExpression(test_str.Length, test_str, line, col, out keyw);
            assert(s.Replace(" ", "").Replace("\n", "") == "obj.Member", "Keep member access across a line comment");

            test_str = "F(1, // comment\n2)";
            s = languageIntellisenseSupport.FindExpression(test_str.Length, test_str, line, col, out keyw);
            assert(s.Replace(" ", "").Replace("\n", "") == "F(1,2)", "Keep a multiline call across a line comment");
    		
    		test_str = "test(2,3) < ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "test(2,3) + ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "test(2,3) * ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "test(2,3) div ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "test(2,3) - ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "test(2,3) shl ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "(s as string)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s==test_str);
    		
    		test_str = "begin (s as string)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="(s as string)");
    		
    		test_str = "test(2,3) shr ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "test(2,3) > ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "test(2,3) or ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "test(2,3) and ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "test(2,3) xor ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "test(2,3) mod ppp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')=="ppp");
    		
    		test_str = "typeof(char)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')==test_str);
    		
    		test_str = "sizeof(char)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpression(off,test_str,line,col,out keyw);
    		assert(s.Trim('\n',' ','\t')==test_str);

            test_str = "()->(obj as string).Trim";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == "(obj as string).Trim");

            test_str = "Seq(0)\n.f1//комментарий\n.Print";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == "Seq(0)\n.f1\n.Print");

            test_str = "$'is {a}'";
            off = test_str.Length-2;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == "a");

            test_str = "seq1.Where(i ->(i = 1) or (i = 2)).JoinIntoString";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == "seq1.Where(i ->(i = 1) or (i = 2)).JoinIntoString");

            test_str = "$'{f1(s0)}'";
            off = test_str.Length - 3;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == "s0");

            test_str = "f1&<byte>\n.ToString";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == test_str);
            
            test_str = "a[2:]";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == test_str);

            test_str = "' '' '";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == test_str);

            test_str = "' '' '' '";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == test_str);

            test_str = "' ' '";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == "");

            test_str = "(2..4)";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpression(off, test_str, line, col, out keyw);
            assert(s.Trim('\n', ' ', '\t') == test_str);



            int num_param = 0;
    		//testirovanie nazhatija skobki
    		test_str = "writeln";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "Console.WriteLine";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "begin writeln";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s.Trim('\n',' ','\t') == "writeln");
    		assert(num_param==0);
    		
    		test_str = "Console{dsdsdsd}.WriteLine{''''''sds}";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "test(2,3).mmm";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "test[2<3].a";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "test[2>3].a";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "test[2>3] .a";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "23 < test";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s.Trim('\n',' ','\t') == "test");
    		assert(num_param==0);
    		
    		test_str = "23 > test";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s.Trim('\n',' ','\t') == "test");
    		assert(num_param==0);
    		
    		test_str = "(a<b) + test";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s.Trim('\n',' ','\t') == "test");
    		assert(num_param==0);
    		
    		test_str = "test2[sin(2,3),cos(2)]";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		
    		test_str = "sin{sdsd}(2,3).ttt";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "new System.Collections.Generic.List<integer>";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "TClass&<T>.bbb";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);

            test_str = "()->(obj as string).Trim";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s == "(obj as string).Trim");
            assert(num_param == 0);

            test_str = "test; \n  sin";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "sin");
    		assert(num_param==0);
    		
    		test_str = "new TClass";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "Proc1({}2+3,'aasd',Proc2(a[34,{}2],new TClass(f('ssd')))).zzz";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "'abc'.tostring('aa','bb{()').ggg";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "Test([],[1,2,3],{cdsds} \tsin";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "{cdsds} \tsin");
    		assert(num_param==0);
    		
    		test_str = "test(2+3,aa.bb";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == "aa.bb");
    		
    		test_str = "test(2<3).bb";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "sin(new TClass<integer>,TClass&<real>).pp";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);
    		assert(num_param==0);
    		
    		test_str = "raise new TClass";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "new TClass");
    		assert(num_param==0);
    		
    		test_str = "begin test(2)";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "test(2)");
    		assert(num_param==0);
    		
    		test_str = "//aaaa\nConsole.WriteLine";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "Console.WriteLine");
    		assert(num_param==0);

            test_str = "System.Math.DivRem";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim(' ', '\n', '\t') == "System.Math.DivRem");
            assert(num_param == 0);

            test_str = "seq1.Where(i ->(i = 1) or (i = 2)).JoinIntoString";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim('\n', ' ', '\t') == "seq1.Where(i ->(i = 1) or (i = 2)).JoinIntoString");

            test_str = "seq1.Where(i ->(i = '1') or (i = '2')).JoinIntoString";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim('\n', ' ', '\t') == "seq1.Where(i ->(i = '1') or (i = '2')).JoinIntoString");

            test_str = "f1&<array of byte>";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim('\n', ' ', '\t') == "f1&<array of byte>");

            test_str = "f1&<sequence of byte>";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim('\n', ' ', '\t') == "f1&<sequence of byte>");

            test_str = "&var.&uses.&procedure";
    		off = test_str.Length;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,'(',ref num_param);
    		assert(s == test_str);

            test_str = "s.OrderBy";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s == test_str);

            test_str = "f1&<byte>\n.ToString";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim('\n', ' ', '\t') == "f1&<byte>\n.ToString");

            test_str = "begin ''.PadLeft";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim('\n', ' ', '\t') == "''.PadLeft");

            test_str = "begin var s := ''.PadLeft";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim('\n', ' ', '\t') == "''.PadLeft");

            test_str = "begin \n var s := ''.PadLeft";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim('\n', ' ', '\t') == "''.PadLeft");

            test_str = "writeln(23);\n ''.PadLeft";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim('\n', ' ', '\t') == "''.PadLeft");

            test_str = "writeln(23);\n ''.PadLeft(2).ToString";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, '(', ref num_param);
            assert(s.Trim('\n', ' ', '\t') == "''.PadLeft(2).ToString");



            //testirovanie nazhatija zapjatoj
            test_str = ";test(3,aa.bb";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s == "test");
    		assert(num_param == 3);
    		
    		test_str = ";test(a[2,3,4],sin(2+3),aa.bb";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s == "test");
    		assert(num_param == 4);
    		
    		test_str = "Console.WriteLine(a[2,3,4]{ds},[1,2+3,5,'aa)'],sin(2+3,4+f(3)),aa.bb,(23)";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s == "Console.WriteLine");
    		assert(num_param == 6);
    		
    		test_str = "Console.WriteLine(new TClass(2,3";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s == "new TClass");
    		assert(num_param == 3);
    		
    		test_str = "Console.WriteLine(new{} TClass(2+f(2,[]),3";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s == "new{} TClass");
    		assert(num_param == 3);
    		
    		test_str = "begin \n\t sin(";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "sin");
    		assert(num_param == 2);
    		
    		test_str = "sin(2)";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "");
    		
    		test_str = "begin f(2)+sin(2,3,4)";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "");
    		
    		test_str = ";\n [sin(f(3)),a[3]";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "");
    		
    		test_str = ";\n (sin)";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "");
    		
    		test_str = "max(2<3";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "max");
    		assert(num_param == 2);
    		
    		test_str = "max(2>3";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "max");
    		assert(num_param == 2);
    		
    		test_str = "max(Test&<integer>(2,3)";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "max");
    		assert(num_param == 2);
    		
    		test_str = "new TextABC(60,110,110,'Hello!',RGB(x";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "RGB");
    		assert(num_param == 2);
    		
    		test_str = "new TextABC(60,110,110,'Hello!',new RGB(x";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "new RGB");
    		assert(num_param == 2);
    		
    		test_str = "new TextABC(new RGB(x";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "new RGB");
    		assert(num_param == 2);
    		
    		test_str = "new TextABC(new RGB(x,(2)";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "new RGB");
    		assert(num_param == 3);
    		
    		test_str = "new TextABC(new RGB(x(2)";
    		off = test_str.Length;
    		num_param = 1;
    		s = languageIntellisenseSupport.FindExpressionForMethod(off,test_str,line,col,',',ref num_param);
    		assert(s.Trim(' ','\n','\t') == "new RGB");
    		assert(num_param == 2);

            test_str = "Power(10 div 2";
            off = test_str.Length;
            num_param = 1;
            s = languageIntellisenseSupport.FindExpressionForMethod(off, test_str, line, col, ',', ref num_param);
            assert(s.Trim(' ', '\n', '\t') == "Power");
            assert(num_param == 2);

            

            string str = null;
    		//mouse hover
    		test_str = "sin(2)";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')=="sin(2)");
    		
    		test_str = "sin(2,3,4)";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')=="sin(2,3,4)");
    		
    		test_str = "sin {sdsd'} (2,3,4)";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')==test_str);
    		
    		test_str = "sin (df,'3)+2','{')";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')==test_str);
    		
    		test_str = "cos()";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')==test_str);
    		
    		test_str = "cos{()}";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')=="cos");
    		
    		test_str = "cos//()";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')=="cos");
    		
    		test_str = "cos(//)";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')=="cos");
    		
    		test_str = "cos('//')";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')==test_str);
    		
    		test_str = "cos({//})";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')==test_str);
    		
    		test_str = "cos(Math.Cos(x)+1)";
    		off = 1;
    		s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off,test_str,line,col,out keyw,out str);
    		assert(s.Trim('\n',' ','\t')==test_str);

            test_str = "new t1<byte>(2)";
            off = 5;
            s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off, test_str, line, col, out keyw, out str);
            assert(s.Trim('\n', ' ', '\t') == "new t1<byte>(2)");

            test_str = "new t1<List<byte>>(2)";
            off = 5;
            s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off, test_str, line, col, out keyw, out str);
            assert(s.Trim('\n', ' ', '\t') == "new t1<List<byte>>(2)");

            test_str = "t1&<byte>.x";
            off = test_str.Length;
            s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off, test_str, line, col, out keyw, out str);
            assert(s.Trim('\n', ' ', '\t') == "t1&<byte>.x");

            test_str = "Arr(0).Select&<integer,ft>";
            off = 8;
            s = languageIntellisenseSupport.FindExpressionFromAnyPosition(off, test_str, line, col, out keyw, out str);
            assert(s.Trim('\n', ' ', '\t') == "Arr(0).Select&<integer,ft>");

            //----
            Type[] types = typeof(int).Assembly.GetExportedTypes();
            int i = 0;
            int j = 0;
            StreamWriter sw = new StreamWriter("mscorlib.txt");
            foreach (Type t in types)
            {
                sw.WriteLine(languageIntellisenseSupport.GetCompiledTypeRepresentation(t, t, ref i, ref j));
            }
            
            sw.Close();
            types = typeof(System.Diagnostics.Process).Assembly.GetExportedTypes();
            sw = new StreamWriter(typeof(System.Diagnostics.Process).Assembly.ManifestModule.ScopeName+".txt");
            foreach (Type t in types)
            {
                sw.WriteLine(languageIntellisenseSupport.GetCompiledTypeRepresentation(t, t, ref i, ref j));
            }

            sw.Close();

            types = typeof(System.Data.Constraint).Assembly.GetExportedTypes();
            sw = new StreamWriter(typeof(System.Data.Constraint).Assembly.ManifestModule.ScopeName + ".txt");
            foreach (Type t in types)
            {
                sw.WriteLine(languageIntellisenseSupport.GetCompiledTypeRepresentation(t, t, ref i, ref j));
            }

            sw.Close();

            types = typeof(System.Xml.XmlDocument).Assembly.GetExportedTypes();
            sw = new StreamWriter(typeof(System.Xml.XmlDocument).Assembly.ManifestModule.ScopeName + ".txt");
            foreach (Type t in types)
            {
                sw.WriteLine(languageIntellisenseSupport.GetCompiledTypeRepresentation(t, t, ref i, ref j));
            }
            sw.Close();
    	}
    }

    public class FormatterTester
    {
        private static string GetTestSuiteDir()
        {
            var dir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().ManifestModule.FullyQualifiedName);
            var ind = dir.LastIndexOf("bin");
            return Path.Combine(dir.Substring(0, ind - 1), "TestSuite");
        }

        public static void Test()
		{
            string test_dir = Path.Combine(GetTestSuiteDir(), "formatter_tests");
			string output_dir = Path.Combine(test_dir, "output");
            Directory.CreateDirectory(output_dir);
			string[] files = Directory.GetFiles(Path.Combine(test_dir, "input"), "*.pas");
            StreamWriter log = new StreamWriter(Path.Combine(output_dir, "log.txt"), false, Encoding.UTF8);
            SyntaxTreeComparer stc = new SyntaxTreeComparer();

            // Поддержка только PascalABC.NET пока
            IParser parser = LanguageProvider.Instance.MainLanguage.Parser;

            foreach (string s in files)
            {
                string Text = File.ReadAllText(s);
                List<Error> Errors = new List<Error>();
                List<CompilerWarning> Warnings = new List<CompilerWarning>();

                compilation_unit cu = parser.GetCompilationUnitForFormatter(s, Text, Errors, Warnings);
                if (Errors.Count == 0)
                {
                    CodeFormatters.CodeFormatter cf = new CodeFormatters.CodeFormatter(2);
                    Text = cf.FormatTree(Text, cu, 1, 1);
                    StreamWriter sw = new StreamWriter(Path.Combine(output_dir, Path.GetFileName(s)), false, Encoding.UTF8);
                    sw.Write(Text);
                    sw.Close();
                    Errors.Clear();
                    Warnings.Clear();
                    compilation_unit cu2 = parser.GetCompilationUnitForFormatter(Path.Combine(output_dir, Path.GetFileName(s)), Text, Errors, Warnings);
                    if (Errors.Count > 0)
                    {
                        for (int i = 0; i < Errors.Count; i++)
                            log.WriteLine(Errors[i].ToString());
                    }
                    else
                        try
                        {
                            stc.Compare(cu, cu2);
                        }
                        catch(SyntaxNodesNotEqual ex)
                        {
                            log.WriteLine("SyntaxTreeNotEquals " + s + " " + ex.left?.ToString() + " and " + ex.right?.ToString() + Environment.NewLine);
                        }
                        catch (Exception ex)
                        {
                            log.WriteLine("SyntaxTreeNotEquals " + ex.Message  + " " + s + Environment.NewLine);
                        }
                }
            }
            files = Directory.GetFiles(output_dir, "*.pas");
            foreach (string s in files)
            {
                string Text = File.ReadAllText(s);
                List<Error> Errors = new List<Error>();
                List<CompilerWarning> Warnings = new List<CompilerWarning>();
                compilation_unit cu = parser.GetCompilationUnitForFormatter(s, Text, Errors, Warnings);
                CodeFormatters.CodeFormatter cf = new CodeFormatters.CodeFormatter(2);
                string Text2 = cf.FormatTree(Text, cu, 1, 1);
                if (Text.Replace("\r\n","\n") != Text2.Replace("\r\n","\n"))
                {
                    int line = 1;
                    Text = Text.Replace("\r\n", "\n");
                    Text2 = Text2.Replace("\r\n", "\n");
                    for (int i = 0; i < Math.Min(Text.Length, Text2.Length); i++)
                    {
                        if (Text[i] != Text2[i])
                        {
                            log.WriteLine("Invalid formatting of File " + s + ", line "+line);
                            break;
                        }
                        else if (Text[i] == '\n')
                        {
                            line++;
                        }
                    }  
                }
                
                string shouldFileName = Path.Combine(test_dir + @"\should",Path.GetFileName(s));
                if (File.Exists(shouldFileName))
                {
                    string shouldText = File.ReadAllText(shouldFileName);
                    if (Text.Replace("\r\n","\n") != shouldText.Replace("\r\n","\n"))
                        log.WriteLine("Invalid formatting of File (text not equal) " + s);
                }
            }
            log.Close();
        }
    }
   // #endif
}

