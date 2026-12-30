#if PABCNET_MODERN
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PascalABCCompiler.NetHelper;
using PascalABCCompiler.SyntaxTree;
using SemanticDirective = PascalABCCompiler.TreeRealization.compiler_directive;

namespace CodeCompletion
{
    // Recognize an expanded WPF directive in both the editor and semantic PCU readers.
    internal sealed class WpfReferenceIndex
    {
        private static readonly Lazy<WpfReferenceIndex> Shared = new(() => new WpfReferenceIndex());
        private readonly IReadOnlyList<string> paths = NetCoreSystemReferences.GetPlatformAssemblyPaths("wpf");
        private readonly HashSet<string> roots = new(StringComparer.OrdinalIgnoreCase)
        {
            "PresentationFramework.dll", "PresentationCore.dll", "WindowsBase.dll", "System.Xaml.dll"
        };

        internal static WpfReferenceIndex Select(List<compilation_unit> units)
        {
            if (!OperatingSystem.IsWindows() || !units.Any(unit => unit.compiler_directives?.Any(d =>
                string.Equals(d.Name?.text, "platform", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(d.Directive?.text, "wpf", StringComparison.OrdinalIgnoreCase)) == true))
                return null;

            var index = Shared.Value;
            foreach (var unit in units)
                if (unit.file_name.EndsWith(".pcu", StringComparison.OrdinalIgnoreCase))
                    index.RemoveGenerated(unit.compiler_directives, d => d.Name.text, d => d.Directive.text, false);
            return index;
        }

        internal void Filter(List<SemanticDirective> directives) =>
            RemoveGenerated(directives, d => d.name, d => d.directive, true);

        // A PCU stores generated references as plain directives. Only strip an
        // intact platform expansion, never individual user references or packages.
        private void RemoveGenerated<T>(List<T> directives, Func<T, string> key, Func<T, string> value,
            bool keepRoots)
        {
            if (directives == null || directives.Count <= paths.Count || !directives.Any(d => string.Equals(key(d), "platform", StringComparison.OrdinalIgnoreCase)
                && string.Equals(value(d), "wpf", StringComparison.OrdinalIgnoreCase))) return;
            string first = @"%GAC%\" + Path.GetFileName(paths[0]);
            int start = directives.FindIndex(d => string.Equals(value(d), first, StringComparison.OrdinalIgnoreCase));
            if (start < 0 || start + paths.Count > directives.Count) return;
            for (int i = 0; i < paths.Count; i++)
            {
                var d = directives[start + i];
                // NormalizeDirectives rewrites these facades before saving a PCU.
                string fileName = Path.GetFileName(paths[i]);
                string actual = value(d);
                bool normalized = fileName == "mscorlib.dll" && actual == @"%GAC%\System.Private.CoreLib.dll" ||
                    fileName == "System.dll" && actual == @"%GAC%\System.Runtime.dll";
                if (!string.Equals(key(d), "reference", StringComparison.OrdinalIgnoreCase) ||
                    !normalized && !string.Equals(actual, @"%GAC%\" + fileName, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            for (int i = paths.Count - 1; i >= 0; i--)
                if (!keepRoots || !roots.Contains(Path.GetFileName(paths[i]))) directives.RemoveAt(start + i);
        }
    }
}
#endif
