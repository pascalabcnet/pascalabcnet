namespace PascalABCNet.Build;

/// <summary>Generated layout and guarded ownership of configurable output trees.</summary>
internal static class ProjectArtifacts
{
    private const string OwnershipFile = ".pabc-sdk-output";
    public static string OutputDirectory(ProjectDescription project) =>
        Path.Combine(project.BaseOutputPath, project.Configuration, project.TargetFramework);
    public static string IntermediateDirectory(ProjectDescription project) =>
        Path.Combine(project.BaseIntermediateOutputPath, project.Configuration, project.TargetFramework);
    public static string RestoreDirectory(ProjectDescription project) => Path.Combine(IntermediateDirectory(project), "restore");

    public static void ValidateForWrite(ProjectDescription project)
    {
        foreach (var target in Targets(project))
        {
            ValidateAncestors(target.Directory, project);
            if (target.Custom) ValidateOwnership(target.Directory, target.Identity, project, allowEmpty: true);
            ValidateTree(target.Directory, project);
        }
    }

    public static void EnsureIntermediate(ProjectDescription project) => Claim(project, Targets(project)[1]);
    public static void EnsureOutput(ProjectDescription project) => Claim(project, Targets(project)[0]);

    public static void Clean(ProjectDescription project, ICollection<string> deleted)
    {
        var targets = Targets(project);
        // Both trees are preflighted before any deletion; never follow symlinks/junctions.
        foreach (var target in targets)
        {
            ValidateAncestors(target.Directory, project);
            if (target.Custom) ValidateOwnership(target.Directory, target.Identity, project, allowEmpty: false);
            ValidateTree(target.Directory, project);
        }
        foreach (var target in targets)
        {
            if (!Directory.Exists(target.Directory)) continue;
            Directory.Delete(target.Directory, recursive: true);
            deleted.Add(target.Directory);
        }
    }

    private static Target[] Targets(ProjectDescription project) => [
        new(OutputDirectory(project), !ProjectPaths.Comparer.Equals(project.BaseOutputPath, Path.Combine(project.Directory, "bin")), Identity(project, "output")),
        new(IntermediateDirectory(project), !ProjectPaths.Comparer.Equals(project.BaseIntermediateOutputPath, Path.Combine(project.Directory, "obj")), Identity(project, "intermediate"))
    ];
    private static string Identity(ProjectDescription project, string kind) =>
        "PascalABC.NET SDK output v1\n" + Path.GetFullPath(project.ProjectFile) + "\n" + kind + "\n" + project.Configuration + "\n" + project.TargetFramework + "\n";

    private static void Claim(ProjectDescription project, Target target)
    {
        ValidateAncestors(target.Directory, project);
        ValidateTree(target.Directory, project);
        if (target.Custom) ValidateOwnership(target.Directory, target.Identity, project, allowEmpty: true);
        Directory.CreateDirectory(target.Directory);
        if (target.Custom)
        {
            string marker = Path.Combine(target.Directory, OwnershipFile);
            if (!File.Exists(marker))
            {
                // Do not overwrite a marker created by another client.
                using var writer = new StreamWriter(new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None));
                writer.Write(target.Identity);
            }
        }
    }

    private static void ValidateOwnership(string directory, string identity, ProjectDescription project, bool allowEmpty)
    {
        if (!Directory.Exists(directory)) return;
        string marker = Path.Combine(directory, OwnershipFile);
        CheckNotLink(marker, project.ProjectFile);
        if (File.Exists(marker) && File.ReadAllText(marker) == identity) return;
        if (allowEmpty && !Directory.EnumerateFileSystemEntries(directory).Any()) return;
        throw new ProjectException("Нестандартный каталог не принадлежит этому проекту/конфигурации: " + directory + ". Нужен корректный маркер " + OwnershipFile, project.ProjectFile);
    }

    private static void ValidateAncestors(string path, ProjectDescription project)
    {
        if (!ProjectPaths.Inside(project.Directory, path))
            throw new ProjectException("Каталог результатов вне проекта: " + path, project.ProjectFile);
        for (string? current = Path.GetFullPath(path); current != null; current = Path.GetDirectoryName(current))
        {
            CheckNotLink(current, project.ProjectFile);
            if (ProjectPaths.Comparer.Equals(current, Path.GetFullPath(project.Directory))) break;
        }
    }

    private static FileAttributes? CheckNotLink(string path, string projectFile)
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new ProjectException("SDK не изменяет каталоги с symlink/junction: " + path, projectFile);
        return attributes;
    }

    private static void ValidateTree(string path, ProjectDescription project)
    {
        var attributes = CheckNotLink(path, project.ProjectFile);
        if (attributes == null) return;
        if ((attributes.Value & FileAttributes.Directory) != 0)
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(path)) ValidateTree(entry, project);
        }
        else if (new[] { ".pas", ".inc", ".pcu", ".pabcproj" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            throw new ProjectException("Исходник или пользовательский PCU в каталоге результатов: " + path, project.ProjectFile);
    }
    private sealed record Target(string Directory, bool Custom, string Identity);
}
