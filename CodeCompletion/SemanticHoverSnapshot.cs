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

        private static string FullPath(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            try { return Path.GetFullPath(file); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is IOException)
            {
                return null;
            }
        }

        internal SemanticHoverSnapshot(string file, string source)
        {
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
                if (file == null)
                {
                    context++;
                    Versions.Clear();
                }
                else if (FullPath(file) is string path)
                    Versions[path] = ++clock;
            }
        }

        internal void Track(string file)
        {
            var path = FullPath(file);
            if (path == null) return;
            if (!Paths.Equals(path, FileName) && !dependencies.ContainsKey(path))
                dependencies.Add(path, File.GetLastWriteTimeUtc(path));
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
