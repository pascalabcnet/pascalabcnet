// Ермаков — начало: 2026-12-14 18:55:33 +03:00. Новый файл интеграции SDK с компилятором.
#if PABCNET_MODERN
using System;
using System.Collections.Generic;
using PascalABCNet.PackageServices;

namespace PascalABCCompiler
{
    /// <summary>Opt-in input from a project build. Ordinary compilation leaves this null.</summary>
    public sealed class ProjectPackageContext
    {
        public ProjectPackageContext(ResolvedPackageGraph graph, IReadOnlyList<PackageRequirement> requirements, string projectFile,
            IReadOnlyDictionary<string, ProjectPackageOrigin> origins = null)
        {
            Graph = graph ?? throw new ArgumentNullException(nameof(graph));
            Requirements = new List<PackageRequirement>(requirements ?? throw new ArgumentNullException(nameof(requirements))).AsReadOnly();
            ProjectFile = projectFile ?? throw new ArgumentNullException(nameof(projectFile));
            Origins = new System.Collections.ObjectModel.ReadOnlyDictionary<string, ProjectPackageOrigin>(
                new Dictionary<string, ProjectPackageOrigin>(origins ?? new Dictionary<string, ProjectPackageOrigin>(), StringComparer.OrdinalIgnoreCase));
        }
        public ResolvedPackageGraph Graph { get; }
        public IReadOnlyList<PackageRequirement> Requirements { get; }
        public string ProjectFile { get; }
        public IReadOnlyDictionary<string, ProjectPackageOrigin> Origins { get; }
    }

    public sealed class ProjectPackageOrigin
    {
        public ProjectPackageOrigin(string file, int line, int column) { File = file; Line = line; Column = column; }
        public string File { get; }
        public int Line { get; }
        public int Column { get; }
    }
}
#endif
// Ермаков — конец: 2026-12-14 18:55:33 +03:00.
