namespace PabcNuGet.Core;

internal static class InputGuard
{
    public static string Source(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
            throw new PabcNuGetException("Не указан источник: --source <url>.");
        return source;
    }

    public static string ApiKey(string? apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new PabcNuGetException("Не указан ApiKey: --api-key <key>.");
        return apiKey;
    }

    public static string Term(string? term)
    {
        if (string.IsNullOrWhiteSpace(term))
            throw new PabcNuGetException("Поисковый запрос не может быть пустым.");
        return term;
    }

    public static string PackageId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new PabcNuGetException("Не указан идентификатор пакета.");
        return id;
    }

    public static string ExistingFile(string? path, string message)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new PabcNuGetException($"{message}: {path}");

        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
            throw new PabcNuGetException($"{message}: {fullPath}");
        return fullPath;
    }

    public static string Rid(string? rid)
    {
        if (string.IsNullOrWhiteSpace(rid) || rid.Contains('/') || rid.Contains('\\') || rid is "." or "..")
            throw new PabcNuGetException($"Некорректный RID: {rid}");
        return rid;
    }
}
