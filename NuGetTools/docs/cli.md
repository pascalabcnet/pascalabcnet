# PabcNuGet.Cli

Консольный клиент NuGet v3: поиск, список версий, метаданные и публикация.
Тонкий фронтенд над `PabcNuGet.Core`; логика и ошибки — в Core.

Запуск из корня репозитория:

```powershell
dotnet NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll <команда> ...
```

## Команды и флаги

| Команда | Назначение |
|---|---|
| `search <term>` | первые 10 пакетов по запросу (без prerelease) |
| `versions <id>` | все версии пакета, новые сверху, включая prerelease |
| `info <id>` | сведения о пакете; без `--version` — последняя стабильная, иначе последняя prerelease |
| `push <nupkg>` | публикация пакета; нужны `--source` и `--api-key` |

| Флаг | Где | Значение |
|---|---|---|
| `--source <url>` | все команды | источник; по умолчанию `https://api.nuget.org/v3/index.json`; для `push` обязателен |
| `--version <v>` | `info` | конкретная версия |
| `--api-key <key>` | `push` | ключ; обязателен, не хранится в программе |

`--source` и `--version` можно ставить в любом месте после команды. Флаги разбираются
парсером CLI; пустые `source`/`apiKey`/`term`/`id` и отсутствие файлов проверяет Core.

## Примеры

Поиск на nuget.org (показаны первые строки; всего выводится до 10 пакетов):

```powershell
dotnet NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll search Bogus
```

```text
Bogus 35.6.5
  Authors: Brian Chavez
  Description: A simple and sane data generator for populating objects that supports different locales. ...
  Dependencies: нет
...
```

Версии:

```powershell
dotnet NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll versions Newtonsoft.Json | Select-Object -First 5
```

```text
14.0.1-beta2
14.0.1-beta1
13.0.5-beta1
13.0.4
13.0.4-beta1
```

Метаданные конкретной версии:

```powershell
dotnet NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll info Newtonsoft.Json --version 13.0.3
```

```text
ID: Newtonsoft.Json
Version: 13.0.3
Authors: James Newton-King
Description: Json.NET is a popular high-performance JSON framework for .NET
Dependencies: Microsoft.CSharp [4.3.0, ); NETStandard.Library [1.6.1, ); System.ComponentModel.TypeConverter [4.3.0, ); System.Runtime.Serialization.Primitives [4.3.0, ); System.Runtime.Serialization.Formatters [4.3.0, ); System.Xml.XmlDocument [4.3.0, )
```

Без `--version` берётся последняя стабильная версия (на момент проверки `13.0.4`):

```powershell
dotnet NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll info Newtonsoft.Json
```

Локальный BaGet:

```powershell
dotnet NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll versions ChaseCipher --source http://127.0.0.1:5555/v3/index.json
dotnet NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll search ChaseCipher --source http://127.0.0.1:5555/v3/index.json
```

```text
1.0.0
ChaseCipher 1.0.0
  Authors: PascalABC.NET
  Description: Шифр Чейза для демонстрации локального NuGet.
  Dependencies: нет
```

Публикация (первый раз):

```powershell
dotnet NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll push NuGetTools\Demo\ChaseCipher.1.0.0.nupkg --source http://127.0.0.1:5555/v3/index.json --api-key PABC-LOCAL-KEY
```

```text
Опубликовано: ChaseCipher.1.0.0.nupkg → http://127.0.0.1:5555/v3/index.json
```

Повторная публикация той же версии — штатный 409:

```text
Не удалось опубликовать: пакет уже существует (409).
```

Неверный ключ:

```text
Не удалось опубликовать: неверный или отсутствующий ApiKey (401).
```

`allowInsecureConnections` включается только для абсолютного `http`-адреса на loopback
(`127.0.0.1`/`localhost`), поэтому локальный BaGet работает без HTTPS.

## Коды возврата и ошибки

Успех — `0` (пустой поиск тоже `0`). Ошибки разбора аргументов, Core, «не найдено» и
неудачная публикация — `1`.

| Ситуация | Сообщение | Куда |
|---|---|---|
| нет аргументов | usage | stdout, exit 1 |
| неизвестный флаг | `Неизвестный или неполный параметр: --bogus` | stderr + usage |
| неизвестная команда | `Неизвестная команда: frob` | stderr + usage |
| неверное число позиционных | `Неверное число аргументов.` | stderr + usage |
| пустой поиск | `Ничего не найдено по запросу «...».` | stdout, exit 0 |
| пакет не найден | `Пакет «...» не найден.` | stdout, exit 1 |
| версия не найдена | `Пакет «...» версии ... не найден.` | stdout, exit 1 |
| плохая версия | `Некорректная версия: not-a-version` | stderr, exit 1 |
| нет источника у push | `Не указан источник: --source <url>.` | stderr, exit 1 |
| нет ключа у push | `Не указан ApiKey: --api-key <key>.` | stderr, exit 1 |
| нет nupkg | `Файл не найден: <полный путь>` | stderr, exit 1 |
| 401 / 403 / 409 | `неверный или отсутствующий ApiKey (401).` / `доступ запрещён (403).` / `пакет уже существует (409).` | stderr, exit 1 |

`search` печатает `ID version`, `Authors`, `Description`, `Dependencies` (зависимости
плоским списком `id range`; пусто — `нет`). `versions` и `info` не скачивают пакет и не
устанавливают зависимости — для установки используйте `{$package}` компилятора или
`dotnet restore`; подробности в [NuGet/README.md](../../NuGet/README.md).
