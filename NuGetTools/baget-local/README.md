# Локальный NuGet-сервер BaGet

Тестовый BaGet без Docker: сервер и его данные лежат **рядом** с репозиторием,
в репозиторий не коммитятся.

| что | путь по умолчанию | переменная |
|---|---|---|
| исходники сервера | `..\..\..\BaGet` | `BAGET_HOME` |
| данные (БД, пакеты, логи, сборка) | `..\..\..\BaGetData` | `BAGET_DATA` |

## Требования

- .NET SDK 10 и `git`;
- PowerShell 7 или Windows PowerShell 5.1.

## Первый запуск

```powershell
git clone --depth 1 https://github.com/loic-sharma/BaGet.git ..\..\..\BaGet
.\baget.ps1
```

При первом запуске скрипт делает `dotnet publish` (self-contained) в
`BaGetData\app`, затем стартует сервер и ждёт `v3/index.json`. Повторный
запуск использует готовую сборку.

- индекс: `http://127.0.0.1:5555/v3/index.json`
- ApiKey: `PABC-LOCAL-KEY`

Остановка:

```powershell
.\baget.ps1 -Stop
```

## Конфигурация

Ключи официальной документации BaGet передаются через переменные окружения
(`__` — разделитель вложенности), данные остаются на локальном диске:

| переменная | значение |
|---|---|
| `ASPNETCORE_URLS` | `http://127.0.0.1:5555` |
| `ApiKey` | `PABC-LOCAL-KEY` |
| `Storage__Type` | `FileSystem` |
| `Storage__Path` | `BaGetData` (пакеты окажутся в `BaGetData\packages`) |
| `Database__Type` | `Sqlite` |
| `Database__ConnectionString` | `Data Source=BaGetData\baget.db` |
| `Search__Type` | `Database` |

Состояние сервера: `BaGetData\packages` и `BaGetData\baget.db`; логи —
`BaGetData\baget.log`, `BaGetData\baget.err.log`.

BaGet upstream застрял на netcoreapp3.1 (EOL), поэтому скрипт публикует его
self-contained; `NU1605` подавлен из-за неиспользуемого Azure-провайдера.
Версия пакета в этом источнике не перезаписывается: остановите сервер, удалите
`BaGetData\baget.db` и папку `BaGetData\packages`, затем запустите снова (или поднимите версию).

## Сборка тестового пакета

```powershell
.\pack.ps1
# NuGetTools\baget-local\out\PabcNuGet.SampleLib.1.0.0.nupkg
```

Библиотека — `SampleLib` (net10.0, одна функция `SampleMath.Add`).

## Публикация

```powershell
dotnet nuget push .\out\PabcNuGet.SampleLib.1.0.0.nupkg `
  -s http://127.0.0.1:5555/v3/index.json `
  -k PABC-LOCAL-KEY --allow-insecure-connections
```

## Проверка

```powershell
# индекс и flat container
Invoke-RestMethod http://127.0.0.1:5555/v3/index.json | Select-Object -ExpandProperty resources
Invoke-RestMethod http://127.0.0.1:5555/v3/package/pabcnuget.samplelib/index.json

# наш CLI
dotnet run --project ..\PabcNuGet.Cli -c Release -- versions PabcNuGet.SampleLib `
  --source http://127.0.0.1:5555/v3/index.json
dotnet run --project ..\PabcNuGet.Cli -c Release -- search SampleLib `
  --source http://127.0.0.1:5555/v3/index.json
```

Установка из этого источника: проект с `PackageReference` и `NuGet.Config`,
где `<clear />` и единственный источник BaGet с
`allowInsecureConnections="true"`, затем `dotnet restore`.