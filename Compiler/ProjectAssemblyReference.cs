// Ермаков — начало: 2026-12-21 19:45:26 +03:00. DLL-ссылка нового SDK с происхождением.
#if PABCNET_MODERN
using System;

namespace PascalABCCompiler
{
    /// <summary>Opt-in project reference, processed by the ordinary reference provider.</summary>
    public sealed class ProjectAssemblyReference
    {
        public ProjectAssemblyReference(string filePath, string projectFile, int line = 1, int column = 1)
        {
            FilePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
            ProjectFile = projectFile ?? throw new ArgumentNullException(nameof(projectFile));
            Line = line;
            Column = column;
        }
        public string FilePath { get; }
        public string ProjectFile { get; }
        public int Line { get; }
        public int Column { get; }
    }
}
#endif
// Ермаков — конец: 2026-12-21 19:45:26 +03:00.
