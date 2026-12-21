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
        internal bool NavigationSourcesOnly { get; }
        private readonly string targetDirectories;
        private readonly string compiledDirectory;

        private StandardLibraryLayout(string sourceDirectory, string systemDirectory, bool navigationSourcesOnly)
        {
            SourceDirectory = sourceDirectory;
            NavigationSourcesOnly = navigationSourcesOnly;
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
            else if (!File.Exists(configuration) && Path.GetFileName(systemDirectory).Equals("Net10", PathComparison))
                configuration = Path.Combine(Path.GetDirectoryName(systemDirectory), ConfigurationFileName);
#endif
            if (!File.Exists(configuration))
                return null;

            string sourceDirectory = null;
            bool navigationSourcesOnly = false;
            foreach (string line in File.ReadLines(configuration))
            {
                int separator = line.IndexOf('=');
                if (separator <= 0) continue;
                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                if (key.Equals("SourceDirectory", StringComparison.OrdinalIgnoreCase) && value.Length != 0)
                    sourceDirectory = value;
                else if (key.Equals("NavigationSourcesOnly", StringComparison.OrdinalIgnoreCase))
                    bool.TryParse(value, out navigationSourcesOnly);
            }
            return sourceDirectory == null ? null : new StandardLibraryLayout(
                Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configuration)), sourceDirectory)),
                systemDirectory, navigationSourcesOnly);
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

        internal static bool IsBundledSource(string path, string systemDirectory) =>
            !string.IsNullOrEmpty(systemDirectory) && RelativeTo(path, Path.Combine(systemDirectory, "Lib")) != null;

        // Имя из заголовка PCU дополняем подпапкой самого PCU относительно Lib.
        internal string GetSharedSourcePath(string compiledPath, string sourceName) =>
            GetSharedSourcePath(compiledPath, sourceName, compiledDirectory, SourceDirectory);

        internal static string GetDefaultSharedSourcePath(string systemDirectory, string compiledPath, string sourceName) =>
            string.IsNullOrEmpty(systemDirectory) ? null :
                GetSharedSourcePath(compiledPath, sourceName, Path.Combine(systemDirectory, "Lib"), Path.Combine(systemDirectory, "LibSource"));

        private static string GetSharedSourcePath(string compiledPath, string sourceName, string compiledDirectory, string sourceDirectory)
        {
            if (string.IsNullOrEmpty(sourceName) || sourceName != Path.GetFileName(sourceName) ||
                !Path.HasExtension(sourceName))
                return null;

            var relative = RelativeTo(compiledPath, compiledDirectory);
            if (relative == null || !string.Equals(
                Path.GetFileNameWithoutExtension(relative), Path.GetFileNameWithoutExtension(sourceName), PathComparison))
                return null;

            var source = Path.Combine(sourceDirectory, Path.GetDirectoryName(relative), sourceName);
            return RelativeTo(source, Path.Combine(sourceDirectory, "Targets")) == null ? source : null;
        }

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
