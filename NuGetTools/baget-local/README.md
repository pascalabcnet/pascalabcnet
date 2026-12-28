# baget-local

Локальный NuGet v3-сервер BaGet без Docker: `http://127.0.0.1:5555/v3/index.json`,
ApiKey `PABC-LOCAL-KEY`. Исходники и данные сервера остаются **вне репозитория**;
в git хранятся только скрипты, документация и `SampleLib`.

## Требования

- Git (для первого клонирования BaGet).
- .NET SDK 10.
- Сеть для `git clone` и первого `dotnet restore`/publish.
- Windows x64 (self-contained publish BaGet).

## Первый запуск

```powershell
.\NuGetTools\baget-local\baget.ps1
```

Скрипт сам клонирует `https://github.com/loic-sharma/BaGet.git` во внешний каталог
`..\..\..\BaGet` (путь можно переопределить через `BAGET_HOME`; если каталога нет),
переключает его на зафиксированный commit
`5a8502ca4e3b21acd369d4a98c2529dac2d81cfe`, применяет
`NuGetTools\baget-local\baget.patch` при наличии и публикует self-contained BaGet в
`..\..\..\BaGetData\app`. Ручной `git clone` не нужен.

Данные (`baget.db`, `packages`, логи, PID) лежат в `..\..\..\BaGetData` и в git не
попадают; `.gitignore` для них не расширяется.

Остановка: `.\NuGetTools\baget-local\baget.ps1 -Stop`.

Полная инструкция: [../docs/baget-local.md](../docs/baget-local.md).
