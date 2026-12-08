using System.Net;
using PabcNuGet.Core;

Check("неверный или отсутствующий ApiKey (401).",
    new HttpRequestException("x", null, HttpStatusCode.Unauthorized));
Check("доступ запрещён (403).",
    new HttpRequestException("x", null, HttpStatusCode.Forbidden));
Check("пакет уже существует (409).",
    new HttpRequestException("x", null, HttpStatusCode.Conflict));
Check("HTTP 500 (InternalServerError).",
    new HttpRequestException("x", null, HttpStatusCode.InternalServerError));
Check("boom", new Exception("boom"));
Check("пакет уже существует (409).",
    new InvalidOperationException("outer", new HttpRequestException("inner", null, HttpStatusCode.Conflict)));

CheckVersion("1.5.0", PackageSearch.SelectLatest(new[]
{
    Package("1.0.0"), Package("2.0.0-beta"), Package("1.5.0"),
}));
CheckVersion("2.0.0-beta", PackageSearch.SelectLatest(new[]
{
    Package("2.0.0-beta"), Package("1.0.0-beta"),
}));
CheckVersion(null, PackageSearch.SelectLatest(Array.Empty<PackageInfo>()));

Console.WriteLine("OK");

static PackageInfo Package(string version) =>
    new("X", version, "A", "D", Array.Empty<string>());

static void CheckVersion(string? expected, PackageInfo? package)
{
    if (package?.Version != expected)
        throw new InvalidOperationException($"Ожидалась версия «{expected}», получено «{package?.Version}».");
}

static void Check(string expected, Exception exception)
{
    var actual = PackagePublisher.DescribePushError(exception);
    if (actual != expected)
        throw new InvalidOperationException($"Ожидалось «{expected}», получено «{actual}».");
}
