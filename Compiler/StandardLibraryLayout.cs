using System;
using System.Collections.Generic;
using System.IO;

namespace PascalABCCompiler
{
    internal sealed class StandardLibraryLayout
    {
        internal const string ConfigurationFileName = "LibraryPaths.ini";
        internal const string ConfigurationEnvironmentVariable = "PABC_LIBRARY_PATHS_FILE";
        internal static readonly StringComparison PathComparison = Path.DirectorySeparatorChar == '\\'
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        internal string SourceDirectory { get; }
        internal string TargetSourceDirectory { get; }
        private readonly string targetDirectories;
        private readonly string compiledDirectory;

        private StandardLibraryLayout(string sourceDirectory, string systemDirectory)
        {
            SourceDirectory = sourceDirectory;
            compiledDirectory = Path.Combine(systemDirectory, "Lib");
            targetDirectories = Path.Combine(sourceDirectory, "Targets");
#if PABCNET_MODERN
            TargetSourceDirectory = Path.Combine(targetDirectories, "net10");
#else
            TargetSourceDirectory = Path.Combine(targetDirectories, "netframework");
#endif
        }

        internal static StandardLibraryLayout Load(string systemDirectory)
        {
            string configuration = Environment.GetEnvironmentVariable(ConfigurationEnvironmentVariable);
            if (string.IsNullOrEmpty(configuration))
                configuration = Path.Combine(systemDirectory, ConfigurationFileName);
#if PABCNET_MODERN
            // The console compiler also supports the ordinary developer checkout.
            if (!File.Exists(configuration) && Path.GetFileName(systemDirectory).Equals("bin-net10", PathComparison))
                configuration = Path.Combine(Path.GetDirectoryName(systemDirectory), "bin", ConfigurationFileName);
#endif
            if (!File.Exists(configuration))
                return null;

            foreach (string line in File.ReadLines(configuration))
            {
                int separator = line.IndexOf('=');
                if (separator <= 0 ||
                    !line.Substring(0, separator).Trim().Equals("SourceDirectory", StringComparison.OrdinalIgnoreCase))
                    continue;

                string value = line.Substring(separator + 1).Trim();
                if (value.Length != 0)
                    return new StandardLibraryLayout(
                        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configuration)), value)),
                        systemDirectory);
            }
            return null;
        }

        internal IEnumerable<string> GetSourceCandidates(string path)
        {
            string relative = RelativeTo(path, compiledDirectory);
            if (relative == null)
            {
                yield return path;
                yield break;
            }

            if (relative.Equals("Targets", PathComparison) ||
                relative.StartsWith("Targets" + Path.DirectorySeparatorChar, PathComparison))
                yield break;

            yield return Path.Combine(TargetSourceDirectory, relative);
            yield return Path.Combine(SourceDirectory, relative);
        }

        internal bool HasSourceDirectory(string compiledPath)
        {
            if (SamePath(compiledPath, compiledDirectory))
                return Directory.Exists(SourceDirectory) || Directory.Exists(TargetSourceDirectory);
            foreach (string candidate in GetSourceCandidates(compiledPath))
                if (Directory.Exists(candidate)) return true;
            return false;
        }

        internal bool ContainsSource(string path) => RelativeTo(path, SourceDirectory) != null;

        internal bool ContainsCompiledUnit(string path) => RelativeTo(path, compiledDirectory) != null;

        internal string GetCompiledPath(string path)
        {
            string relative = RelativeTo(path, TargetSourceDirectory);
            if (relative == null && RelativeTo(path, targetDirectories) == null)
                relative = RelativeTo(path, SourceDirectory);

            return relative == null ? path : Path.Combine(compiledDirectory, relative);
        }

        internal bool IsOtherTargetSource(string path) =>
            RelativeTo(path, targetDirectories) != null && RelativeTo(path, TargetSourceDirectory) == null;

        internal static bool SamePath(string first, string second) =>
            string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), PathComparison);

        private static string RelativeTo(string path, string directory)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string prefix = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            return fullPath.StartsWith(prefix, PathComparison) ? fullPath.Substring(prefix.Length) : null;
        }
    }
}
