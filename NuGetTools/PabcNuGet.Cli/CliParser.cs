namespace PabcNuGet.Cli;

public sealed record CliCommand(string Name, string Argument, string Source, string? Version, string? ApiKey);

public static class CliParser
{
    public const string DefaultSource = "https://api.nuget.org/v3/index.json";

    public static CliCommand? Parse(string[] args, out string? error)
    {
        error = null;
        if (args.Length == 0)
            return null;

        string command = args[0];
        string? source = null;
        string? version = null;
        string? apiKey = null;
        var positional = new List<string>();

        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--source" when i + 1 < args.Length:
                    source = args[++i];
                    break;
                case "--version" when i + 1 < args.Length:
                    version = args[++i];
                    break;
                case "--api-key" when i + 1 < args.Length:
                    apiKey = args[++i];
                    break;
                case var flag when flag.StartsWith("--"):
                    error = $"Неизвестный или неполный параметр: {flag}";
                    return null;
                default:
                    positional.Add(args[i]);
                    break;
            }
        }

        if (command is not ("search" or "versions" or "info" or "push"))
        {
            error = $"Неизвестная команда: {command}";
            return null;
        }

        if (command == "push" && source is null)
        {
            error = "Не указан источник: --source <url>.";
            return null;
        }

        if (command == "push" && string.IsNullOrWhiteSpace(apiKey))
        {
            error = "Не указан ApiKey: --api-key <key>.";
            return null;
        }

        if (positional.Count != 1)
        {
            error = "Неверное число аргументов.";
            return null;
        }

        return new CliCommand(command, positional[0], source ?? DefaultSource, version, apiKey);
    }
}