using System.Net;
using NuGet.Common;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;
using NuGet.Versioning;
using PabcNuGet.Cli;

try
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
}
catch (IOException)
{
    // Перенаправленный вывод без консоли — кодировку задать нельзя.
}

try
{
    return await RunAsync(args);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Ошибка: {ex.Message}");
    return 1;
}

static async Task<int> RunAsync(string[] args)
{
    var command = CliParser.Parse(args, out var error);
    if (command is null)
    {
        if (error is not null)
            Console.Error.WriteLine(error);
        PrintUsage();
        return 1;
    }

    return command.Name switch
    {
        "search" => await SearchAsync(command.Argument, command.Source),
        "versions" => await VersionsAsync(command.Argument, command.Source),
        "push" => await PushAsync(command.Argument, command.Source, command.ApiKey!),
        _ => await InfoAsync(command.Argument, command.Version, command.Source),
    };
}

static void PrintUsage()
{
    Console.WriteLine("""
        Поиск пакетов NuGet.

          search <term> [--source <url>]    топ-10 пакетов
          versions <id> [--source <url>]    все версии, новые сверху
          info <id> [--version <v>]         сведения о пакете
          push <nupkg> --source <url> --api-key <key>   публикация пакета

        Источник по умолчанию: https://api.nuget.org/v3/index.json
        """);
}

static async Task<int> SearchAsync(string term, string source)
{
    var repository = Repository.Factory.GetCoreV3(source);
    var search = await repository.GetResourceAsync<PackageSearchResource>();
    if (search is null)
    {
        Console.Error.WriteLine($"Источник не поддерживает поиск: {source}");
        return 1;
    }

    var found = (await search.SearchAsync(term, new SearchFilter(includePrerelease: false),
        0, 10, NullLogger.Instance, CancellationToken.None)).ToList();
    if (found.Count == 0)
    {
        Console.WriteLine($"Ничего не найдено по запросу «{term}».");
        return 0;
    }

    foreach (var package in found)
    {
        Console.WriteLine($"{package.Identity.Id} {package.Identity.Version.ToNormalizedString()}");
        Console.WriteLine($"  Authors: {package.Authors}");
        Console.WriteLine($"  Description: {package.Description}");
        Console.WriteLine($"  Dependencies: {FormatDependencies(package.DependencySets)}");
    }

    return 0;
}

static async Task<int> VersionsAsync(string id, string source)
{
    var repository = Repository.Factory.GetCoreV3(source);
    var find = await repository.GetResourceAsync<FindPackageByIdResource>();
    if (find is null)
    {
        Console.Error.WriteLine($"Источник не поддерживает загрузку пакетов: {source}");
        return 1;
    }

    using var cache = new SourceCacheContext();
    List<NuGetVersion> versions;
    try
    {
        versions = (await find.GetAllVersionsAsync(id, cache, NullLogger.Instance,
            CancellationToken.None)).OrderByDescending(v => v).ToList();
    }
    catch (FatalProtocolException ex)
    {
        Console.Error.WriteLine($"Не удалось получить версии пакета «{id}»: {ex.Message}");
        return 1;
    }

    if (versions.Count == 0)
    {
        Console.WriteLine($"Пакет «{id}» не найден.");
        return 1;
    }

    foreach (var version in versions)
        Console.WriteLine(version.ToNormalizedString());

    return 0;
}

static async Task<int> InfoAsync(string id, string? versionText, string source)
{
    var repository = Repository.Factory.GetCoreV3(source);
    var metadata = await repository.GetResourceAsync<PackageMetadataResource>();
    if (metadata is null)
    {
        Console.Error.WriteLine($"Источник не поддерживает метаданные: {source}");
        return 1;
    }

    using var cache = new SourceCacheContext();
    IPackageSearchMetadata? package;
    try
    {
        if (versionText is null)
        {
            var all = (await metadata.GetMetadataAsync(id, true, false, cache,
                NullLogger.Instance, CancellationToken.None)).ToList();
            // Последняя стабильная; если стабильных нет — последняя prerelease.
            package = all.Where(p => !p.Identity.Version.IsPrerelease)
                .OrderByDescending(p => p.Identity.Version)
                .FirstOrDefault()
                ?? all.OrderByDescending(p => p.Identity.Version).FirstOrDefault();
        }
        else
        {
            if (!NuGetVersion.TryParse(versionText, out var version))
            {
                Console.Error.WriteLine($"Некорректная версия: {versionText}");
                return 1;
            }

            package = await metadata.GetMetadataAsync(new PackageIdentity(id, version), cache,
                NullLogger.Instance, CancellationToken.None);
        }
    }
    catch (FatalProtocolException ex)
    {
        Console.Error.WriteLine($"Не удалось получить пакет «{id}»: {ex.Message}");
        return 1;
    }

    if (package is null)
    {
        Console.WriteLine(versionText is null
            ? $"Пакет «{id}» не найден."
            : $"Пакет «{id}» версии {versionText} не найден.");
        return 1;
    }

    Console.WriteLine($"ID: {package.Identity.Id}");
    Console.WriteLine($"Version: {package.Identity.Version.ToNormalizedString()}");
    Console.WriteLine($"Authors: {package.Authors}");
    Console.WriteLine($"Description: {package.Description}");
    Console.WriteLine($"Dependencies: {FormatDependencies(package.DependencySets)}");

    return 0;
}

static async Task<int> PushAsync(string packagePath, string source, string apiKey)
{
    var fullPath = Path.GetFullPath(packagePath);
    if (!File.Exists(fullPath))
    {
        Console.Error.WriteLine($"Файл не найден: {fullPath}");
        return 1;
    }

    var repository = Repository.Factory.GetCoreV3(source);
    var update = await repository.GetResourceAsync<PackageUpdateResource>();
    if (update is null)
    {
        Console.Error.WriteLine($"Источник не поддерживает публикацию: {source}");
        return 1;
    }

    var allowInsecure = Uri.TryCreate(source, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttp
        && uri.IsLoopback;

    try
    {
        await update.Push(
            packagePaths: new[] { fullPath },
            symbolSource: null,
            timeoutInSecond: 300,
            disableBuffering: false,
            getApiKey: _ => apiKey,
            getSymbolApiKey: _ => null!,
            noServiceEndpoint: false,
            skipDuplicate: false,
            symbolPackageUpdateResource: null,
            allowInsecureConnections: allowInsecure,
            log: NullLogger.Instance);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Не удалось опубликовать: {DescribePushError(ex)}");
        return 1;
    }

    Console.WriteLine($"Опубликовано: {Path.GetFileName(fullPath)} → {source}");
    return 0;
}

static string DescribePushError(Exception ex)
{
    for (Exception? current = ex; current is not null; current = current.InnerException)
    {
        if (current is HttpRequestException { StatusCode: { } status })
        {
            return status switch
            {
                HttpStatusCode.Unauthorized => "неверный или отсутствующий ApiKey (401).",
                HttpStatusCode.Forbidden => "доступ запрещён (403).",
                HttpStatusCode.Conflict => "пакет уже существует (409).",
                _ => $"HTTP {(int)status} ({status}).",
            };
        }
    }

    return ex.Message;
}

static string FormatDependencies(IEnumerable<PackageDependencyGroup> groups)
{
    var dependencies = groups
        .SelectMany(group => group.Packages)
        .Select(dependency => dependency.VersionRange is null
            ? dependency.Id
            : $"{dependency.Id} {dependency.VersionRange}")
        .Distinct()
        .ToList();

    return dependencies.Count == 0 ? "нет" : string.Join("; ", dependencies);
}