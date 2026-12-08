using PabcNuGet.Cli;
using PabcNuGet.Core;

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

    try
    {
        return command.Name switch
        {
            "search" => await SearchAsync(command.Argument, command.Source),
            "versions" => await VersionsAsync(command.Argument, command.Source),
            "push" => await PushAsync(command.Argument, command.Source, command.ApiKey!),
            _ => await InfoAsync(command.Argument, command.Version, command.Source),
        };
    }
    catch (PabcNuGetException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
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
    var found = await PackageSearch.SearchAsync(term, source, 10);
    if (found.Count == 0)
    {
        Console.WriteLine($"Ничего не найдено по запросу «{term}».");
        return 0;
    }

    foreach (var package in found)
    {
        Console.WriteLine($"{package.Id} {package.Version}");
        Console.WriteLine($"  Authors: {package.Authors}");
        Console.WriteLine($"  Description: {package.Description}");
        Console.WriteLine($"  Dependencies: {FormatDependencies(package.Dependencies)}");
    }

    return 0;
}

static async Task<int> VersionsAsync(string id, string source)
{
    var versions = await PackageSearch.GetVersionsAsync(id, source);
    if (versions.Count == 0)
    {
        Console.WriteLine($"Пакет «{id}» не найден.");
        return 1;
    }

    foreach (var version in versions)
        Console.WriteLine(version);

    return 0;
}

static async Task<int> InfoAsync(string id, string? versionText, string source)
{
    var package = await PackageSearch.GetMetadataAsync(id, versionText, source);
    if (package is null)
    {
        Console.WriteLine(versionText is null
            ? $"Пакет «{id}» не найден."
            : $"Пакет «{id}» версии {versionText} не найден.");
        return 1;
    }

    Console.WriteLine($"ID: {package.Id}");
    Console.WriteLine($"Version: {package.Version}");
    Console.WriteLine($"Authors: {package.Authors}");
    Console.WriteLine($"Description: {package.Description}");
    Console.WriteLine($"Dependencies: {FormatDependencies(package.Dependencies)}");

    return 0;
}

static async Task<int> PushAsync(string packagePath, string source, string apiKey)
{
    await PackagePublisher.PushAsync(packagePath, source, apiKey);
    Console.WriteLine($"Опубликовано: {Path.GetFileName(packagePath)} → {source}");
    return 0;
}

static string FormatDependencies(IReadOnlyList<string> dependencies) =>
    dependencies.Count == 0 ? "нет" : string.Join("; ", dependencies);
