using NuGet.Packaging;
using NuGet.Versioning;

namespace PabcNuGet.Core;

public static class PackageFactory
{
    public static string CreatePackage(PackRequest request)
    {
        var dllPath = Path.GetFullPath(request.DllPath);
        if (!File.Exists(dllPath))
            throw new PabcNuGetException($"DLL не найдена: {dllPath}");

        if (!NuGetVersion.TryParse(request.Version, out var version))
            throw new PabcNuGetException($"некорректная версия: {request.Version}");

        if (!PackageIdValidator.IsValidPackageId(request.Id))
            throw new PabcNuGetException($"некорректный PackageId: {request.Id}");

        if (string.IsNullOrWhiteSpace(request.Author) || string.IsNullOrWhiteSpace(request.Description))
            throw new PabcNuGetException("author и description не могут быть пустыми.");

        var builder = new PackageBuilder();
        builder.Populate(new ManifestMetadata
        {
            Id = request.Id,
            Version = version,
            Authors = new[] { request.Author },
            Description = request.Description,
        });
        builder.Files.Add(new PhysicalPackageFile
        {
            SourcePath = dllPath,
            TargetPath = $"lib/{request.TargetFramework}/{Path.GetFileName(dllPath)}",
        });

        var nupkgPath = Path.Combine(Environment.CurrentDirectory,
            $"{request.Id}.{version.ToNormalizedString()}.nupkg");
        using var output = File.Create(nupkgPath);
        builder.Save(output);

        return nupkgPath;
    }
}
