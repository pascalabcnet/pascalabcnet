using PabcNuGet.Cli;

Check(CliParser.Parse(["search", "Bogus"], out _),
    "search", "Bogus", CliParser.DefaultSource, null, null);

Check(CliParser.Parse(["versions", "Newtonsoft.Json", "--source", "http://localhost:5000/v3/index.json"], out _),
    "versions", "Newtonsoft.Json", "http://localhost:5000/v3/index.json", null, null);

Check(CliParser.Parse(["info", "X", "--version", "1.2.3"], out _),
    "info", "X", CliParser.DefaultSource, "1.2.3", null);

Check(CliParser.Parse(["push", "a.nupkg", "--source", "http://127.0.0.1:5555/v3/index.json", "--api-key", "KEY"], out _),
    "push", "a.nupkg", "http://127.0.0.1:5555/v3/index.json", null, "KEY");

ExpectError(CliParser.Parse(["push", "a.nupkg", "--api-key", "KEY"], out var error), error, "Не указан источник");
ExpectError(CliParser.Parse(["push", "a.nupkg", "--source", "http://127.0.0.1:5555/v3/index.json"], out error), error, "Не указан ApiKey");
ExpectError(CliParser.Parse(["search", "x", "--bogus"], out error), error, "Неизвестный");
ExpectError(CliParser.Parse(["search"], out error), error, "Неверное число");
ExpectError(CliParser.Parse(["unknown", "x"], out error), error, "Неизвестная команда");

Console.WriteLine("OK");

static void Check(CliCommand? command, string name, string argument, string source, string? version, string? apiKey)
{
    if (command is null
        || command.Name != name
        || command.Argument != argument
        || command.Source != source
        || command.Version != version
        || command.ApiKey != apiKey)
    {
        throw new InvalidOperationException($"Разбор аргументов не совпал: {command}");
    }
}

static void ExpectError(CliCommand? command, string? error, string fragment)
{
    if (command is not null || error is null || !error.Contains(fragment))
        throw new InvalidOperationException($"Ожидалась ошибка «{fragment}», получено: {error}");
}