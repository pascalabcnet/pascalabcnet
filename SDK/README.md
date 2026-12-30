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
dotnet SDK/Samples/HelloWorld/bin/Debug/net10.0/Program.exe
```

Ожидаемый вывод приложения:

```text
Hello from PascalABC.NET SDK
```

Справка: `dotnet bin-net10/pabc.dll --help`.

Коды завершения CLI: `0` — успех, `1` — ошибка операции SDK, `2` — неверные аргументы. Для успешно запущенного приложения `run` возвращает его код завершения (в том числе `1`/`2`, если их вернуло само приложение). При ошибке сборки старый EXE не запускается.

## Команды и общие стадии

```text
dotnet bin-net10/pabc.dll restore SDK/Samples/CombinedPackages/CombinedPackages.pabcproj
dotnet bin-net10/pabc.dll build SDK/Samples/CombinedPackages/CombinedPackages.pabcproj
dotnet bin-net10/pabc.dll run SDK/Samples/CombinedPackages/CombinedPackages.pabcproj -- "аргумент с пробелами" --flag
dotnet bin-net10/pabc.dll clean SDK/Samples/CombinedPackages/CombinedPackages.pabcproj
```

| Команда | Стадии |
|---|---|
| `restore` | Load → prepare compiler/parser context → collect → существующий restore; без semantic compilation и EXE |
| `build` | Те же стадии → compile с готовым графом |
| `run` | Тот же build → запуск результата через `dotnet` → ожидание и возврат кода приложения |
| `clean` | Load metadata → проверка деревьев → удаление SDK-артефактов; без parser/restore/compile |

Общая реализация находится в `BuildPipeline`: подготовка, сбор требований, единственный вызов `PackageRestoreService`, компиляция и преобразование ошибок не дублируются по командам. Старый `PABCBuild.Build` сохранён как совместимый фасад. Отдельный `restore` перед `build` не обязателен: `build` всегда проходит restore-стадию, а существующий сервис решает, можно ли использовать cached/no-op restore. Это не инкрементальная компиляция и не `--no-restore`.

`run` передаёт аргументы после `--` через `ProcessStartInfo.ArgumentList`, без shell. stdin/stdout/stderr наследуются; рабочий каталог приложения — каталог `.pabcproj`. SDK не перенаправляет вывод программы в diagnostics и не добавляет к нему префиксы. Пока нет `--no-build`, интерактивного выбора проекта и отдельной настройки runtime host: используется `dotnet` из PATH.

`clean` удаляет **только** `<BaseOutputPath>/<Configuration>/net10.0` и `<BaseIntermediateOutputPath>/<Configuration>/net10.0` выбранной конфигурации данного каталога проекта (по умолчанию bin/obj). Остальные конфигурации/TFM, исходники рядом с проектом, `.pabcproj` и стандартный глобальный NuGet cache сохраняются. Отсутствующие каталоги — успех; главный исходник может отсутствовать или содержать ошибки. Эти bin/obj-каталоги зарезервированы для генерируемых файлов и общие для проектов одной конфигурации/TFM в одной папке. Не храните в них пользовательские данные.

Перед удалением проверяются оба дерева: symlink/junction, включая родительские `bin`/`obj` и каталог конфигурации, а также `.pas`, `.inc`, `.pcu`, `.pabcproj` внутри результата приводят к отказу **до начала удаления**. Это консервативная защита, не транзакция: при IO-ошибке на втором каталоге первый уже может быть удалён, и API возвращает список завершённых удалений. Одновременные build/run/clean в одном каталоге не поддерживаются.

Если сборка репозитория останавливается на шаге `Localization/MakeLangResFile` (например, код 9009 на Windows), проверьте запуск существующего `Utils/DefaultLanguageResMaker/LanguageResMaker.exe` из его каталога. В Git Bash: `(cd Utils/DefaultLanguageResMaker && ./LanguageResMaker.exe)`. Это подготовка локализации репозитория, не этап восстановления пакетов Pascal-проекта.

## Debug/Release и имя результата

`Configuration` и `AssemblyName` — необязательные поля формата v1. Приоритет конфигурации: `--configuration` → XML → `Debug`. Допускаются только точные имена `Debug` и `Release`. Старые проекты без этих полей читаются, но теперь по умолчанию собираются в **Debug**, а не с прежним неявным `Debug=false`.

```text
dotnet bin-net10/pabc.dll build SDK/Samples/Configurations/Configurations.pabcproj --configuration Debug
dotnet bin-net10/pabc.dll run SDK/Samples/Configurations/Configurations.pabcproj --configuration Release
dotnet bin-net10/pabc.dll restore SDK/Samples/Configurations/Configurations.pabcproj --configuration Release
dotnet bin-net10/pabc.dll clean SDK/Samples/Configurations/Configurations.pabcproj --configuration Debug
```

- Debug передаёт `CompilerOptions.Debug=true`: штатный parser получает `DEBUG`, генератор создаёт отладочные атрибуты и Portable PDB. Коллектор пакетов использует тот же флаг.
- Release передаёт `Debug=false`: `RELEASE`, без PDB. Это существующий release-режим компилятора, а не обещание новых оптимизаций или trimming. `ForDebugging` для специального IDE-режима не включается; это не готовая debugger-интеграция.
- Результат: `bin/<Configuration>/net10.0/<AssemblyName>.exe`, отладочные символы и runtimeconfig/deps используют то же имя. Restore: `obj/<Configuration>/net10.0/restore`.
- `AssemblyName` по умолчанию — имя главного файла без `.pas`, не имя `.pabcproj`. Указывается без `.exe/.dll/.pdb`, не содержит пути, управляющих/недопустимых символов и зарезервированных Windows-имён. Поддерживаются точки, пробелы и кириллица; ограничение имени — 120 символов.
- CLI option находится **после пути проекта**, до `--`. Всё после `--` у run — аргументы приложения, даже если это `--configuration Release`. Неизвестное значение/повтор option — CLI code 2; неправильное поле XML — project error/code 1. Некорректный XML не скрывается корректным CLI override.
- `BuildPipeline.Build/Restore/Clean(project, configuration)` и `Run(project, arguments, configuration)` дают тот же override через API. Прежние сигнатуры сохранены; `PABCBuild.Build` тоже имеет overload с configuration.
- Старая раскладка `bin/net10.0` и `obj/net10.0` не переносится и не удаляется автоматически. Debug и Release изолированы; один глобальный NuGet cache общий. Проекты одной конфигурации/TFM в одной папке всё ещё имеют общий output — разных AssemblyName недостаточно для полной изоляции разных проектов.

## Формат проекта

```xml
<PascalProject FormatVersion="1">
  <MainFile>Program.pas</MainFile>
  <TargetFramework>net10.0</TargetFramework>
  <OutputType>Exe</OutputType>
  <Platform>Core</Platform>
  <Configuration>Debug</Configuration>
  <AssemblyName>Program</AssemblyName>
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

## Расширенная модель проекта

Дополнительные поля необязательны; прежние проекты продолжают работать:

```xml
<Name>Учебное приложение</Name>
<BaseOutputPath>artifacts/bin</BaseOutputPath>
<BaseIntermediateOutputPath>artifacts/obj</BaseIntermediateOutputPath>
<References>
  <Reference Include="lib/Helper.dll" />
  <Reference Include="lib/Helper.Dependency.dll" />
</References>
<Files>
  <File Include="Program.pas" />
  <File Include="Unit1.pas" />
  <File Include="README.txt" />
</Files>
```

### Имя проекта и файлы

`Name` — отображаемое имя проекта, по умолчанию basename `.pabcproj`. Оно не меняет `AssemblyName`: без явной настройки результат по-прежнему называется по главному `.pas`.

`Files` — явный список для будущего редактора. Пути разрешаются относительно `.pabcproj`, нормализуются и объединяются без дубликатов. Главный `.pas` всегда входит в загруженную модель. Пропавший файл списка остаётся в модели, чтобы редактор мог его показать. **Список не является Compile items:** посторонний `.pas` из него не компилируется, а достижимый по `uses` модуль компилируется даже без записи в Files. Нет glob, автоматического копирования content или готовой IDE-интеграции.

### Внешние DLL

`References/Reference Include` — буквальный путь к существующей DLL, относительный от проекта или абсолютный. Это не assembly display name, PackageReference или ProjectReference. Ссылки доступны всем компилируемым модулям через штатный reference provider; существующий writer добавляет локальные reference entries в `.deps.json`, чтобы .NET host нашёл DLL рядом с EXE. SDK не вставляет `$reference` в `.pas`; координаты объявления сохраняются для диагностики.

У внешних DLL сохраняется обычное copy-local-поведение `$reference`: копируются **явно указанные DLL**, не все соседние файлы. Прямые runtime-зависимости, которые также нужны рядом с EXE, следует перечислить явно либо предоставить соответствующий NuGet PackageReference; автоматический обход каталогов DLL не добавлен. Отсутствующая DLL — ошибка до компиляции; native/повреждённый/несовместимый файл проверяется существующим компилятором. Для `clean` наличие DLL не требуется.

Это не меняет NuGet-поведение: **DLL из PackageReference остаются в локальном кэше**, а runtime использует выбранные assets и probing. Принудительно оформлять NuGet DLL как внешние Reference не следует — для пакетов есть PackageReference/`$package`.

### Настраиваемые каталоги и clean

`BaseOutputPath` и `BaseIntermediateOutputPath` задают **базовые каталоги**, по умолчанию `bin` и `obj`. К ним всегда добавляются Configuration и TFM. Пример выше даёт:

```text
artifacts/bin/Debug/net10.0/<AssemblyName>.exe
artifacts/obj/Debug/net10.0/restore/project.assets.json
```

Для первого безопасного контракта разрешены только буквальные относительные пути внутри проекта. Нет абсолютных output paths, `.`/`..`, glob, скрытых каталогов и MSBuild-подстановок. Базы не должны совпадать/быть вложенными; исходники, файл проекта, DLL inputs и Files не должны лежать внутри этих деревьев. Проверяются все предки пути на symlink/junction.

Нестандартные конечные каталоги создаются/принимаются только если отсутствуют, пусты или уже имеют правильный `.pabc-sdk-output`. SDK записывает маркер с принадлежностью проекту, типу результата, конфигурации и TFM. Restore создаёт только intermediate-дерево, build добавляет output. При `clean` нестандартный существующий каталог без корректного маркера **не удаляется даже если пуст**. Содержимое без маркера не присваивается автоматически: выберите новый путь, а не подделывайте маркер. После переноса/переименования `.pabcproj` старый маркер не считается принадлежащим новому проекту.

Перед удалением preflight проходят оба дерева. По-прежнему запрещено удаление исходников/PCU и переход по symlink/junction. Обычные default bin/obj оставлены совместимыми с прежними результатами без маркера; все output-деревья зарезервированы для generated artifacts. Clean не является транзакцией при IO-ошибке; параллельные операции в одном output не поддерживаются. Выход за пределы проекта и полноценная per-project изоляция default bin/obj — не часть этого этапа.

## Как работает сборка

```text
.pabcproj
  → ProjectLoader / ProjectDescription
  → BuildPipeline (PABCBuild — совместимый build-фасад)
  → сбор PackageReference и активных {$package} через parser/AST
  → один существующий PackageRestoreService.RestoreAsync
  → ProjectPackageContext с готовым графом
  → существующий PascalABC.NET compiler
  → bin/Debug/net10.0/Program.exe
```

Модули находятся по `uses`, включая interface/implementation и `uses ... in`. Сборщик требований использует штатный parser, учитывает активные условные директивы и include-файлы, не ищет зависимости регулярными выражениями и не вставляет директивы в пользовательские исходники.

Требования проекта и достижимых исходных модулей объединяются **до восстановления**. При компиляции SDK-контекст предотвращает повторный restore; компилятор проверяет, что встреченные `$package` уже были собраны. Без этого контекста сохраняется обычный directive-driven путь компилятора.

Для требований сохраняется файл объявления; для Pascal-директив — также строка и столбец. Требования XML на этапе передачи контекста пока привязаны к началу файла проекта; ошибки самого XML-загрузчика имеют координаты XML. Транзитивные зависимости и общие ошибки графа могут быть привязаны к проекту, а не к отдельной директиве.

Результаты разделены:

- `bin/Debug/net10.0` — приложение, runtimeconfig/deps и обычные compiler/runtime-файлы; **пакетные DLL сюда не копируются**;
- `obj/Debug/net10.0/restore` — результаты восстановления, включая `project.assets.json`;
- стандартный global NuGet cache — загруженные пакеты и выбранные compile/runtime/native assets.

Компилятор использует выбранные assets из локального кэша (для существующего reflection-based semantic reader — подходящие runtime implementations). При запуске .NET host использует `.deps.json` и `additionalProbingPaths` из `.runtimeconfig.json`, чтобы загрузить выбранные runtime assets из этого же кэша. SDK не сканирует пакет на все DLL и не копирует все TFM/RID. Обычные build/run зависят от кэша; независимая от кэша раскладка относится к отдельному publish-сценарию и здесь не добавлена. «Выбранные assets» означают NuGet-выбор для TFM/RID и разрешённого графа, а не trimming по реально вызванным методам.

Используется существующий `PackageRestoreService`, стандартный `NuGet.Config` с поиском конфигурации от каталога проекта и существующий путь обработки compile/runtime/native assets. Для Pascal-проекта не запускается `dotnet restore`, не создаётся временный C#-проект и не пишется новый resolver. `dotnet build` при сборке самого инструмента, конечно, может восстанавливать зависимости его C#-проектов.

## Примеры

| Пример | Что демонстрирует |
|---|---|
| `Samples/HelloWorld` | Простая программа без внешних пакетов |
| `Samples/ProjectPackage` | `Bogus` объявлен только в `.pabcproj` |
| `Samples/CombinedPackages` | `Bogus` в проекте и `MathNet.Numerics` в используемом `Unit1.pas` |
| `Samples/Configurations` | Debug/Release, условные defines и имя результата `Configured.Hello` |
| `Samples/ProjectModel` | Name/Files, внешняя DLL и custom output paths с ownership-маркерами |

```text
dotnet bin-net10/pabc.dll build SDK/Samples/ProjectPackage/ProjectPackage.pabcproj
dotnet SDK/Samples/ProjectPackage/bin/Debug/net10.0/Program.exe

dotnet bin-net10/pabc.dll build SDK/Samples/CombinedPackages/CombinedPackages.pabcproj
dotnet SDK/Samples/CombinedPackages/bin/Debug/net10.0/Program.exe
```

В объединённом примере модуль сам вызывает MathNet при инициализации и печатает `120`, а главная программа использует обычный `uses Unit1` и печатает имя из Bogus. При первом восстановлении реальных пакетов может потребоваться сеть.

В `Samples/ProjectModel` DLL собирается отдельно (это настоящий пример внешней ссылки, не временный C#-проект для restore):

```text
dotnet build SDK/Samples/ProjectModel/Helper/Helper.csproj -c Release
dotnet bin-net10/pabc.dll run SDK/Samples/ProjectModel/ProjectModel.pabcproj
dotnet bin-net10/pabc.dll clean SDK/Samples/ProjectModel/ProjectModel.pabcproj
```

Ожидаемый вывод: `Hello from an explicit DLL reference`. Главный EXE находится в `artifacts/bin/Debug/net10.0/ModelDemo.exe` относительно проекта. Unit1 отсутствует в Files, но компилируется по uses; Notes.txt не копируется. Clean удаляет только результаты Pascal SDK и сохраняет Helper/bin, исходники и библиотеку.

## Проверка

```text
dotnet build tests/SdkBuildTests/SdkBuildTests.csproj -c Release -p:TargetFramework=net10.0 -p:PABCNET_LEGACY_ONLY=false
dotnet bin-net10/SdkBuildTests.dll
```

Тесты создают собственные локальные пакеты, feed, временный каталог, `NuGet.Config` и кэш. Пользовательская конфигурация не меняется. Проверяются валидация XML, реальная компиляция **и запуск**, пакеты проекта/модулей, include/условия, implementation uses, пути с пробелами/кириллицей, одна операция restore, диагностика ошибок, коды CLI, отсутствие изменений `.pas` и PCU/XML рядом с исходниками. Отдельно проверяется передача координат пакетного требования в компилятор. Новые проверки покрывают самостоятельный restore без semantic compilation, один restore при run, передачу аргументов/stdin/stderr/cwd, код приложения, отсутствие запуска старого EXE, идемпотентный clean без main source, сохранение других TFM и кэша, защиту от исходников и junction в выходном каталоге. В пакетных сценариях проверяется отсутствие копий пакетных DLL в bin и наличие probing к локальному кэшу.

## Проверенные результаты

На Windows, 2026-12-21 после расширения модели проекта:

- финальный полный прогон — `PASS: 241 SDK checks.`; сборка SDK/tests — 0 предупреждений и 0 ошибок. Проверены Name/Files, явные DLL в reachable unit, custom paths/ownership, изоляция clean, совместное использование DLL с cache-based NuGet и сохранение объявленных DLL без статического использования при публикации;
- реальный sample ProjectModel собран и запущен через CLI: `Hello from an explicit DLL reference`; проверены custom layout, локальная ModelHelper.dll и отсутствие копирования Notes.txt;
- существующий `NuGetRestoreTests --module-packages` прошёл, включая обычную компиляцию, native/runtime manifests и публикацию;
- modern `PABCNETCclear` и `PascalABCNet.CompilerWorker` собраны; legacy Compiler/net472 — 142 предупреждения существующего кода, 0 ошибок. Это не проверка всех проектов репозитория.

На Windows, 2026-12-21 после Debug/Release и AssemblyName:

- финальная последовательная сборка — 0 предупреждений, 0 ошибок; `SdkBuildTests` — `PASS: 180 SDK checks.`; отдельная проверка PDB metadata/sequence points, конфигурационных пакетов, имён и изоляции clean;
- реальный sample Configurations запущен через CLI в Debug и Release с именем Configured.Hello;
- первоначальный build потребовал прежней подготовки локализации (9009). Один пересёкшийся build не смог перезаписать выполняемую тестовую DLL (MSB3021/MSB3027); build/test следует выполнять последовательно;
- полные NuGet regressions и legacy build для этого SDK-only изменения не повторялись; обычная directive-driven компиляция проверяется SDK smoke runner.

На Windows, 2026-12-14 после выделения стадий и добавления команд:

- сборка SDK и тестов успешна; последний инкрементальный build — 0 предупреждений, 0 ошибок;
- `SdkBuildTests` — `PASS: 116 SDK checks.` (локальные пакеты и изолированный кэш);
- первый build остановился на старом шаге Localization с кодом 9009; после запуска существующего LanguageResMaker из его каталога сборка прошла. Исходники локализации не менялись;
- полные регрессии NuGet и legacy build для этой SDK-only правки повторно не запускались; предыдущие результаты приведены ниже.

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

Пока нет отдельного `publish`, библиотек, произвольных TFM/RID, ProjectReference, solutions, абсолютных/внешних output paths и инкрементальной сборки. Пользовательские PCU без исходника не поддерживаются: нужен исходник для предварительного сбора требований. Некоторые способы подключения исходников (`includenamespace`) и управляющие директивы отклоняются явно. Параллельная компиляция в одном процессе не гарантируется.

Поддержка пакетов ограничена возможностями существующего backend: наличие пакета в NuGet не означает поддержку его MSBuild targets, analyzers, source generators или произвольного deployment.

Рабочие области темы № 2 (`pabc.workspace.json`, `pabcdeps`, offline export, LightPT) **не реализуются**. При будущей интеграции их требования должны входить в общий этап сбора до единственного restore.

Обоснование того, что взято из C#, что исключено и что отложено, — в [DESIGN.md](DESIGN.md).
