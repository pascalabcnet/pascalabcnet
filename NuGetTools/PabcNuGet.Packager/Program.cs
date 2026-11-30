using NuGet.Packaging;
using NuGet.Versioning;

try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch (IOException) { }

if (args.Length < 5 || args.Length > 6)
{
    Console.WriteLine("Использование: PabcNuGet.Packager <dll> <packageId> <version> <author> <description> [targetFramework]");
    Console.WriteLine("  targetFramework по умолчанию: net10.0");
    return 1;
}

var dllPath = Path.GetFullPath(args[0]);
var packageId = args[1];
var versionText = args[2];
var author = args[3];
var description = args[4];
var targetFramework = args.Length > 5 ? args[5] : "net10.0";

if (!File.Exists(dllPath))
{
    Console.Error.WriteLine($"Ошибка: DLL не найдена: {dllPath}");
    return 1;
}

if (!NuGetVersion.TryParse(versionText, out var version))
{
    Console.Error.WriteLine($"Ошибка: некорректная версия: {versionText}");
    return 1;
}

if (!PackageIdValidator.IsValidPackageId(packageId))
{
    Console.Error.WriteLine($"Ошибка: некорректный PackageId: {packageId}");
    return 1;
}

if (string.IsNullOrWhiteSpace(author) || string.IsNullOrWhiteSpace(description))
{
    Console.Error.WriteLine("Ошибка: author и description не могут быть пустыми.");
    return 1;
}

try
{
    var builder = new PackageBuilder();
    builder.Populate(new ManifestMetadata
    {
        Id = packageId,
        Version = version,
        Authors = new[] { author },
        Description = description,
    });
    builder.Files.Add(new PhysicalPackageFile
    {
        SourcePath = dllPath,
        TargetPath = $"lib/{targetFramework}/{Path.GetFileName(dllPath)}",
    });

    var nupkgPath = Path.Combine(Environment.CurrentDirectory, $"{packageId}.{version.ToNormalizedString()}.nupkg");
    using (var output = File.Create(nupkgPath))
    {
        builder.Save(output);
    }

    Console.WriteLine(nupkgPath);
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Ошибка: {ex.Message}");
    return 1;
}