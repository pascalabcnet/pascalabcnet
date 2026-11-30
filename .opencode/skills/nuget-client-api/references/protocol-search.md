# Поиск, версии и метаданные пакетов — NuGet.Protocol 7.9.0

- Версия: NuGet.Protocol / NuGet.Versioning 7.9.0 (net8.0)
- Дата: 2026-11-30
- Источники: XML-доки `~/.nuget/packages/nuget.protocol/7.9.0/lib/net8.0/NuGet.Protocol.xml`,
  reflection по `NuGet.Protocol.dll` 7.9.0, рабочий код `NuGet/PascalABCNet.PackageServices/PackageDiscoveryService.cs`.
- Примеры скомпилированы под net10.0 (проверено).

Пространства имён: `NuGet.Protocol`, `NuGet.Protocol.Core.Types`, `NuGet.Configuration`,
`NuGet.Versioning`, `NuGet.Common`.

## Получение ресурса

```csharp
var repository = Repository.Factory.GetCoreV3("https://api.nuget.org/v3/index.json");
// или с именем источника:
var repository = Repository.Factory.GetCoreV3(new PackageSource("https://api.nuget.org/v3/index.json", "nuget.org"));
var search = await repository.GetResourceAsync<PackageSearchResource>(cancellationToken);
```

`GetResourceAsync<T>()` возвращает `null`, если источник не поддерживает ресурс — проверять.
`Repository.Factory` — `RepositoryFactory`, метод `GetCoreV3(string)` / `GetCoreV3(PackageSource)`.

## PackageSearchResource

```csharp
Task<IEnumerable<IPackageSearchMetadata>> SearchAsync(
    string searchTerm, SearchFilter filters, int skip, int take,
    ILogger log, CancellationToken cancellationToken);
bool SupportsPackageTypeFiltering { get; }   // только get
```

`SearchFilter`:

```csharp
SearchFilter(bool includePrerelease);
SearchFilter(bool includePrerelease, SearchFilterType? filter);
bool IncludePrerelease { get; }
bool IncludeDelisted { get; set; }
string PackageType { get; set; }
IEnumerable<string> SupportedFrameworks { get; set; }
SearchOrderBy? OrderBy { get; set; }
```

`IPackageSearchMetadata` (основное):

```csharp
PackageIdentity Identity { get; }        // Id + NuGetVersion
string Title, Description, Summary, Tags, Authors, Owners, Language;
long? DownloadCount { get; }
DateTimeOffset? Published { get; }
bool IsListed, PrefixReserved, RequireLicenseAcceptance;
Uri IconUrl, LicenseUrl, ProjectUrl, ReadmeUrl, ReportAbuseUrl, PackageDetailsUrl;
string ReadmeFileUrl;
LicenseMetadata LicenseMetadata { get; }
IEnumerable<PackageVulnerabilityMetadata> Vulnerabilities { get; }
IEnumerable<PackageDependencyGroup> DependencySets { get; }
Task<IEnumerable<VersionInfo>> GetVersionsAsync();
Task<PackageDeprecationMetadata> GetDeprecationMetadataAsync();
```

## FindPackageByIdResource

```csharp
Task<IEnumerable<NuGetVersion>> GetAllVersionsAsync(string id, SourceCacheContext cacheContext,
    ILogger logger, CancellationToken cancellationToken);
Task<bool> DoesPackageExistAsync(string id, NuGetVersion version, SourceCacheContext cacheContext,
    ILogger logger, CancellationToken cancellationToken);
Task<bool> CopyNupkgToStreamAsync(string id, NuGetVersion version, Stream destination,
    SourceCacheContext cacheContext, ILogger logger, CancellationToken cancellationToken);
Task<FindPackageByIdDependencyInfo> GetDependencyInfoAsync(string id, NuGetVersion version,
    SourceCacheContext cacheContext, ILogger logger, CancellationToken cancellationToken);
Task<IPackageDownloader> GetPackageDownloaderAsync(PackageIdentity packageIdentity,
    SourceCacheContext cacheContext, ILogger logger, CancellationToken cancellationToken);
```

`DoesPackageExistAsync(string, NuGetVersion, ...)` — имя без `s`: `Exists` нет.

## PackageMetadataResource

```csharp
Task<IEnumerable<IPackageSearchMetadata>> GetMetadataAsync(string packageId,
    bool includePrerelease, bool includeUnlisted, SourceCacheContext sourceCacheContext,
    ILogger log, CancellationToken token);
Task<IPackageSearchMetadata> GetMetadataAsync(PackageIdentity package,
    SourceCacheContext sourceCacheContext, ILogger log, CancellationToken token);
```

Версия-специфичный `GetMetadataAsync(PackageIdentity, ...)` возвращает `null`, если пакета нет.

## Минимальные рабочие примеры

### Поиск

```csharp
using NuGet.Common;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;

var repository = Repository.Factory.GetCoreV3("https://api.nuget.org/v3/index.json");
var search = await repository.GetResourceAsync<PackageSearchResource>();
if (search is null) throw new InvalidOperationException("Источник не поддерживает поиск.");

var found = await search.SearchAsync("newtonsoft", new SearchFilter(includePrerelease: false),
    0, 20, NullLogger.Instance, CancellationToken.None);
foreach (var item in found)
{
    var version = item.Identity.Version;   // NuGetVersion
    Console.WriteLine($"{item.Identity.Id} {version.ToNormalizedString()} | {item.Description}");
}
```

### Все версии

```csharp
using NuGet.Versioning;

var byId = await repository.GetResourceAsync<FindPackageByIdResource>();
using var cache = new SourceCacheContext();      // IDisposable
var versions = await byId.GetAllVersionsAsync("Newtonsoft.Json", cache,
    NullLogger.Instance, CancellationToken.None);
foreach (var version in versions.OrderByDescending(v => v))
{
    if (!version.IsPrerelease)
        Console.WriteLine(version.ToNormalizedString());
}
```

### Метаданные версии + зависимости

```csharp
using NuGet.Packaging.Core;

var metadata = await repository.GetResourceAsync<PackageMetadataResource>();
var identity = new PackageIdentity("Newtonsoft.Json", NuGetVersion.Parse("13.0.3"));
var item = await metadata.GetMetadataAsync(identity, cache, NullLogger.Instance, CancellationToken.None);

foreach (var group in item.DependencySets)   // PackageDependencyGroup
{
    Console.WriteLine(group.TargetFramework);   // NuGet.Frameworks.NuGetFramework
    foreach (var dependency in group.Packages)
        Console.WriteLine($"  {dependency.Id} {dependency.VersionRange}");
}
```

## Замечания

- Prerelease отсекается на стороне клиента: `SearchFilter(includePrerelease: false)` плюс проверка
  `version.IsPrerelease`; сервер может вернуть prerelease в общем списке.
- `SourceCacheContext` создавать на одну операцию и освобождать; при необходимости
  `cache.NoCache = true`, чтобы не читать HTTP-кеш.
- `NullLogger.Instance` — тихий логгер; для диагностики передать свой `ILogger`.
- Источники перечислять из `NuGet.Configuration`/`ISettings`, а не хардкодить: см.
  `RestoreEnvironment.Resolve` в `PackageDiscoveryService.cs`.
- Ошибки одного источника не должны ронять весь поиск: накапливать и бросать
  `IOException(..., inner)` только если не ответил ни один (так сделано в `PackageDiscoveryService`).