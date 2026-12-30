namespace PascalABCNet.Build;

internal static class ProjectPaths
{
    public static StringComparer Comparer { get; } = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static bool Inside(string root, string path)
    {
        string relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(path));
        return relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !Path.IsPathRooted(relative);
    }

    public static string ResolveBase(string directory, string value, string projectFile)
    {
        string normalized = value.Replace('\\', '/');
        var parts = normalized.Split('/');
        if (string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value) ||
            parts.Any(p => p.Length == 0 || p.StartsWith('.') || p != p.Trim() || p.EndsWith('.') ||
                p.Any(c => char.IsControl(c) || "<>:\"|?*".Contains(c))))
            throw new ProjectException("Базовый каталог должен быть относительным путём внутри проекта, без . / .. / glob и скрытых каталогов: " + value, projectFile);
        foreach (string part in parts)
        {
            string stem = part.Split('.')[0].ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" ||
                (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && "123456789¹²³".Contains(stem[3])))
                throw new ProjectException("Недопустимое имя выходного каталога: " + part, projectFile);
        }
        return Path.GetFullPath(Path.Combine(directory, Path.Combine(parts)));
    }

    public static void ValidateLayout(ProjectDescription project)
    {
        // Model values are absolute; revalidate public models against the same relative-path policy.
        string output = ValidateBase(project.BaseOutputPath);
        string intermediate = ValidateBase(project.BaseIntermediateOutputPath);
        if (Inside(output, intermediate) || Inside(intermediate, output))
            throw new ProjectException("BaseOutputPath и BaseIntermediateOutputPath не должны совпадать или быть вложенными.", project.ProjectFile);
        foreach (string input in new[] { project.ProjectFile, project.MainFile }
            .Concat(project.References.Select(r => r.FilePath)).Concat(project.Files.Select(f => f.FilePath)))
            if (Inside(output, input) || Inside(intermediate, input))
                throw new ProjectException("Входной файл не должен находиться в дереве результатов: " + input, project.ProjectFile);

        string ValidateBase(string path)
        {
            string absolute = Path.GetFullPath(path);
            string relative = Path.GetRelativePath(project.Directory, absolute);
            return ResolveBase(project.Directory, relative, project.ProjectFile);
        }
    }
}
