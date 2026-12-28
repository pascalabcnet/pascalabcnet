# Документация NuGetTools

Пользовательская документация утилит этапа 1: поиск и публикация пакетов, сборка
`.nupkg` из DLL, публичный C# API, локальный BaGet и демо.

## Инструменты

| Инструмент | Назначение | Документ |
|---|---|---|
| `PabcNuGet.Cli` | `search`, `versions`, `info`, `push` для NuGet v3 | [cli.md](cli.md) |
| `PabcNuGet.Packager` | DLL + native/content → `.nupkg` | [packager.md](packager.md) |
| `PabcNuGet.Core` | Публичная DLL-библиотека (C# API) | [core-api.md](core-api.md) |
| `baget-local` | Локальный сервер BaGet без Docker | [baget-local.md](baget-local.md) |
| `Demo` | Сквозные сценарии Chase и Caesar | [demo.md](demo.md) |

Архитектура и внутреннее устройство — в [nuget-infrastructure.md](../../docs/agent/nuget-infrastructure.md)
и [nupkg-structure.md](../../docs/agent/nupkg-structure.md). Решения и ограничения —
в [DECISIONS.md](../../docs/agent/DECISIONS.md). Restore и интеграция с компилятором —
в [NuGet/README.md](../../NuGet/README.md).

## Требования

- .NET SDK 10.
- NuGet.Client 7.9.0 (подключается через NuGet-пакеты проектов `NuGetTools`).
- Для демо — локальный BaGet (см. [baget-local.md](baget-local.md)) и собранный
  `bin-net10` с консольным компилятором `pabcnetcclear.exe`.
- Сеть нужна для примеров против nuget.org; локальные примеры работают с BaGet.

## Сборка

Из корня репозитория:

```powershell
dotnet build NuGetTools\PabcNuGet.slnx -c Release -v q --nologo
```

Ожидается `Сборка успешно завершена`, 0 предупреждений и 0 ошибок. Проекты `NuGetTools`
изолированы от корневого `Directory.Build.props`, флаг `PABCNET_LEGACY_ONLY=false` не нужен.

Бинарники после сборки:

```text
NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll
NuGetTools\PabcNuGet.Packager\bin\Release\net10.0\PabcNuGet.Packager.dll
NuGetTools\PabcNuGet.Core\bin\Release\net10.0\PabcNuGet.Core.dll
```

## Тесты

Все тесты — консольные assert-проверки; при успехе печатают `OK`.

```powershell
dotnet run --project NuGetTools\PabcNuGet.Cli.Tests\PabcNuGet.Cli.Tests.csproj -c Release -v q --nologo
dotnet run --project NuGetTools\PabcNuGet.Core.Tests\PabcNuGet.Core.Tests.csproj -c Release -v q --nologo
dotnet run --project NuGetTools\Demo\CaesarCipher.Tests\CaesarCipher.Tests.csproj -c Release -v q --nologo
dotnet run --project NuGetTools\Demo\ChaseCipher.Tests\ChaseCipher.Tests.csproj -c Release -v q --nologo
```

## С чего начать

- Найти пакет на nuget.org или в BaGet — [cli.md](cli.md).
- Упаковать свою DLL — [packager.md](packager.md).
- Использовать API из стороннего C#-кода — [core-api.md](core-api.md).
- Поднять локальный репозиторий — [baget-local.md](baget-local.md).
- Прогнать полный цикл одной командой — [demo.md](demo.md).
