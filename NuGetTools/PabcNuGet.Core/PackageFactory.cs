using NuGet.Packaging;
using NuGet.Versioning;

namespace PabcNuGet.Core;

public static class PackageFactory
{
    public static string CreatePackage(PackRequest request)
    {
        var dllPath = InputGuard.ExistingFile(request.DllPath, "DLL не найдена");

        if (!NuGetVersion.TryParse(request.Version, out var version))
            throw new PabcNuGetException($"некорректная версия: {request.Version}");

        if (!PackageIdValidator.IsValidPackageId(request.Id))
            throw new PabcNuGetException($"некорректный PackageId: {request.Id}");

        if (string.IsNullOrWhiteSpace(request.Author) || string.IsNullOrWhiteSpace(request.Description))
            throw new PabcNuGetException("author и description не могут быть пустыми.");

        var builder = new PackageBuilder();
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void AddFile(string sourcePath, string targetPath)
        {
            if (!targets.Add(targetPath))
                throw new PabcNuGetException($"Дублирующийся путь в пакете: {targetPath}");
            builder.Files.Add(new PhysicalPackageFile
            {
                SourcePath = sourcePath,
                TargetPath = targetPath,
            });
        }

        var contentEntries = new List<ManifestContentFiles>();
        foreach (var contentPath in request.ContentFiles ?? Array.Empty<string>())
        {
            var fullPath = InputGuard.ExistingFile(contentPath, "Content-файл не найден");
            var targetPath = $"contentFiles/any/any/{Path.GetFileName(fullPath)}";
            contentEntries.Add(new ManifestContentFiles
            {
                Include = targetPath,
                BuildAction = "None",
                CopyToOutput = "true",
            });
            AddFile(fullPath, targetPath);
        }

        var metadata = new ManifestMetadata
        {
            Id = request.Id,
            Version = version,
            Authors = new[] { request.Author },
            Description = request.Description,
        };
        if (contentEntries.Count > 0)
            metadata.ContentFiles = contentEntries;
        builder.Populate(metadata);

        AddFile(dllPath, $"lib/{request.TargetFramework}/{Path.GetFileName(dllPath)}");
        foreach (var native in request.NativeFiles ?? Array.Empty<NativeFile>())
        {
            var fullPath = InputGuard.ExistingFile(native.Path, "Нативный файл не найден");
            var rid = InputGuard.Rid(native.Rid);
            AddFile(fullPath, $"runtimes/{rid}/native/{Path.GetFileName(fullPath)}");
        }

        var nupkgPath = Path.Combine(Environment.CurrentDirectory,
            $"{request.Id}.{version.ToNormalizedString()}.nupkg");
        using var output = File.Create(nupkgPath);
        builder.Save(output);

        return nupkgPath;
    }
}
