using PascalABCCompiler.CoreUtils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PascalABCCompiler.Errors;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("SemanticHoverTests")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("HeadlessSmokeTest")]

namespace CodeCompletion
{
    // One ticket per full document analysis. Prefix recovery never supersedes a document.
    internal sealed class SemanticHoverSnapshot
    {
        private static readonly object Gate = new object();
        private static readonly StringComparer Paths = Path.DirectorySeparatorChar == '\\'
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        private static readonly Dictionary<string, long> Versions = new Dictionary<string, long>(Paths);
        private static readonly Dictionary<string, SemanticHoverSnapshot> Pending = new Dictionary<string, SemanticHoverSnapshot>(Paths);
        private static long clock, context;

        private readonly long version, generation;
        private readonly string text;
        internal string Text => text;
        internal readonly string FileName;
        private readonly Dictionary<string, DateTime> dependencies = new Dictionary<string, DateTime>(Paths);
        private SemanticHoverIndex published;
        internal SemanticHoverIndex Index => Volatile.Read(ref published);

        internal string DiagnosticStatus { get; private set; } = "index-not-built";
        private string diagnosticDetail;
        internal string DiagnosticDetail => diagnosticDetail;

        internal void Report(string status, string detail = null)
        {
            DiagnosticStatus = status;
            if (SemanticHoverDiagnostics.Enabled)
                diagnosticDetail = detail;
        }

        internal void ReportErrors(string status, List<Error> errors)
        {
            Report(status);
            if (!SemanticHoverDiagnostics.Enabled)
            {
                if (errors.Count != 0) diagnosticDetail = errors[0].GetType().Name;
                return;
            }
            try
            {
                diagnosticDetail = "errors=" + errors.Count;
                if (errors.Count != 0)
                {
                    var first = errors[0];
                    diagnosticDetail += "; first=" + first.GetType().Name + ": " + first;
                    if (first is LocatedError located && located.SourceLocation is PascalABCCompiler.SourceLocation location)
                        diagnosticDetail += " [" + location.FileName + ":" + location.BeginPosition.Line +
                            ":" + location.BeginPosition.Column + "]";
                }
            }
            catch (Exception) { }
        }

        internal void ReportException(string status, Exception error)
        {
            // Keep the first compiler error if correction subsequently throws.
            bool preserveError = DiagnosticStatus == "semantic-error" || DiagnosticStatus == "dom-error";
            if (!preserveError)
                Report(status);
            if (!SemanticHoverDiagnostics.Enabled) return;
            string detail;
            try { detail = error.ToString(); }
            catch (Exception) { detail = error.GetType().FullName; }
            diagnosticDetail = preserveError ? diagnosticDetail + "; exception=" + detail : detail;
        }

        internal void Log(long elapsedMilliseconds)
        {
            SemanticHoverDiagnostics.Write(FileName, DiagnosticStatus, diagnosticDetail, elapsedMilliseconds);
        }

        internal static string FullPath(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            try { return Path.GetFullPath(file); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is IOException)
            {
                return null;
            }
        }

        private readonly Func<bool> isCurrentInHost;

        internal bool StopIfOutdated(string stage)
        {
            if (isCurrentInHost == null || isCurrentInHost()) return false;
            Report("snapshot-outdated", stage);
            return true;
        }

        internal SemanticHoverSnapshot(string file, string source, Func<bool> isCurrentInHost = null)
        {
            this.isCurrentInHost = isCurrentInHost;
            FileName = FullPath(file);
            if (FileName == null) return;
            text = source;
            lock (Gate)
            {
                generation = context;
                Versions[FileName] = version = ++clock;
            }
        }

        internal static void Invalidate(string file)
        {
            lock (Gate)
            {
                SemanticWorker.Invalidate(FullPath(file));
                if (file == null)
                {
                    context++;
                    Versions.Clear();
                    Pending.Clear();
                }
                else if (FullPath(file) is string path)
                {
                    Pending.Remove(path);
                    Versions[path] = ++clock;
                }
            }
        }

        internal static void Edited(string file, SemanticHoverSnapshot previous)
        {
            var path = FullPath(file);
            if (path == null) return;
            lock (Gate)
            {
                if (previous?.Index != null && Paths.Equals(previous.FileName, path) && previous.Current())
                    Pending[path] = previous;
                Versions[path] = ++clock;
            }
        }

        internal void AnalysisFinished()
        {
            lock (Gate)
                if (FileName != null && Versions.TryGetValue(FileName, out var latest) && latest == version)
                    Pending.Remove(FileName);
        }

        internal static string FindPending(string file, string source, int offset)
        {
            var path = FullPath(file);
            if (path == null || source == null || offset < 0 || offset >= source.Length) return null;
            SemanticHoverSnapshot previous;
            lock (Gate)
                if (!Pending.TryGetValue(path, out previous)) return null;

            int mapped = MapOffset(previous.text, source, offset);
            if (mapped < 0) return null;
            var result = previous.Index.Find(mapped);
            if (result == null || !previous.DependenciesCurrent()) return null;
            lock (Gate)
                return Pending.TryGetValue(path, out var active) && active == previous &&
                    previous.ContextCurrent() ? result : null;
        }

        internal static int MapOffset(string old, string source, int offset)
        {
            // Only reuse complete lines in the unchanged prefix or suffix.
            int end = offset;
            while (end < source.Length && source[end] != '\n' && source[end] != '\r') end++;
            int mapped = offset;
            if (end > old.Length || string.CompareOrdinal(source, 0, old, 0, end) != 0 ||
                (end < old.Length && old[end] != '\n' && old[end] != '\r'))
            {
                int start = offset;
                while (start > 0 && source[start - 1] != '\n' && source[start - 1] != '\r') start--;
                int delta = old.Length - source.Length;
                int from = start + delta;
                if (from < 0 || (from > 0 && old[from - 1] != '\n' && old[from - 1] != '\r') ||
                    string.CompareOrdinal(source, start, old, from, source.Length - start) != 0)
                    return -1;
                mapped += delta;
            }
            return mapped;
        }

        internal void Track(string file)
        {
            var path = FullPath(file);
            if (path == null) return;
            if (!Paths.Equals(path, FileName) && !dependencies.ContainsKey(path))
                dependencies.Add(path, File.GetLastWriteTimeUtc(path));
        }

        internal Dictionary<string, DateTime> ExportDependencies() => dependencies;

        internal void Import(object[] data)
        {
            foreach (var pair in (Dictionary<string, DateTime>)data[2])
                dependencies[pair.Key] = pair.Value;
            Publish(new SemanticHoverIndex((int[])data[0], (string[])data[1]));
        }

        internal bool IsCurrent() { lock (Gate) return Current(); }

        internal void PublishIfCurrent(Action publish)
        {
            lock (Gate)
                if (Current()) publish();
        }

        internal SourceFilesProviderDelegate Bind(SourceFilesProviderDelegate previous)
        {
            previous = previous ?? SourceFilesProviders.DefaultSourceFilesProvider;
            return (file, operation) =>
            {
                if (Paths.Equals(FullPath(file), FileName))
                {
                    switch (operation)
                    {
                        case SourceFileOperation.GetText: return text;
                        case SourceFileOperation.Exists: return true;
                        case SourceFileOperation.GetLastWriteTime: return DateTime.MaxValue;
                        case SourceFileOperation.FileEncoding: return System.Text.Encoding.UTF8;
                    }
                }
                var value = previous(file, operation);
                if (operation == SourceFileOperation.GetText && value != null)
                    Track(file);
                return value;
            };
        }

        private bool Current()
        {
            if (FileName == null || generation != context || !Versions.TryGetValue(FileName, out var current) || version != current)
                return false;
            return ContextCurrent();
        }

        private bool ContextCurrent()
        {
            if (generation != context) return false;
            foreach (var file in dependencies.Keys)
                if (Versions.TryGetValue(file, out var changed) && changed > version)
                    return false;
            return true;
        }

        private bool DependenciesCurrent()
        {
            foreach (var pair in dependencies)
                if (File.GetLastWriteTimeUtc(pair.Key) != pair.Value) return false;
            return true;
        }

        internal bool Publish(SemanticHoverIndex index)
        {
            if (index == null)
            {
                Report("index-not-built");
                return false;
            }
            if (!DependenciesCurrent())
            {
                Report("dependencies-changed");
                return false;
            }
            lock (Gate)
            {
                if (!Current())
                {
                    Report("snapshot-outdated");
                    return false;
                }
                if (published != null) return false;
                Volatile.Write(ref published, index);
                Report("published", "entries=" + index.Count);
                return true;
            }
        }

        internal string Find(string file, string source, int offset)
        {
            var index = Index;
            if (index == null || !Paths.Equals(FileName, FullPath(file))) return null;
            var result = index.Find(offset);
            if (result == null || !string.Equals(text, source, StringComparison.Ordinal)) return null;
            if (!DependenciesCurrent()) return null;
            lock (Gate) return Current() ? result : null;
        }
    }
}
