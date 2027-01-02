using System.Net;
using NuGet.Common;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;

namespace PabcNuGet.Core;

public static class PackagePublisher
{
    public static async Task PushAsync(string nupkgPath, string source, string apiKey)
    {
        source = InputGuard.Source(source);
        apiKey = InputGuard.ApiKey(apiKey);
        var fullPath = InputGuard.ExistingFile(nupkgPath, "Файл не найден");

        var repository = Repository.Factory.GetCoreV3(source);
        var update = await repository.GetResourceAsync<PackageUpdateResource>();
        if (update is null)
            throw new PabcNuGetException($"Источник не поддерживает публикацию: {source}");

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
            throw new PabcNuGetException($"Не удалось опубликовать: {DescribePushError(ex)}", ex);
        }
    }

    internal static string DescribePushError(Exception ex)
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
}
