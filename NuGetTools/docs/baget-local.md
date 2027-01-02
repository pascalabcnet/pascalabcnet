# Локальный BaGet без Docker

`NuGetTools/baget-local` поднимает локальный NuGet v3-сервер BaGet на
`http://127.0.0.1:5555/v3/index.json` с ApiKey `PABC-LOCAL-KEY`. Исходники BaGet и
данные сервера лежат **вне репозитория**; в git попадают только скрипты, документация,
`SampleLib` и опциональный `baget.patch`.

## Пути

| Что | Где | Переопределение |
|---|---|---|
| исходники BaGet | `..\..\..\BaGet` от `NuGetTools\baget-local` | `BAGET_HOME` |
| данные | `..\..\..\BaGetData` | `BAGET_DATA` |
| собранный сервер | `<данные>\app` | — |
| пакеты | `<данные>\packages` | — |
| SQLite | `<данные>\baget.db` | — |
| логи | `<данные>\baget.log`, `baget.err.log` | — |
| PID | `<данные>\baget.pid` | — |

## Bootstrap исходников

Нужны Git, .NET SDK 10 и сеть для первого `git clone`/`dotnet restore`. Если каталога
исходников нет (по умолчанию `..\..\..\BaGet`; путь можно задать `BAGET_HOME`),
`baget.ps1` сам выполняет:

1. `git clone https://github.com/loic-sharma/BaGet.git` во внешний путь;
2. `git checkout --detach 5a8502ca4e3b21acd369d4a98c2529dac2d81cfe`;
3. применяет `NuGetTools\baget-local\baget.patch`, если файл есть;
4. публикует self-contained `win-x64` в `<данные>\app`.

Ручной `git clone` не требуется. Upstream BaGet нацелен на EOL `netcoreapp3.1`, поэтому
публикация self-contained; конфликт `NU1605` в неиспользуемом Azure-провайдере
подавляется при publish.

## Запуск и остановка

Из корня репозитория:

```powershell
.\NuGetTools\baget-local\baget.ps1
```

Первый запуск собирает `BaGet.exe` в `<данные>\app` и стартует сервер:

```text
BaGet started (PID 18696).
  Index:  http://127.0.0.1:5555/v3/index.json
  ApiKey: PABC-LOCAL-KEY
```

Если сервер уже работает:

```text
BaGet is already running (PID 18696): http://127.0.0.1:5555/v3/index.json
```

Остановка (данные сохраняются):

```powershell
.\NuGetTools\baget-local\baget.ps1 -Stop
```

```text
BaGet stopped (PID 18696).
```

Если PID-файла нет — `BaGet is not running (no PID file).`; если процесс с PID уже не
BaGet — `PID ... is not BaGet; removing stale PID file.` Оба случая завершаются с кодом 0.

## Конфигурация

`baget.ps1` выставляет env-переменные перед стартом:

| Ключ | Значение |
|---|---|
| `ASPNETCORE_URLS` | `http://127.0.0.1:5555` |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ApiKey` | `PABC-LOCAL-KEY` |
| `Storage__Type` | `FileSystem` |
| `Storage__Path` | `<данные>` (BaGet сам добавляет `packages`) |
| `Database__Type` | `Sqlite` |
| `Database__ConnectionString` | `Data Source=<данные>\baget.db` |
| `Search__Type` | `Database` |

Сервер слушает только loopback. Ключ — общий локальный, не для продакшена.

## SampleLib и pack.ps1

`SampleLib` — минимальная `net10.0`-библиотека: PackageId `PabcNuGet.SampleLib`,
версия `1.0.0`, класс `PabcNuGet.SampleLib.SampleMath` с `Add(int, int)`.

```powershell
.\NuGetTools\baget-local\pack.ps1
```

Печатает путь к `NuGetTools\baget-local\out\PabcNuGet.SampleLib.1.0.0.nupkg`.

Публикация нашим CLI:

```powershell
dotnet NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll push `
  NuGetTools\baget-local\out\PabcNuGet.SampleLib.1.0.0.nupkg `
  --source http://127.0.0.1:5555/v3/index.json --api-key PABC-LOCAL-KEY
```

Или стандартным клиентом (локальный `http` требует `--allow-insecure-connections`):

```powershell
dotnet nuget push NuGetTools\baget-local\out\PabcNuGet.SampleLib.1.0.0.nupkg `
  -s http://127.0.0.1:5555/v3/index.json -k PABC-LOCAL-KEY --allow-insecure-connections
```

## Проверка

```powershell
(Invoke-RestMethod http://127.0.0.1:5555/v3/index.json).version
Invoke-RestMethod http://127.0.0.1:5555/v3/package/pabcnuget.samplelib/index.json
dotnet NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll versions PabcNuGet.SampleLib --source http://127.0.0.1:5555/v3/index.json
```

Ожидается `3.0.0`, список версий `1.0.0` и вывод CLI `1.0.0`. Flat container у BaGet —
`/v3/package/{id}/...` (не `/v3-flatcontainer`). Поиск: `/v3/search?q=SampleLib`.

## Перезапись версии

Повторная публикация той же версии возвращает 409. Варианты: поднять версию пакета или
остановить сервер, удалить `<данные>\baget.db` и `<данные>\packages`, запустить снова.
Данные вне репозитория, поэтому сброс не затрагивает git.

## Troubleshooting

- Порт 5555 занят — остановите другой процесс или измените `ASPNETCORE_URLS` в `baget.ps1`.
- Сервер не поднялся — смотрите `<данные>\baget.log` и `baget.err.log`; скрипт печатает хвост.
- Первый запуск долгий — идёт self-contained publish; последующие старты быстрые.
- `NU1605`/предупреждения `netcoreapp3.1` — ожидаемы для upstream BaGet; publish идёт с `NoWarn=NU1605`.
- Старый PID — `-Stop` сам удаляет stale PID-файл, если процесс не BaGet.
