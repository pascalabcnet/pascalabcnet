// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.IO;
using System.Collections.Generic;
using PascalABCCompiler.SyntaxTree;
using PascalABCCompiler.Parsers;
using Languages.Pascal.Frontend.Core;
using PascalABCCompiler.Contracts.Languages;

namespace Languages.Pascal.Frontend.Wrapping
{
    // SSM: класс, являющийся обёрткой над GPPG парсером
    /*public class GPPGParserHelper
    {
        private List<Errors.Error> Errs;
        private List<Errors.CompilerWarning> Warnings;
        private string FileName;
        public bool build_tree_for_formatter = false;
        public List<string> DefinesList = null;
        public List<compiler_directive> compilerDirectives;

        public GPPGParserHelper(List<Errors.Error> Errs, List<Errors.CompilerWarning> Warnings, string FileName)
        {
            this.Errs = Errs;
            this.Warnings = Warnings;
            this.FileName = FileName;
        }

        public syntax_tree_node Parse(string Text, List<compiler_directive> compilerDirectives = null)
        {
#if DEBUG
#if _ERR
            FileInfo f = new FileInfo(FileName);
            var sv = Path.ChangeExtension(FileName,".grmtrack1");
            var sw = new StreamWriter(sv);
            Console.SetError(sw);
#endif
#endif
            this.compilerDirectives = compilerDirectives;

            PT parsertools = new PT(); // контекст сканера и парсера
            parsertools.errors = Errs;
            parsertools.warnings = Warnings;
            parsertools.compilerDirectives = compilerDirectives;
            parsertools.CurrentFileName = Path.GetFullPath(FileName);


            Scanner scanner = new Scanner();
            scanner.SetSource(Text, 0);
            scanner.parsertools = parsertools;// передали parsertools в объект сканера
            if (DefinesList != null)
                scanner.Defines.AddRange(DefinesList);
            GPPGParser parser = new GPPGParser(scanner);
            parsertools.build_tree_for_formatter = build_tree_for_formatter;
            parser.parsertools = parsertools; // передали parsertools в объект парсера
            
            if (!parser.Parse())
                if (Errs.Count == 0)
                    parsertools.AddError("Неопознанная синтаксическая ошибка!", null);
#if DEBUG
#if _ERR
            sw.Close();
#endif
#endif
            return parser.root;
        }
    }*/

    /// <summary>
    /// Основной парсер языка PascalABC.NET. Реализован Саушкиным Романом.
    /// </summary>
    public class PascalABCNewLanguageParser : BaseParser
    {
        public PascalABCNewLanguageParser(ILanguageInformation languageInformation) : base(languageInformation) { }


        private syntax_tree_node Parse(string Text, string fileName, bool buildTreeForFormatter = false, List<string> definesList = null,
            bool checkPackagePosition = false, Action<int[]> completionSuffix = null, file_position completionPrefixEnd = null)
        {
#if DEBUG
#if _ERR
            FileInfo f = new FileInfo(FileName);
            var sv = Path.ChangeExtension(FileName,".grmtrack1");
            var sw = new StreamWriter(sv);
            Console.SetError(sw);
#endif
#endif

            PascalParserTools parserTools = new PascalParserTools(Errors, Warnings, languageInformation.ValidDirectives, 
                buildTreeForFormatter, false,
                Path.GetFullPath(fileName), CompilerDirectives); // контекст сканера и парсера

            Scanner scanner = new Scanner(Text, parserTools, languageInformation.KeywordsStorage, definesList);

            QUT.Gppg.AbstractScanner<PascalABCCompiler.ParserTools.Union, QUT.Gppg.LexLocation> parsingScanner = scanner;
#if PABCNET_MODERN
            if (checkPackagePosition)
                parsingScanner = new PackageDirectivePositionScanner(scanner, parserTools);
#endif
            GPPGParser parser = new GPPGParser(parsingScanner, parserTools)
            {
                CompletionPrefixEnd = completionPrefixEnd
            };
            if (completionSuffix != null)
            {
                parser.CompletionClosingTokens = new[] { (int)Tokens.tkRoundClose, (int)Tokens.tkSquareClose,
                    (int)Tokens.tkEnd, (int)Tokens.tkPoint, (int)Tokens.tkSemiColon,
#if PABCNET_MODERN
                    (int)Tokens.tkImplementation,
                    (int)Tokens.tkThen,
#endif
                };
                parser.CompletionFinalToken = (int)Tokens.tkPoint;
                parser.CompletionWithoutFinalTokenStarts = new[] { (int)Tokens.tkShortProgram, (int)Tokens.tkShortSFProgram };
            }

            if (!parser.Parse())
                if (parser.CompletionSuffix != null)
                    completionSuffix(parser.CompletionSuffix);
                else if (Errors.Count == 0)
                    parserTools.AddError("Неопознанная синтаксическая ошибка!", null);
#if DEBUG
#if _ERR
            sw.Close();
#endif
#endif
            return parser.root;
        }

        protected override syntax_tree_node BuildTreeInNormalMode(string FileName, string Text, bool compilingNotMainProgram, List<string> DefinesList = null)
        {
            syntax_tree_node root = Parse(Text, FileName, false, DefinesList, checkPackagePosition: true);

            if (Errors.Count > 0)
                return null;

            return root;
        }

        protected override syntax_tree_node BuildTreeInExprMode(string FileName, string Text)
        {
            if (Text == string.Empty)
                return null;
            // LineCorrection = -1 не забыть
            string origText = Text;
            Text = String.Concat("<<expression>>", Environment.NewLine, Text);

            syntax_tree_node root = Parse(Text, FileName);

            // убрали эту вторую попытку пока, т.к. Intellisense не должен выдавать подсказку в случае, когда компилятор выдает ошибку в такой ситуации  EVA 10.10.2024
            /*if (root == null && origText != null && origText.Contains("<"))
            {
                Errors.Clear();
                root = Parse(String.Concat("<<expression>>", Environment.NewLine, origText.Replace("<", "&<")), FileName);
            }*/
            return root as expression;
        }

        protected override syntax_tree_node BuildTreeInTypeExprMode(string FileName, string Text)
        {
            // LineCorrection = -1 не забыть
            Text = String.Concat("<<type>>", Environment.NewLine, Text);

            syntax_tree_node root = Parse(Text, FileName);
            return root as expression;
        }

        protected override syntax_tree_node BuildTreeInStatementMode(string FileName, string Text)
        {
            Text = String.Concat("<<statement>>", Environment.NewLine, Text);

            syntax_tree_node root = Parse(Text, FileName);
            return root as statement;
        }

        protected override syntax_tree_node BuildTreeInSpecialMode(string FileName, string Text, bool compilingNotMainProgram)
        {
            syntax_tree_node root = Parse(Text, FileName);
            return root;
        }

        protected override syntax_tree_node BuildTreeFromCompletionPrefix(string fileName, string text, List<string> defines)
        {
            int[] suffix = null;
            var root = Parse(text, fileName, definesList: defines, checkPackagePosition: true,
                completionSuffix: tokens => suffix = tokens);
            if (Errors.Count != 0 || suffix == null)
                return Errors.Count == 0 ? root : null;

            var completed = new System.Text.StringBuilder(text).AppendLine();
            foreach (var token in suffix)
                switch ((Tokens)token)
                {
                    case Tokens.tkRoundClose: completed.Append(") "); break;
                    case Tokens.tkSquareClose: completed.Append("] "); break;
                    case Tokens.tkEnd: completed.Append("end "); break;
                    case Tokens.tkPoint: completed.Append(". "); break;
                    case Tokens.tkSemiColon: completed.Append("; "); break;
                    case Tokens.tkImplementation: completed.Append("implementation "); break;
                    case Tokens.tkThen: completed.Append("then "); break;
                }
            CompilerDirectives.Clear();
            Warnings.Clear();
            root = Parse(completed.ToString(), fileName, definesList: defines,
                checkPackagePosition: true, completionPrefixEnd: GetCompletionPrefixEnd(text));
            return Errors.Count == 0 ? root : null;
        }

        private static file_position GetCompletionPrefixEnd(string text)
        {
            text = text.TrimEnd();
            int line = 1;
            int column = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n')
                {
                    line++;
                    column = 0;
                }
                else
                {
                    column++;
                    if (char.IsSurrogatePair(text, i))
                        i++;
                }
            }
            return new file_position(line, column);
        }

        protected override syntax_tree_node BuildTreeInFormatterMode(string FileName, string Text)
        {
            syntax_tree_node root = Parse(Text, FileName, true);
            return root;
        }

    }
}
