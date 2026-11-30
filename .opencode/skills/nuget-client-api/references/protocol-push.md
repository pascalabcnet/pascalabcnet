# Публикация пакета — NuGet.Protocol 7.9.0

- Версия: NuGet.Protocol 7.9.0 (net8.0)
- Дата: 2026-11-30
- Источники: XML-доки `~/.nuget/packages/nuget.protocol/7.9.0/lib/net8.0/NuGet.Protocol.xml`,
  reflection по `NuGet.Protocol.dll` 7.9.0. Пример скомпилирован под net10.0.

Ресурс: `NuGet.Protocol.Core.Types.PackageUpdateResource`.
Пространства имён: `NuGet.Protocol`, `NuGet.Protocol.Core.Types`, `NuGet.Common`.

## Получение ресурса

```csharp
var repository = Repository.Factory.GetCoreV3("http://localhost:5000/v3/index.json");
var update = await repository.GetResourceAsync<PackageUpdateResource>(cancellationToken);
```

`PackageUpdateResource` реализует `INuGetResource`; публичный конструктор
`(string source, HttpSource httpSource)` нужен только для ручной подмены транспорта.

## Сигнатуры Push

```csharp
// 1) без параметра небезопасных источников
Task Push(IList<string> packagePaths, string symbolSource, int timeoutInSecond,
    bool disableBuffering, Func<string, string> getApiKey, Func<string, string> getSymbolApiKey,
    bool noServiceEndpoint, bool skipDuplicate,
    SymbolPackageUpdateResourceV3 symbolPackageUpdateResource, ILogger log);

// 2) с разрешением http-источника (нужно для локального BaGet по http)
Task Push(IList<string> packagePaths, string symbolSource, int timeoutInSecond,
    bool disableBuffering, Func<string, string> getApiKey, Func<string, string> getSymbolApiKey,
    bool noServiceEndpoint, bool skipDuplicate,
    SymbolPackageUpdateResourceV3 symbolPackageUpdateResource,
    bool allowInsecureConnections, ILogger log);

// 3) только пакеты, с symbols .snupkg
Task PushAsync(IList<string> packagePaths, string symbolSource, int timeoutInSecond,
    bool disableBuffering, Func<string, string> getApiKey, Func<string, string> getSymbolApiKey,
    bool noServiceEndpoint, bool skipDuplicate, bool allowSnupkg,
    bool allowInsecureConnections, ILogger log);
```

У overload'ов нет значений по умолчанию — передавать все аргументы (удобно named arguments).

`Delete(...)` (2 перегрузки) удаляет/снимает пакет:
`packageId, packageVersion, getApiKey, confirm, noServiceEndpoint[, allowInsecureConnections], log`.

Свойство `ISettings Settings { get; set; }` — настройки NuGet (прокси, источники); обычно не нужно.

## Параметры Push

| Параметр | Значение |
|---|---|
| `packagePaths` | пути к `.nupkg` (можно несколько) |
| `symbolSource` | URL symbol-сервера или `null` |
| `timeoutInSecond` | таймаут HTTP, обычно `300` |
| `disableBuffering` | `false`; `true` — потоковая передача без буфера |
| `getApiKey` | `source => apiKey`; ключ уходит в заголовок `X-NuGet-ApiKey` |
| `getSymbolApiKey` | `source => apiKey` или `_ => null` |
| `noServiceEndpoint` | `false` — искать endpoint в service index (`/v3/index.json`) |
| `skipDuplicate` | `true` — 409 Conflict считать успехом |
| `symbolPackageUpdateResource` | `null`, если symbols не публикуются |
| `allowInsecureConnections` | `true` только для `http://localhost` и тестовых серверов |
| `log` | `NullLogger.Instance` или свой `ILogger` |

## Минимальный рабочий пример

```csharp
using NuGet.Common;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;

var repository = Repository.Factory.GetCoreV3("http://localhost:5000/v3/index.json");
var update = await repository.GetResourceAsync<PackageUpdateResource>()
    ?? throw new InvalidOperationException("Источник не поддерживает push.");

await update.Push(
    packagePaths: new[] { @"D:\pkg\MyLibrary.1.0.0.nupkg" },
    symbolSource: null,
    timeoutInSecond: 300,
    disableBuffering: false,
    getApiKey: _ => "NUGET-SERVER-API-KEY",
    getSymbolApiKey: _ => null,
    noServiceEndpoint: false,
    skipDuplicate: true,
    symbolPackageUpdateResource: null,
    allowInsecureConnections: true,          // локальный BaGet по http
    log: NullLogger.Instance);
```

Для HTTPS-источника (nuget.org) использовать первую перегрузку без
`allowInsecureConnections` либо передать `allowInsecureConnections: false`.

## Ошибки и поведение

- 409 Conflict при `skipDuplicate: false` → исключение; при `true` — пакет уже есть, это успех.
- 401/403 — неверный или отсутствующий API key.
- `noServiceEndpoint: true` — push напрямую на URL, без чтения service index; для BaGet не требуется.
- `allowInsecureConnections` в 7.9.0 обязателен: без `true` http-источник отклоняется.
- Push синхронно блокирует поток — в async-коде вызывать из Task или использовать `PushAsync`
  (у `PushAsync` нет `symbolPackageUpdateResource`, есть `allowSnupkg`).

## Проверка альтернативой CLI

```powershell
dotnet nuget push MyLibrary.1.0.0.nupkg `
  -s http://localhost:5000/v3/index.json `
  -k NUGET-SERVER-API-KEY
```

Тот же протокол: PUT в `PackagePublish` endpoint, заголовок `X-NuGet-ApiKey`, multipart `.nupkg`.
См. `baget.md` для запуска сервера и настройки ключа.