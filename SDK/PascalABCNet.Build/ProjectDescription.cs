using System.Xml;
using System.Xml.Linq;
using NuGet.Packaging;
using NuGet.Versioning;
using PascalABCNet.PackageServices;

namespace PascalABCNet.Build;

public sealed record ProjectDescription(string ProjectFile, string MainFile, string TargetFramework,
    string OutputType, string Platform, IReadOnlyList<PackageRequirement> PackageReferences)
{
    public string Directory => Path.GetDirectoryName(ProjectFile)!;
}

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

    internal static ProjectDescription LoadProject(string file, bool requireMainFile)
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
        var names = new[] { "MainFile", "TargetFramework", "OutputType", "Platform", "PackageReferences" };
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
        var project = new ProjectDescription(file, main, tfm, type, platform, packages);
        ValidateProject(project, requireMainFile);
        return project;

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

    public static void ValidateProject(ProjectDescription project) => ValidateProject(project, requireMainFile: true);

    private static void ValidateProject(ProjectDescription project, bool requireMainFile)
    {
        void Require(bool condition, string message) { if (!condition) throw new ProjectException(message, project.ProjectFile); }
        Require(project.TargetFramework == "net10.0", "Прототип поддерживает только TargetFramework=net10.0.");
        Require(project.OutputType == "Exe", "Прототип поддерживает только OutputType=Exe.");
        Require(project.Platform == "Core", "Прототип поддерживает только Platform=Core.");
        Require(Path.GetExtension(project.MainFile).Equals(".pas", StringComparison.OrdinalIgnoreCase), "MainFile должен быть файлом .pas.");
        if (requireMainFile)
            Require(File.Exists(project.MainFile), "Главный файл не найден: " + project.MainFile);
    }
}
