using System.Xml;
using PascalABCCompiler;
using System.Xml.Linq;
using NuGet.Packaging;
using NuGet.Versioning;
using PascalABCNet.PackageServices;

namespace PascalABCNet.Build;

public sealed record ProjectDescription(string ProjectFile, string MainFile, string TargetFramework,
    string OutputType, string Platform, IReadOnlyList<PackageRequirement> PackageReferences)
{
    public string Directory => Path.GetDirectoryName(ProjectFile)!;
    public string Configuration { get; init; } = "Debug";
    public string AssemblyName { get; init; } = Path.GetFileNameWithoutExtension(MainFile);
    public string Name { get; init; } = Path.GetFileNameWithoutExtension(ProjectFile);
    public string BaseOutputPath { get; init; } = Path.Combine(Path.GetDirectoryName(ProjectFile)!, "bin");
    public string BaseIntermediateOutputPath { get; init; } = Path.Combine(Path.GetDirectoryName(ProjectFile)!, "obj");
    public IReadOnlyList<ProjectAssemblyReference> References { get; init; } = Array.Empty<ProjectAssemblyReference>();
    public IReadOnlyList<ProjectFileItem> Files { get; init; } = Array.Empty<ProjectFileItem>();
}

/// <summary>Editor membership only: this is not a Compile item and is never a source glob.</summary>
public sealed record ProjectFileItem(string FilePath);

public sealed class ProjectException(string message, string file, int line = 1, int column = 1) : Exception(message)
{
    public string File { get; } = file;
    public int Line { get; } = line;
    public int Column { get; } = column;
}

/// <summary>A deliberately small format, not an MSBuild XML evaluator.</summary>
public static class ProjectLoader
{
    public static ProjectDescription LoadProject(string file) => LoadProject(file, requireMainFile: true);

    internal static ProjectDescription LoadProject(string file, bool requireMainFile, string? configuration = null)
    {
        file = Path.GetFullPath(file);
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException e) { throw new ProjectException(e.Message, file, e.LineNumber, e.LinePosition); }
        var root = document.Root!;
        if (root.Name == "Project")
            Fail(root, "Это старый формат проекта. SDK ожидает PascalProject FormatVersion=\"1\"; автоматическая миграция не выполняется.");
        if (root.Name != "PascalProject") Fail(root, "Ожидается корень PascalProject.");
        Attributes(root, "FormatVersion");
        if ((string?)root.Attribute("FormatVersion") != "1") Fail(root, "Поддерживается только FormatVersion=\"1\".");
        var names = new[] { "MainFile", "TargetFramework", "OutputType", "Platform", "PackageReferences", "Configuration", "AssemblyName", "Name", "References", "Files", "BaseOutputPath", "BaseIntermediateOutputPath" };
        foreach (var child in root.Elements())
            if (!names.Contains(child.Name.ToString())) Fail(child, "Неизвестное поле: " + child.Name);
        foreach (var group in root.Elements().GroupBy(e => e.Name))
            if (group.Count() > 1) Fail(group.Last(), "Повторное поле: " + group.Key);
        if (root.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value))) Fail(root, "Неожиданный текст в PascalProject.");
        string Scalar(string name)
        {
            var element = root.Element(name);
            if (element == null) Fail(root, "Отсутствует поле " + name);
            Attributes(element!);
            if (element!.HasElements) Fail(element, "Поле " + name + " должно содержать строку.");
            if (string.IsNullOrWhiteSpace(element.Value)) Fail(element, "Пустое поле " + name);
            return element.Value.Trim();
        }
        string main = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, Scalar("MainFile")));
        string tfm = Scalar("TargetFramework"), type = Scalar("OutputType"), platform = Scalar("Platform");
        string selectedConfiguration = root.Element("Configuration") == null ? "Debug" : Scalar("Configuration");
        string assemblyName = root.Element("AssemblyName") == null ? Path.GetFileNameWithoutExtension(main) : Scalar("AssemblyName");
        // Validate XML values even if a command-line override was supplied.
        if (!IsConfiguration(selectedConfiguration)) Fail(root.Element("Configuration")!, "Configuration должна быть Debug или Release.");
        if (!IsAssemblyName(assemblyName)) Fail(root.Element("AssemblyName") ?? root.Element("MainFile")!, "AssemblyName должно быть безопасным именем файла без пути и расширения .exe/.dll/.pdb.");
        if (configuration != null)
        {
            if (!IsConfiguration(configuration)) Fail(root, "Configuration должна быть Debug или Release.");
            selectedConfiguration = configuration;
        }
        var packages = new List<PackageRequirement>();
        if (root.Element("PackageReferences") is { } references)
        {
            Attributes(references);
            if (references.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value))) Fail(references, "Неожиданный текст в PackageReferences.");
            foreach (var entry in references.Elements())
            {
                if (entry.Name != "PackageReference") Fail(entry, "Ожидается PackageReference.");
                Attributes(entry, "Include", "Version");
                if (entry.HasElements || !string.IsNullOrWhiteSpace(entry.Value)) Fail(entry, "PackageReference не должен содержать вложенные данные.");
                var id = ((string?)entry.Attribute("Include"))?.Trim() ?? "";
                var version = ((string?)entry.Attribute("Version"))?.Trim() ?? "";
                if (!PackageIdValidator.IsValidPackageId(id)) Fail(entry, "Некорректный Package ID: " + id);
                if (!NuGetVersion.TryParse(version, out var parsed)) Fail(entry, "Нужна точная версия пакета: " + version);
                version = parsed!.ToNormalizedString();
                var previous = packages.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                if (previous != null && previous.Version != version) Fail(entry, "Конфликт версий пакета " + id + ": " + previous.Version + " и " + version);
                if (previous == null) packages.Add(new PackageRequirement(id, version));
            }
        }
        string directory = Path.GetDirectoryName(file)!;
        string name = root.Element("Name") == null ? Path.GetFileNameWithoutExtension(file) : Scalar("Name");
        string outputBase = ProjectPaths.ResolveBase(directory, root.Element("BaseOutputPath") == null ? "bin" : Scalar("BaseOutputPath"), file);
        string intermediateBase = ProjectPaths.ResolveBase(directory, root.Element("BaseIntermediateOutputPath") == null ? "obj" : Scalar("BaseIntermediateOutputPath"), file);
        var dllReferences = new List<ProjectAssemblyReference>();
        foreach (var entry in Entries("References", "Reference"))
        {
            string path = InputPath(entry);
            if (!Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase)) Fail(entry, "Reference должен указывать на DLL-файл.");
            var location = (IXmlLineInfo)entry;
            if (!dllReferences.Any(r => ProjectPaths.Comparer.Equals(r.FilePath, path)))
                dllReferences.Add(new ProjectAssemblyReference(path, file, location.LineNumber, location.LinePosition));
        }
        var files = new List<ProjectFileItem> { new(main) };
        foreach (var entry in Entries("Files", "File"))
        {
            string path = InputPath(entry);
            if (!files.Any(f => ProjectPaths.Comparer.Equals(f.FilePath, path))) files.Add(new ProjectFileItem(path));
        }
        var project = new ProjectDescription(file, main, tfm, type, platform, packages)
        {
            Configuration = selectedConfiguration, AssemblyName = assemblyName, Name = name,
            BaseOutputPath = outputBase, BaseIntermediateOutputPath = intermediateBase,
            References = dllReferences.AsReadOnly(), Files = files.AsReadOnly()
        };
        ValidateProject(project, requireMainFile);
        return project;

        IEnumerable<XElement> Entries(string groupName, string entryName)
        {
            var group = root.Element(groupName);
            if (group == null) return [];
            Attributes(group);
            if (group.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value))) Fail(group, "Неожиданный текст в " + groupName);
            foreach (var entry in group.Elements())
            {
                if (entry.Name != entryName) Fail(entry, "Ожидается " + entryName);
                Attributes(entry, "Include");
                if (entry.HasElements || !string.IsNullOrWhiteSpace(entry.Value)) Fail(entry, "Вложенные данные не поддерживаются в " + entryName);
            }
            return group.Elements();
        }
        string InputPath(XElement entry)
        {
            string text = ((string?)entry.Attribute("Include"))?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(text) || text.IndexOfAny(['*', '?', '\0']) >= 0) Fail(entry, "Include должен быть буквальным путём к файлу, без glob.");
            string path = Path.GetFullPath(Path.Combine(directory, text.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
            if (System.IO.Directory.Exists(path)) Fail(entry, "Include должен указывать на файл, не каталог.");
            return path;
        }
        void Fail(XObject node, string message)
        {
            var location = (IXmlLineInfo)node;
            throw new ProjectException(message, file, location.LineNumber, location.LinePosition);
        }
        void Attributes(XElement element, params string[] allowed)
        {
            foreach (var attribute in element.Attributes())
                if (!allowed.Contains(attribute.Name.ToString())) Fail(attribute, "Неизвестный атрибут: " + attribute.Name);
        }
    }

    internal static bool IsConfiguration(string? configuration) => configuration is "Debug" or "Release";

    private static bool IsAssemblyName(string? name)
    {
        // Use portable Windows/Unix filename rules, not the current OS's permissive subset.
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120 || name != name.Trim() ||
            name.EndsWith('.') || name.Any(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c))) return false;
        if (new[] { ".exe", ".dll", ".pdb" }.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)) return false;
        string firstPart = name.Split('.')[0].ToUpperInvariant();
        return firstPart.Length != 0 && firstPart is not ("CON" or "PRN" or "AUX" or "NUL" or "CLOCK$") &&
            !(firstPart.Length == 4 && (firstPart.StartsWith("COM") || firstPart.StartsWith("LPT")) &&
              "123456789¹²³".Contains(firstPart[3]));
    }

    public static void ValidateProject(ProjectDescription project) => ValidateProject(project, requireMainFile: true);

    private static void ValidateProject(ProjectDescription project, bool requireMainFile)
    {
        void Require(bool condition, string message) { if (!condition) throw new ProjectException(message, project.ProjectFile); }
        Require(project.TargetFramework == "net10.0", "Прототип поддерживает только TargetFramework=net10.0.");
        Require(project.OutputType == "Exe", "Прототип поддерживает только OutputType=Exe.");
        Require(project.Platform == "Core", "Прототип поддерживает только Platform=Core.");
        Require(IsConfiguration(project.Configuration), "Configuration должна быть Debug или Release.");
        Require(IsAssemblyName(project.AssemblyName), "Некорректное AssemblyName: " + project.AssemblyName);
        Require(!string.IsNullOrWhiteSpace(project.Name) && project.Name.Length <= 120 && !project.Name.Any(char.IsControl), "Некорректное Name проекта.");
        ProjectPaths.ValidateLayout(project);
        foreach (var reference in project.References)
        {
            Require(Path.GetExtension(reference.FilePath).Equals(".dll", StringComparison.OrdinalIgnoreCase), "Reference должен указывать на DLL-файл.");
            if (requireMainFile && !File.Exists(reference.FilePath))
                throw new ProjectException("DLL-ссылка не найдена: " + reference.FilePath, reference.ProjectFile, reference.Line, reference.Column);
        }
        Require(Path.GetExtension(project.MainFile).Equals(".pas", StringComparison.OrdinalIgnoreCase), "MainFile должен быть файлом .pas.");
        if (requireMainFile)
            Require(File.Exists(project.MainFile), "Главный файл не найден: " + project.MainFile);
    }
}
