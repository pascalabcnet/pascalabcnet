using NuGet.Common;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;
using NuGet.Versioning;

namespace PabcNuGet.Core;

public static class PackageSearch
{
    public static async Task<IReadOnlyList<PackageInfo>> SearchAsync(string term, string source, int take)
    {
        term = InputGuard.Term(term);
        source = InputGuard.Source(source);
        var repository = Repository.Factory.GetCoreV3(source);
        var search = await repository.GetResourceAsync<PackageSearchResource>();
        if (search is null)
            throw new PabcNuGetException($"Источник не поддерживает поиск: {source}");

        var found = await search.SearchAsync(term, new SearchFilter(includePrerelease: false),
            0, take, NullLogger.Instance, CancellationToken.None);

        return found.Select(ToPackageInfo).ToList();
    }

    public static async Task<IReadOnlyList<string>> GetVersionsAsync(string id, string source)
    {
        id = InputGuard.PackageId(id);
        source = InputGuard.Source(source);
        var repository = Repository.Factory.GetCoreV3(source);
        var find = await repository.GetResourceAsync<FindPackageByIdResource>();
        if (find is null)
            throw new PabcNuGetException($"Источник не поддерживает загрузку пакетов: {source}");

        using var cache = new SourceCacheContext();
        List<NuGetVersion> versions;
        try
        {
            versions = (await find.GetAllVersionsAsync(id, cache, NullLogger.Instance,
                CancellationToken.None)).OrderByDescending(v => v).ToList();
        }
        catch (FatalProtocolException ex)
        {
            throw new PabcNuGetException($"Не удалось получить версии пакета «{id}»: {ex.Message}", ex);
        }

        return versions.Select(v => v.ToNormalizedString()).ToList();
    }

    public static async Task<PackageInfo?> GetMetadataAsync(string id, string? version, string source)
    {
        id = InputGuard.PackageId(id);
        source = InputGuard.Source(source);
        var repository = Repository.Factory.GetCoreV3(source);
        var metadata = await repository.GetResourceAsync<PackageMetadataResource>();
        if (metadata is null)
            throw new PabcNuGetException($"Источник не поддерживает метаданные: {source}");

        using var cache = new SourceCacheContext();
        try
        {
            if (version is null)
            {
                var all = await metadata.GetMetadataAsync(id, true, false, cache,
                    NullLogger.Instance, CancellationToken.None);
                // Последняя стабильная; если стабильных нет — последняя prerelease.
                return SelectLatest(all.Select(ToPackageInfo));
            }

            if (!NuGetVersion.TryParse(version, out var parsed))
                throw new PabcNuGetException($"Некорректная версия: {version}");

            var package = await metadata.GetMetadataAsync(new PackageIdentity(id, parsed), cache,
                NullLogger.Instance, CancellationToken.None);
            return package is null ? null : ToPackageInfo(package);
        }
        catch (FatalProtocolException ex)
        {
            throw new PabcNuGetException($"Не удалось получить пакет «{id}»: {ex.Message}", ex);
        }
    }

    internal static PackageInfo? SelectLatest(IEnumerable<PackageInfo> packages)
    {
        var versions = packages
            .Select(package => (Package: package, Version: NuGetVersion.Parse(package.Version)))
            .ToList();

        return versions
            .Where(item => !item.Version.IsPrerelease)
            .OrderByDescending(item => item.Version)
            .Select(item => item.Package)
            .FirstOrDefault()
            ?? versions
            .OrderByDescending(item => item.Version)
            .Select(item => item.Package)
            .FirstOrDefault();
    }

    private static PackageInfo ToPackageInfo(IPackageSearchMetadata package) => new(
        package.Identity.Id,
        package.Identity.Version.ToNormalizedString(),
        package.Authors,
        package.Description,
        FormatDependencies(package.DependencySets));

    private static IReadOnlyList<string> FormatDependencies(IEnumerable<PackageDependencyGroup>? groups)
    {
        if (groups is null)
            return Array.Empty<string>();

        return groups
            .SelectMany(group => group.Packages)
            .Select(dependency => dependency.VersionRange is null
                ? dependency.Id
                : $"{dependency.Id} {dependency.VersionRange}")
            .Distinct()
            .ToList();
    }
}
