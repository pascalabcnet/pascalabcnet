# PabcNuGet.Core — публичный C# API

`NuGetTools/PabcNuGet.Core` — classlib `net10.0` (DLL), которую можно использовать из
стороннего C#-кода. Вся работа с NuGet.Protocol/Packaging и тексты ошибок находятся здесь;
CLI и Packager — только парсинг аргументов и печать.

Сборка: `dotnet build NuGetTools\PabcNuGet.slnx -c Release -v q --nologo`.
Готовый файл: `NuGetTools\PabcNuGet.Core\bin\Release\net10.0\PabcNuGet.Core.dll`.

## Модели

```csharp
namespace PabcNuGet.Core;

public sealed record PackageInfo(
    string Id, string Version, string Authors, string? Description,
    IReadOnlyList<string> Dependencies);

public sealed record NativeFile(string Path, string Rid);

public sealed record PackRequest(
    string DllPath, string Id, string Version, string Author, string Description,
    string TargetFramework = "net10.0",
    IReadOnlyList<NativeFile>? NativeFiles = null,
    IReadOnlyList<string>? ContentFiles = null);

public sealed class PabcNuGetException : Exception
{
    public PabcNuGetException(string message);
    public PabcNuGetException(string message, Exception innerException);
}
```

`PackageInfo.Dependencies` — плоский список строк `id range` (как печатает CLI).
`NativeFile.Rid` применяется к конкретному native-файлу; `ContentFiles` — пути к файлам.

## PackageSearch

```csharp
public static class PackageSearch
{
    public static Task<IReadOnlyList<PackageInfo>> SearchAsync(string term, string source, int take);
    public static Task<IReadOnlyList<string>> GetVersionsAsync(string id, string source);
    public static Task<PackageInfo?> GetMetadataAsync(string id, string? version, string source);
}
```

- `SearchAsync` — поиск без prerelease, `take` пакетов; пустой результат — пустой список.
- `GetVersionsAsync` — нормализованные версии, новые сверху, включая prerelease.
- `GetMetadataAsync` — `version == null`: последняя стабильная, иначе последняя prerelease;
  с версией — точное совпадение. Не найдено — `null`.
- Зависимости только отображаются, транзитивно не разрешаются; пакет не скачивается.

## PackageFactory и PackagePublisher

```csharp
public static class PackageFactory
{
    public static string CreatePackage(PackRequest request);
}

public static class PackagePublisher
{
    public static Task PushAsync(string nupkgPath, string source, string apiKey);
}
```

`CreatePackage` возвращает полный путь к `<Id>.<normalized version>.nupkg` в текущем
каталоге. `PushAsync` публикует через `PackageUpdateResource.Push`; для `http` на
loopback (`127.0.0.1`/`localhost`) автоматически включает `allowInsecureConnections`.
`CancellationToken` в API пока нет — решение отложено до GUI/долгих операций
([DECISIONS.md](../../docs/agent/DECISIONS.md)).

## Валидация

Ошибки — `PabcNuGetException` с готовым текстом; CLI печатает его как есть.

| Вход | Проверка / сообщение |
|---|---|
| `source` | пустой → `Не указан источник: --source <url>.` |
| `apiKey` | пустой → `Не указан ApiKey: --api-key <key>.` |
| `term` | пустой → `Поисковый запрос не может быть пустым.` |
| `id` | пустой → `Не указан идентификатор пакета.` |
| `version` в `GetMetadataAsync` | `Некорректная версия: {version}` |
| `DllPath` / `nupkgPath` / native / content | нет файла → `DLL не найдена: ...`, `Файл не найден: ...`, `Нативный файл не найден: ...`, `Content-файл не найден: ...` |
| `version` в `PackRequest` | `некорректная версия: {version}` |
| `Id` в `PackRequest` | `некорректный PackageId: {id}` |
| author/description | `author и description не могут быть пустыми.` |
| `Rid` | пустой, с `/`/`\`, `.` или `..` → `Некорректный RID: {rid}` |
| дубликат целевого пути | `Дублирующийся путь в пакете: {path}` |

Ошибки публикации: 401 → `неверный или отсутствующий ApiKey (401).`,
403 → `доступ запрещён (403).`, 409 → `пакет уже существует (409).`; общий текст —
`Не удалось опубликовать: ...`. «Не найдено» в поиске/версиях — `null`/пустой список,
а не исключение.

## Пример внешнего приложения

`Consumer.csproj` ссылается на готовый DLL, без ProjectReference:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="PabcNuGet.Core">
      <HintPath>D:\work\pascalabcnet-NuGet-\NuGetTools\PabcNuGet.Core\bin\Release\net10.0\PabcNuGet.Core.dll</HintPath>
    </Reference>
  </ItemGroup>
</Project>
```

```csharp
using PabcNuGet.Core;

var versions = await PackageSearch.GetVersionsAsync(
    "Newtonsoft.Json", "https://api.nuget.org/v3/index.json");
Console.WriteLine(versions[0]);

var info = await PackageSearch.GetMetadataAsync(
    "Newtonsoft.Json", "13.0.3", "https://api.nuget.org/v3/index.json");
Console.WriteLine($"{info?.Id} {info?.Version}");

var request = new PackRequest(
    "MyLibrary.dll", "My.Package", "1.0.0", "Author", "Description",
    NativeFiles: new[] { new NativeFile("native.dll", "win-x64") },
    ContentFiles: new[] { "content.txt" });
var path = PackageFactory.CreatePackage(request);
await PackagePublisher.PushAsync(path, "http://127.0.0.1:5555/v3/index.json", "PABC-LOCAL-KEY");
```

Сборка проверена: `dotnet build Consumer.csproj -c Release -v q --nologo` → 0 ошибок.
Путь в `HintPath` и имена файлов в примере условные — подставьте свои.
Публичный API использует только BCL-типы, поэтому `Core.dll` достаточно для компиляции.
Для запуска сетевых вызовов рядом с приложением нужны зависимости Core
(`NuGet.Protocol`, `NuGet.Packaging` и др.) — проще скопировать содержимое
`NuGetTools\PabcNuGet.Core\bin\Release\net10.0\` или подключить Core через NuGet-пакет.
