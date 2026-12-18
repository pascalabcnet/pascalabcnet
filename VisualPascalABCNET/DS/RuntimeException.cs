// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Collections.Generic;
using System.IO;

namespace VisualPascalABC
{
    class RuntimeException: PascalABCCompiler.Errors.LocatedError
    {
        internal static RunManager.StackTraceItem FindSource(IEnumerable<RunManager.StackTraceItem> stack,
            VisualPascalABCPlugins.IWorkbench workbench)
        {
            var options = WorkbenchServiceFactory.BuildService.CompilerOptions;
            bool skipLibrary = workbench.UserOptions.SkipStakTraceItemIfSourceFileInSystemDirectory;
            foreach (var frame in stack)
            {
                string file = frame.SourceFileName;
                if (string.IsNullOrEmpty(file))
                    continue;

                // Исходник может быть открыт в редакторе и ещё не сохранён на диске.
                if (!(bool)workbench.VisualEnvironmentCompiler.SourceFilesProvider(file, PascalABCCompiler.CoreUtils.SourceFileOperation.Exists)
                    && !File.Exists(file))
                {
                    if (skipLibrary)
                        continue;
                    file = Path.Combine(options.StandardLibrarySourceDirectory ?? WorkbenchStorage.LibSourceDirectory, Path.GetFileName(file));
                    if (!File.Exists(file))
                        continue;
                }

                if (skipLibrary && (IsUnder(file, options.StandardLibrarySourceDirectory)
                    || IsUnder(file, WorkbenchStorage.LibSourceDirectory)
                    || IsUnder(file, Path.Combine(options.SystemDirectory, "Lib"))))
                    continue;

                frame.SourceFileName = file;
                return frame;
            }
            return null;
        }

        private static bool IsUnder(string file, string directory)
        {
            if (string.IsNullOrEmpty(directory))
                return false;
            string prefix = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            return Path.GetFullPath(file).StartsWith(prefix, Path.DirectorySeparatorChar == '\\'
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }

        string message;
        public RuntimeException(string Message, string FileName, int ColNumber, int LineNumber)
        {
            this.fileName = FileName;
            this.message = Message;
            if (FileName != null)
                sourceLocation = new PascalABCCompiler.SourceLocation(fileName, LineNumber, ColNumber, LineNumber, ColNumber);
        }
        public override string Message
        {
            get
            {
                return ToString();
            }
        }
        public override string ToString()
        {
            return message;
        }

    }
    class ExceptionInStartEXE : PascalABCCompiler.Errors.LocatedError
    {
        public ExceptionInStartEXE(string FileName)
        {
            this.fileName = FileName;
            sourceLocation = null;
        }
        public override string Message
        {
            get
            {
                return ToString();
            }
        }
        public override string ToString()
        {
            return string.Format(Form1StringResources.Get("EXCEPTION_IN_START_EXE{0}"), fileName);
        }

    }
}
