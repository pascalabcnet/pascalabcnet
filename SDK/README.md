# Прототип PascalABC.NET SDK

Минимальный прототип для темы № 3: проект описывает сборку Pascal-программы, а отдельный сборочный слой использует существующие компилятор и NuGet-подсистему. Это **не реализация MSBuild** и не завершённая проектная система IDE.

## Быстрый запуск

Команды выполняются из корня репозитория. Нужен .NET 10 SDK.

Сначала собрать **сам инструмент**:

```text
dotnet build SDK/PascalABCNet.Cli/PascalABCNet.Cli.csproj -c Release -p:TargetFramework=net10.0 -p:PABCNET_LEGACY_ONLY=false
```

Затем собрать **Pascal-проект** и запустить результат:

```text
dotnet bin-net10/pabc.dll build SDK/Samples/HelloWorld/HelloWorld.pabcproj
dotnet SDK/Samples/HelloWorld/bin/net10.0/Program.exe
```

Ожидаемый вывод приложения:

```text
Hello from PascalABC.NET SDK
```

Справка: `dotnet bin-net10/pabc.dll --help`.

Коды завершения CLI: `0` — успех, `1` — ошибка сборки, `2` — неверные аргументы. При ошибке ранее созданный EXE не возвращается как успешный результат. Старые файлы при этом не удаляются: команду запуска следует выполнять только после успешной сборки.

Если сборка репозитория останавливается на шаге `Localization/MakeLangResFile` (например, код 9009 на Windows), проверьте запуск существующего `Utils/DefaultLanguageResMaker/LanguageResMaker.exe` из его каталога. В Git Bash: `(cd Utils/DefaultLanguageResMaker && ./LanguageResMaker.exe)`. Это подготовка локализации репозитория, не этап восстановления пакетов Pascal-проекта.

## Формат проекта

```xml
<PascalProject FormatVersion="1">
  <MainFile>Program.pas</MainFile>
  <TargetFramework>net10.0</TargetFramework>
  <OutputType>Exe</OutputType>
  <Platform>Core</Platform>
  <PackageReferences>
    <PackageReference Include="Bogus" Version="35.6.5" />
  </PackageReferences>
</PascalProject>
```

- `FormatVersion="1"` — версия нового формата, не версия компилятора или .NET.
- `MainFile` — главный `.pas` программы; относительный путь разрешается от каталога проекта, а не текущего рабочего каталога.
- `TargetFramework`, `OutputType`, `Platform` пока допускают только `net10.0`, `Exe`, `Core`. `Core` здесь обозначает профиль .NET, а не архитектуру процессора.
- `PackageReferences` необязателен. Версии пакетов только точные; одинаковые требования объединяются без учёта регистра ID, разные версии одного пакета дают ошибку.
- Неизвестные элементы/атрибуты, повторные поля, DTD и внешние сущности не поддерживаются.
- Старый `<Project FileVersion="2">` — другой формат. Новый загрузчик его отклоняет с объяснением; `Compiler/ProjectInfo.cs` не меняется, скрытой миграции нет.

## Как работает сборка

```text
.pabcproj
  → ProjectLoader / ProjectDescription
  → PABCBuild
  → сбор PackageReference и активных {$package} через parser/AST
  → один существующий PackageRestoreService.RestoreAsync
  → ProjectPackageContext с готовым графом
  → существующий PascalABC.NET compiler
  → bin/net10.0/Program.exe
```

Модули находятся по `uses`, включая interface/implementation и `uses ... in`. Сборщик требований использует штатный parser, учитывает активные условные директивы и include-файлы, не ищет зависимости регулярными выражениями и не вставляет директивы в пользовательские исходники.

Требования проекта и достижимых исходных модулей объединяются **до восстановления**. При компиляции SDK-контекст предотвращает повторный restore; компилятор проверяет, что встреченные `$package` уже были собраны. Без этого контекста сохраняется обычный directive-driven путь компилятора.

Для требований сохраняется файл объявления; для Pascal-директив — также строка и столбец. Требования XML на этапе передачи контекста пока привязаны к началу файла проекта; ошибки самого XML-загрузчика имеют координаты XML. Транзитивные зависимости и общие ошибки графа могут быть привязаны к проекту, а не к отдельной директиве.

Результаты разделены:

- `bin/net10.0` — приложение и необходимые runtime-файлы;
- `obj/net10.0/restore` — результаты восстановления, включая `project.assets.json`;
- стандартный global NuGet cache — загруженные пакеты.

Используется существующий `PackageRestoreService`, стандартный `NuGet.Config` с поиском конфигурации от каталога проекта и существующий путь обработки compile/runtime/native assets. Для Pascal-проекта не запускается `dotnet restore`, не создаётся временный C#-проект и не пишется новый resolver. `dotnet build` при сборке самого инструмента, конечно, может восстанавливать зависимости его C#-проектов.

## Примеры

| Пример | Что демонстрирует |
|---|---|
| `Samples/HelloWorld` | Простая программа без внешних пакетов |
| `Samples/ProjectPackage` | `Bogus` объявлен только в `.pabcproj` |
| `Samples/CombinedPackages` | `Bogus` в проекте и `MathNet.Numerics` в используемом `Unit1.pas` |

```text
dotnet bin-net10/pabc.dll build SDK/Samples/ProjectPackage/ProjectPackage.pabcproj
dotnet SDK/Samples/ProjectPackage/bin/net10.0/Program.exe

dotnet bin-net10/pabc.dll build SDK/Samples/CombinedPackages/CombinedPackages.pabcproj
dotnet SDK/Samples/CombinedPackages/bin/net10.0/Program.exe
```

В объединённом примере модуль сам вызывает MathNet при инициализации и печатает `120`, а главная программа использует обычный `uses Unit1` и печатает имя из Bogus. При первом восстановлении реальных пакетов может потребоваться сеть.

## Проверка

```text
dotnet build tests/SdkBuildTests/SdkBuildTests.csproj -c Release -p:TargetFramework=net10.0 -p:PABCNET_LEGACY_ONLY=false
dotnet bin-net10/SdkBuildTests.dll
```

Тесты создают собственные локальные пакеты, feed, временный каталог, `NuGet.Config` и кэш. Пользовательская конфигурация не меняется. Проверяются валидация XML, реальная компиляция **и запуск**, пакеты проекта/модулей, include/условия, implementation uses, пути с пробелами/кириллицей, одна операция restore, диагностика ошибок, коды CLI, отсутствие изменений `.pas` и PCU/XML рядом с исходниками. Отдельно проверяется передача координат пакетного требования в компилятор.

## Проверенные результаты

На Windows, 2026-12-07:

- сборка SDK и тестового runner — успешно, ошибок нет;
- `SdkBuildTests` — `PASS: 74 SDK checks.`;
- все три примера собраны **через CLI** и запущены: HelloWorld печатает приветствие, ProjectPackage — имя Bogus, CombinedPackages — `120` и имя Bogus;
- существующий `NuGetRestoreTests --module-packages` — успешно, включая транзитивные зависимости, явные ссылки, PCU-only сценарии обычного компилятора и выполнение;
- собраны modern `PABCNETCclear`, `PascalABCNet.CompilerWorker` и legacy-компилятор `net472`;
- в сборках существующих проектов есть предупреждения, ошибок нет; это не проверка всего репозитория и не заявление о поддержке всех NuGet-пакетов.

## VS Code: только задача командной сборки

После сборки инструмента можно добавить такую задачу в `.vscode/tasks.json` **своего Pascal-проекта**, заменив путь к `pabc.dll` и имя проекта:

```json
{
  "version": "2.0.0",
  "tasks": [
    {
      "label": "pabc build",
      "type": "process",
      "command": "dotnet",
      "args": [
        "D:/path/to/pascalabcnet/bin-net10/pabc.dll",
        "build",
        "${workspaceFolder}/App.pabcproj"
      ],
      "group": { "kind": "build", "isDefault": true },
      "problemMatcher": []
    }
  ]
}
```

Это пример вызова CLI, не готовая интеграция расширения. Языковой сервер ещё не получает проектный граф, автодополнение по пакетам проекта этим не обеспечивается, запуск/отладка не настраиваются.

## Границы прототипа

Пока нет `restore/run/clean/publish`, библиотек, Debug/Release в формате проекта, произвольных TFM/RID, DLL references, ProjectReference, solutions, настройки имени/каталогов результата и инкрементальной сборки. Пользовательские PCU без исходника не поддерживаются: нужен исходник для предварительного сбора требований. Некоторые способы подключения исходников (`includenamespace`) и управляющие директивы отклоняются явно. Параллельная компиляция в одном процессе не гарантируется.

Поддержка пакетов ограничена возможностями существующего backend: наличие пакета в NuGet не означает поддержку его MSBuild targets, analyzers, source generators или произвольного deployment.

Рабочие области темы № 2 (`pabc.workspace.json`, `pabcdeps`, offline export, LightPT) **не реализуются**. При будущей интеграции их требования должны входить в общий этап сбора до единственного restore.

Обоснование того, что взято из C#, что исключено и что отложено, — в [DESIGN.md](DESIGN.md).
