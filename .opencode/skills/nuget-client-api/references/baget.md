# Локальный NuGet-сервер BaGet

- Версия: документация BaGet `main` (github.com/loic-sharma/BaGet), прочитана 2026-11-30
- Источники: `readme.md`, `docs/installation/local.md`, `docs/installation/docker.md`,
  `docs/configuration.md`, `mkdocs.yml` (репозиторий `main`)
- Дата: 2026-11-30

BaGet — лёгкий NuGet-сервер (и symbol-сервер) на ASP.NET Core. Для этапа 1 достаточно
локального запуска: push → download → версии → поиск по HTTP.

## Запуск без Docker (release)

1. Установить .NET SDK.
2. Скачать и распаковать [последний release](https://github.com/loic-sharma/BaGet/releases).
3. Запустить:

```powershell
dotnet BaGet.dll
```

4. Открыть `http://localhost:5000/`.

Порт по умолчанию — **5000**. Конфигурация — `appsettings.json` рядом с `BaGet.dll`.

## Запуск в Docker

`baget.env`:

```text
ApiKey=NUGET-SERVER-API-KEY

Storage__Type=FileSystem
Storage__Path=/var/baget/packages
Database__Type=Sqlite
Database__ConnectionString=Data Source=/var/baget/baget.db
Search__Type=Database
```

Создать рядом папку `baget-data` (состояние сервера) и запустить:

```powershell
docker pull loicsharma/baget
docker run --rm --name nuget-server -p 5555:80 --env-file baget.env `
  -v "${PWD}/baget-data:/var/baget" loicsharma/baget:latest
```

Внутри контейнера порт **80**, наружу проброшен **5555**: `http://localhost:5555/`.

## Конфигурация (`appsettings.json`)

```json
{
  "ApiKey": "NUGET-SERVER-API-KEY",
  "Storage": { "Type": "FileSystem", "Path": "packages" },
  "Database": { "Type": "Sqlite", "ConnectionString": "Data Source=baget.db" },
  "Search": { "Type": "Database" }
}
```

- `ApiKey` — ключ, обязательный для push. Без него сервер принимает push без авторизации.
- `Storage__Type` = `FileSystem` (есть и облачные варианты: Azure, AWS, GCP, Aliyun).
- `Database__Type`: `Sqlite`, `SqlServer`, `MySql`, `PostgreSql`, `AzureTable`.
- `Search__Type` = `Database` — поиск по индексу БД.
- `AllowPackageOverwrites: true` — разрешить перезапись существующей версии (по умолчанию отказ).
- `PackageDeletionBehavior: "HardDelete"` — физическое удаление вместо unlist.
- `Mirror.Enabled` + `Mirror.PackageSource` — read-through кеш с nuget.org (не нужно для этапа 1).

Переменные окружения используют `__` как разделитель вложенности:
`Database__ConnectionString`, `Storage__Path`.

## Service index и источники

V3-источник: `http://localhost:5000/v3/index.json` (Docker: `...:5555/...`).

Проверка, что сервер жив:

```powershell
Invoke-RestMethod http://localhost:5000/v3/index.json | Select-Object -ExpandProperty resources
```

Регистрация источника:

```powershell
dotnet nuget add source http://localhost:5000/v3/index.json -n baget
```

Если CLI отказывается работать по http, разрешить незащищённый источник в `NuGet.Config`:

```xml
<packageSources>
  <add key="baget" value="http://localhost:5000/v3/index.json" allowInsecureConnections="true" />
</packageSources>
```

## Push

```powershell
dotnet nuget push MyLibrary.1.0.0.nupkg `
  -s http://localhost:5000/v3/index.json `
  -k NUGET-SERVER-API-KEY
```

Через API (NuGet.Protocol 7.9.0) — см. `protocol-push.md`; для http обязателен
`allowInsecureConnections: true`.

Повторный push той же версии отклоняется (409), если не включён `AllowPackageOverwrites`.

## Проверка после push

```powershell
# поиск
Invoke-RestMethod "http://localhost:5000/v3/search?q=MyLibrary"

# версии пакета (flat container; URL берётся из ресурса PackageBaseAddress
# сервис-индекса, у BaGet это /v3/package, а не /v3-flatcontainer)
Invoke-RestMethod "http://localhost:5000/v3/package/mylibrary/index.json"

# скачивание
Invoke-WebRequest "http://localhost:5000/v3/package/mylibrary/1.0.0/mylibrary.1.0.0.nupkg" `
  -OutFile MyLibrary.1.0.0.downloaded.nupkg
```

Для restore из программы достаточно добавить тот же V3-источник в `NuGet.Config`;
BaGet отдаёт стандартные registration/flat-container ресурсы.

## Symbol server

URL символов: `http://localhost:5000/api/download/symbols` (Docker — порт 5555).
Для этапа 1 не требуется: публикуются только `.nupkg`, без `.snupkg`.

## Замечания

- Репозиторий upstream застрял на `netcoreapp3.1` (EOL, последний коммит 2023).
  SDK 10 его собирает; запуск — self-contained publish, чтобы не ставить runtime 3.1:
  `dotnet publish src/BaGet/BaGet.csproj -c Release -r win-x64 --self-contained true -p:NoWarn=NU1605`.
  `NU1605` — конфликт неиспользуемого Azure-провайдера.
- Flat container у BaGet — `/v3/package/{id}/...` (ресурс `PackageBaseAddress`
  в сервис-индексе); `/v3-flatcontainer` не обслуживается.
- Состояние (пакеты + SQLite) лежит в `Storage.Path` и `Database.ConnectionString` —
  при Docker это том `baget-data`. `Storage.Path` — корень: BaGet сам добавляет
  подпапку `packages`.
- `ApiKey` — общий секрет, не пользователь и не токен; заголовок `X-NuGet-ApiKey`.
- Проверка «пакет появился» должна идти через API (`/v3/search`, flat-container),
  а не только по коду ответа push.