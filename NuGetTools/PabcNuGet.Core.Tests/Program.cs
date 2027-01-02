using System.IO.Compression;
using System.Net;
using System.Xml.Linq;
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

Expect("Не указан источник: --source <url>.", () => InputGuard.Source(" "));
Expect("Не указан ApiKey: --api-key <key>.", () => InputGuard.ApiKey(""));
Expect("Поисковый запрос не может быть пустым.", () => InputGuard.Term(null));
Expect("Не указан идентификатор пакета.", () => InputGuard.PackageId(" "));
Expect("DLL не найдена: ", () => PackageFactory.CreatePackage(
    new PackRequest("", "X", "1.0.0", "A", "D")));
Expect("Файл не найден: ", () => PackagePublisher.PushAsync(
    "", "https://api.nuget.org/v3/index.json", "KEY").GetAwaiter().GetResult());
Expect("Не указан источник: --source <url>.", () => PackagePublisher.PushAsync(
    "x.nupkg", "", "KEY").GetAwaiter().GetResult());
Expect("Некорректный RID: ../x", () => InputGuard.Rid("../x"));
Expect("Некорректный RID: ", () => InputGuard.Rid(""));

var temp = Path.Combine(Path.GetTempPath(), "pabc-pack-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
var oldCurrentDirectory = Environment.CurrentDirectory;
try
{
    Environment.CurrentDirectory = temp;
    var dll = Path.Combine(temp, "lib.dll");
    var native = Path.Combine(temp, "native.dll");
    var content = Path.Combine(temp, "content.txt");
    File.WriteAllText(dll, "");
    File.WriteAllText(native, "");
    File.WriteAllText(content, "");

    var duplicateDir = Path.Combine(temp, "duplicate");
    Directory.CreateDirectory(duplicateDir);
    var duplicateNative = Path.Combine(duplicateDir, "native.dll");
    File.WriteAllText(duplicateNative, "");
    Expect("Дублирующийся путь в пакете: runtimes/win-x64/native/native.dll",
        () => PackageFactory.CreatePackage(new PackRequest(
            dll, "PabcNuGet.DuplicateTest", "1.0.0", "A", "D", "net10.0",
            new[] { new NativeFile(native, "win-x64"), new NativeFile(duplicateNative, "win-x64") })));

    var nupkg = PackageFactory.CreatePackage(new PackRequest(
        dll, "PabcNuGet.TestPackage", "1.0.0", "A", "D", "net8.0",
        new[] { new NativeFile(native, "win-x64") },
        new[] { content }));

    using var archive = ZipFile.OpenRead(nupkg);
    var names = archive.Entries.Select(entry => entry.FullName).ToHashSet();
    foreach (var expected in new[]
             {
                 "lib/net8.0/lib.dll",
                 "runtimes/win-x64/native/native.dll",
                 "contentFiles/any/any/content.txt",
             })
    {
        if (!names.Contains(expected))
            throw new InvalidOperationException($"В пакете нет «{expected}».");
    }

    var nuspec = archive.Entries.Single(entry => entry.FullName.EndsWith(".nuspec", StringComparison.Ordinal));
    using var nuspecStream = nuspec.Open();
    var document = XDocument.Load(nuspecStream);
    var ns = document.Root!.GetDefaultNamespace();
    var contentFiles = document.Descendants(ns + "contentFiles").Elements(ns + "files").Single();
    if ((string?)contentFiles.Attribute("include") != "contentFiles/any/any/content.txt"
        || (string?)contentFiles.Attribute("buildAction") != "None"
        || (string?)contentFiles.Attribute("copyToOutput") != "true")
        throw new InvalidOperationException("contentFiles в nuspec описаны неверно.");
}
finally
{
    Environment.CurrentDirectory = oldCurrentDirectory;
    Directory.Delete(temp, true);
}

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

static void Expect(string expected, Action action)
{
    try
    {
        action();
    }
    catch (PabcNuGetException ex)
    {
        if (ex.Message != expected)
            throw new InvalidOperationException($"Ожидалось «{expected}», получено «{ex.Message}».");
        return;
    }

    throw new InvalidOperationException($"Ожидалось исключение «{expected}».");
}
