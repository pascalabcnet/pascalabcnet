# Подготовка и упаковка выпуска

Общий вход — `_GenerateAllSetups.bat`. Он вызывает
`scripts/generate-all-setups.ps1` и возвращает ненулевой код при ошибке.
Запуск не зависит от текущего каталога.

## Исходники стандартных модулей и PCU

Общие исходники стандартной библиотеки лежат в [`LibSource`](../LibSource) в корне репозитория. Например, обе цели используют `LibSource/PABCSystem.pas`. Исходники SPython находятся в `LibSource/SPython`. PCU генерируются отдельно для каждого компилятора с сохранением относительных путей.

| Комплект | Исходники | PCU |
| --- | --- | --- |
| Версия разработчика | `LibSource/` | `bin/Lib/` для .NET Framework и `bin-net10/Lib/` для .NET 10 |
| Классический Windows-инсталлятор | `LibSource/` в каталоге установки | `Lib/` |
| Двуцелевой Windows-инсталлятор | Один `LibSource/` в каталоге установки | `Lib/` для .NET Framework и `Net10/Lib/` для .NET 10 |
| Linux-пакет для Mono | `LibSource/` в каталоге пакета | `Lib/` |

### Версия разработчика

В [`bin/LibraryPaths.ini`](../bin/LibraryPaths.ini) задано `SourceDirectory=../LibSource`. Относительный путь считается от INI. Windows IDE передаёт эту настройку компилятору и языковому серверу .NET 10. Ctrl‑щелчок по `Println` на обеих целях открывает общий `LibSource/PABCSystem.pas`.

Для модулей с разными реализациями предусмотрены `LibSource/Targets/netframework/` и `LibSource/Targets/net10/`. При совпадении относительного пути исходник для выбранной цели имеет приоритет над общим. Например, файл `LibSource/Targets/net10/SPython/math.pys` соответствует `bin-net10/Lib/SPython/math.pcu`. Готовый PCU без исходника можно подключить из `Lib` выбранной цели.

Модуль рядом с пользовательской программой имеет приоритет, в том числе локальный `PABCSystem.pas`. При выборе PCU компилятор проверяет локальные системные модули для языка программы и подключаемого модуля. Например, программа на Pascal продолжит использовать штатный `PABCSystem.pcu`, если рядом лежит локальный системный модуль SPython. При сборке со своей копией системного модуля компилятор пропускает запись общих PCU.

При прямой компиляции стандартного модуля и при его пересборке как зависимости PCU записывается в `Lib` активной цели. Для пользовательских модулей действуют прежние правила размещения PCU.

### Установленные версии

Классический Windows-инсталлятор и Linux-пакет берут стандартные исходники из корневого `LibSource` репозитория. Классический установщик сохраняет подпапки `LibSource/SPython` и `Lib/SPython`. Linux-вариант с .NET 10 дополнительно экспортирует подготовленный комплект в `net10/` по манифесту. [Сборка Linux-пакета с .NET 10](linux-net10-run.md)

Двуцелевой Windows-инсталлятор кладёт рядом с IDE один `LibraryPaths.ini` с настройками `SourceDirectory=LibSource` и `NavigationSourcesOnly=true`. В установленной IDE Ctrl‑щелчок открывает общий исходник. «Перекомпилировать всё» пересобирает программу и её пользовательские модули и использует готовые стандартные PCU активной цели. При обновлении установщик удаляет прежние штатные копии исходников из `Net10/Lib` и `Net10/LibSource` по конкретным путям, сохраняя посторонние файлы.

## Подготовка выпуска

При подготовке `bin-net10` удаляются старые переводы сторонних библиотек
IntelliSense (известные файлы `*.resources.dll` в языковых папках, кроме `ru`)
и Framework-конфиги `pabcnetc.dll.config`/`pabcnetcclear.dll.config`.
Папки удаляются только после опустошения; посторонние файлы сохраняются.
`ru`, `runtimes` и `Lng` очистка не затрагивает. Консольные проекты
по-прежнему используют `app.config` при сборке для .NET Framework,
но не для .NET 10. Проверки включены в `Test-ReleasePipeline.ps1`;
отдельный запуск — `tests/ReleasePipelineTests/Test-RuntimeResourceCleanup.ps1`.

В modern-комплект предварительно собираются также FormsABC, GraphWPF,
GraphWPFBase, WPFObjects, Controls, TurtleABC, Мозаика, Robot/RobotField/RobotTaskMaker/RobotZadan,
RBDMUtils, Drawman/DrawManField/DMCollect/DMTaskMaker/DMZadan
и PT4Databases/PT4Exam/PT4MakerNetX/PT4TaskMakerNET.
Полный комплект Робота и Чертёжника, включая RBDMUtils, включается также
в Linux-дистрибутив; состав обеих групп проверяет Test-ReleasePipeline.ps1.
Их PCU обязательны при упаковке, исходники для навигации помещаются в `LibSource`.
Проверка чтения этих PCU без исходников в `Lib`:
`tests/ReleasePipelineTests/Test-ModernStandardModules.ps1 -RuntimeDirectory <папка Net10 из установщика>`.

Отдельный вход для обычного выпуска — `_GenerateNetFrameworkSetup.bat`.
Он вызывает тот же сценарий с `-Target NetFramework`: сохраняет подготовку
версии, legacy IDE, оба прохода модулей и подпись/GAC PABCRtl, Pascal/SPython
тесты и упаковку прежних установщиков/консольного ZIP. Не собирает и не проверяет
`bin-net10`, не требует modern-плагина, не запускает modern-тесты и упаковку.
Cross-target runner выполняет только короткую дополнительную проверку `reference`
для `net472`, без повторного полного прогона. Проверки редактора
выполняются на legacy DLL и не запускают runtime .NET 10.
Параметры `-Stage`, `-NoVersionIncrement` и `-Plan` доступны в обоих входах.

Оба входа перед каждым `RELEASE STEP` (включая начало тестов) выводят выделенную
разделителями строку `С НАЧАЛА ЗАПУСКА СКРИПТА: N мин M с`. После этапа
показывается его длительность, в конце — суммарное время (`RELEASE TOTAL`).
Общее время измеряется за весь запуск, а не складывается из отдельных этапов.
При ошибке время также
выводится с отметкой `FAILED`, после чего сохраняется исходная ошибка и
последующие этапы не выполняются. `-Stage Prepare/Test/Package` показывает
итог именно выбранного запуска; `-Plan` не выполняет действия и не печатает
фиктивные времена.

```text
==============================================================================
С НАЧАЛА ЗАПУСКА СКРИПТА: 4 мин 12 с
==============================================================================
RELEASE STEP: Legacy tests: TestSuite, passes 1-6

RELEASE TOTAL DONE: All (NetFramework) | общее время: 8 мин 42 с
```

```powershell
.\_GenerateNetFrameworkSetup.bat -Plan
.\_GenerateNetFrameworkSetup.bat -NoVersionIncrement
.\_GenerateNetFrameworkSetup.bat -Stage Package
```

## Этапы

- `Prepare`: примеры и версия; legacy IDE/компилятор; legacy-модули,
  создание и подпись PABCRtl, финальные legacy-модули; единый modern-комплект;
  плагин IDE без повторной сборки runtime; modern-PCU без повторной сборки runtime.
- `Test`: проверка подготовленного комплекта; сборка только тестовых entrypoint;
  короткая проверка Enter и авто-вставки `begin/end` в обоих режимах на DLL из `bin`;
  прежние шесть проходов Pascal/SPython, дополнительные проверки `reference`
  для net472 и полный cross-target прогон только для net10.
  Legacy TestRunner получает флаг без GUI-диалогов.
  Полный x86-прогон закомментирован. В пятом проходе остаётся компиляция
  через `PABCRtl.dll`, в шестом — выполнение этих тестов и остальные проверки.
  Для возврата x86-прогона достаточно раскомментировать блок в `bin/TestRunner.pas`.
  Короткий net472-прогон (`units reference`) сохраняет проверки абсолютных и
  относительных путей, копирования DLL в output и IntelliSense; все остальные
  legacy-тесты повторно не запускаются.
- `Package`: проверка подготовленного комплекта, существующие NSIS-установщики
  и console ZIP, modern console ZIP по манифесту с подготовленными PCU,
  двуцелевой `PascalABCNETSetupNet10.exe`.
  Производственные DLL и модули не пересобираются.
  В modern-комплект входят готовые `LightPT.pcu`, `Tasks.pcu`, `Tasks1Arr.pcu`,
  `Tasks1Begin.pcu`, `Tasks1BoolIfCase.pcu`, `Tasks1Loops.pcu`, `TasksArr.pcu`,
  `TasksMatr.pcu` и `TasksStr.pcu`; отсутствие любого из них останавливает упаковку.
  В IDE они устанавливаются в `Net10\Lib`. Для исходников используется общий `LibSource`.
- `All` (по умолчанию): все три этапа в указанном порядке; при ошибке
  последующие этапы не выполняются.

Расширение VS Code не собирается и не включается в эти пакеты.
Net10Pack дополнительно содержит полную копию `ReleaseGenerators\PT4` в `Net10\PT4`:
модуль .NET 10 ищет нативные DLL относительно своего системного каталога.
Обычная копия `$INSTDIR\PT4` остаётся на месте.

```powershell
# Только показать порядок, без записи файлов, сборки, изменения версии и GAC:
.\_GenerateAllSetups.bat -Plan

# Полный выпуск с однократным увеличением REVISION:
.\_GenerateAllSetups.bat

# Пробный выпуск без увеличения REVISION:
.\_GenerateAllSetups.bat -NoVersionIncrement

# Выполнить этапы отдельно:
.\_GenerateAllSetups.bat -Stage Prepare -NoVersionIncrement
.\_GenerateAllSetups.bat -Stage Test
.\_GenerateAllSetups.bat -Stage Package
```

`Prepare` сохраняет прежнюю регистрацию PABCRtl в GAC: нужны соответствующие
права, IDE перед пересборкой нужно закрыть. Два legacy-прохода до и после
PABCRtl сохранены намеренно; их сокращение — отдельное исследование.
`NoVersionIncrement` не увеличивает REVISION, но обновляет файлы из шаблонов.
IDE, PluginsSupport и CodeTemplatesPlugin используют готовую DLL редактора из
`Libraries`. После изменения его исходников DLL обновляется явно Release-сборкой;
обычная сборка IDE редактор не пересобирает. Тесты выпуска проверяют Enter,
загрузку файлов и движение курсора с подсветкой в обоих режимах на DLL из `bin`.

При раздельном запуске `Package` пользователь должен предварительно выполнить
`Test`: режим упаковки сам тесты не запускает. После изменения исходников
нужно снова выполнять `Prepare`; проверка манифеста подтверждает целостность
готовых modern-файлов, а не актуальность всех исходников репозитория.

## Стандартные модули: только PCU

Сборщики стандартных модулей используют отдельный параметр `/pcuonly`
обоих консольных компиляторов (`pabcnetc` и `pabcnetcclear`), под .NET Framework
и .NET 10. Модули проходят синтаксическую и семантическую проверку, PCU полностью
сохраняются; Optimizer и генерация EXE/DLL не запускаются. Существующие EXE/DLL
этот параметр не удаляет. Без него поведение обычной компиляции не меняется.

`/pcuonly` можно добавить в любом месте команды: он не сдвигает старые
позиционные аргументы, `/rebuild`, `/rebuildnodebug`, `/noconsole`, директивы
`pabcnetcclear` и выходной каталог. Параметр не зависит от регистра.

```powershell
.\bin\pabcnetc.exe ReleaseGenerators\RebuildStandartModules.pas /rebuild /pcuonly
dotnet .\bin-net10\pabcnetcclear.dll ReleaseGenerators\RebuildStandartModulesNet10.pas /pcuonly
```

Сборка `PABCRtl.dll` остаётся обычной, без `/pcuonly`. Оба исторических
legacy-прохода до и после её подписи сохраняются. Справка нового параметра
находится в `bin/Lng/Eng/PABCNETC.dat` и `bin/Lng/Rus/PABCNETC.dat`; при
подготовке .NET 10 эти ресурсы копируются в `bin-net10/Lng`.

Проверки: `tests/PCUOnlyTests/Test-PCUOnly.ps1`. Они проверяют оба фронтенда
и обе версии .NET, позиции аргумента, сохранение PCU с generic/lambda-кодом,
компиляцию и запуск программы из PCU без исходников, сохранность существующего
EXE и ошибки семантики. Проверки всегда используют изолированные комплекты
внутри `.codex-build`: обычные `bin`/`bin-net10` предварительно копируются.
`-StandardModules` дополнительно пересобирает реальные стандартные модули.
Готовые изолированные комплекты можно указать через `-LegacyRuntimeDirectory`
и `-ModernRuntimeDirectory`. `-Target net472`/`net10` выбирает одну версию;
проверка net472 включена отдельным шагом Windows CI.

## Отдельные команды и совместимость

Без новых флагов самостоятельные команды по-прежнему подготавливают свои
зависимости. Общий сценарий явно отключает повторную подготовку:

```powershell
.\_RebuildStandartModules_net10.bat Release --skip-build
.\_BuildConsoleNet10Distribution.bat --skip-build
.\_RunCrossTargetTests.bat all all --skip-build
.\_RunCrossTargetTests.bat all core arithm --skip-build
.\scripts\build-compile-net10-plugin.ps1 -Configuration Release -SkipRuntimeBuild
```

В режиме `--skip-build` cross-target runner компилирует только свою тестовую
программу; CodeCompletion и другие производственные DLL не пересобираются.
Для modern-тестов этого режима требуется подготовленный Release-комплект.

`assert-net10-runtime.ps1` проверяет конфигурацию, обязательные entrypoint,
пути и SHA256 по манифесту. При `RequireCompiledUnits` проверяет непустые PCU
базовых модулей, перечисленных в `RebuildStandartModulesNet10.pas`.
Новые имена модулей не нужно дублировать в BAT-файле.
Экспорт и упаковка не подхватывают посторонние файлы из `bin-net10`.

## Проверки инфраструктуры

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/ReleasePipelineTests/Test-ReleasePipeline.ps1
# При наличии 7-Zip: проверить DLL редактора, извлечённую из готового установщика,
# без установки продукта и без изменения реестра/GAC:
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/InstallerTests/Test-Net10EditorPayload.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/InstallerTests/Test-Net10InstallerManifest.ps1
```

Тесты используют небольшой изолированный комплект в `.codex-build`:
проверяют упаковку без вызова сборки, состав ZIP, повторную упаковку,
отказы при повреждении манифеста/неподходящей конфигурации/отсутствии PCU,
план этапов и передачу ненулевого кода внешней команды.
Они не устанавливают продукт, не изменяют GAC и не заменяют полные тесты
компилятора и проверку настоящих установщиков.

При проверке переноса 15.10.2026 обычный установщик был реально собран в
`.codex-build` текущим NSIS-сценарием и контрольными NSIS-файлами из `HEAD`
до переноса (на тех же подготовленных бинарниках, примерах и версии).
После распаковки обоих EXE все 1560 вложенных файлов совпали по путям и
SHA256; modern-комплект и CompileNet10Plugin в обычный установщик не попали.
Это проверка совместимости упаковки, а не повторный полный выпуск:
увеличение версии, изменение GAC и все проходы компиляторных тестов
в рамках этой проверки не выполнялись.

## Новый установщик IDE

`scripts/build-net10-ide-installer.ps1` использует готовые Release-комплект,
PCU и плагин IDE. Пересборок нет. В отдельном staging-каталоге формируются
`Net10` по манифесту, общий `LibSource` и списки файлов и каталогов для NSIS
и журнала удаления.
Ни SDK, ни Microsoft runtime, ни расширение VS Code в EXE не включаются.

`ReleaseGenerators/PascalABCNETNet10.nsi` использует существующий
`PascalABCNETStandart.nsi` и общие секции; добавляется `sect_Net10.nsh`.
Состав ordinary-установщика не включает эту секцию.
Для новой установки конфигурация плагина содержит `RuntimeDirectory=Net10`.
В установщике `Net10\Lib` содержит PCU, а исходники `.pas`, `.pys` и `.vb`
размещаются в общем `LibSource` для навигации. Консольный ZIP .NET 10
сохраняет собственную раскладку с исходниками в `Lib`. `__RedirectIOMode` входит
в предварительную сборку, поэтому установленная IDE использует готовый PCU.
Пользовательский INI сохраняется при повторной установке и удалении.

Проверяется стабильный Desktop Runtime 10.0.x **x64**: зарегистрированный
InstallLocation из 32-битного представления реестра (с fallback в Program Files),
наличие host, Core Runtime и Windows Desktop Runtime. SDK сам по себе, .NET 9,
.NET 11 и preview/RC не заменяют эту зависимость. На 32-битной Windows modern
режим этого первого варианта поставки не объявляется доступным.
Если runtime отсутствует, предлагается открыть страницу Microsoft; после
установки можно повторить проверку либо продолжить без modern-режима.
В silent-режиме браузер не открывается, отсутствие зависимости записывается
в детали установки.

При каждом запуске новой IDE плагин проверяет доступные стабильные Core и
Desktop Runtime 10.0.x через настроенный `dotnet --list-runtimes`.
Если runtime и полный комплект Controller/Worker/LanguageServer доступны,
начальный режим — .NET 10; иначе остаётся .NET Framework, без диалога при старте.
Ручное переключение не сохраняется между запусками. Стандартный установщик
не содержит modern-плагина, его начальный режим не изменён.

Двуцелевой установщик ведёт `uninstall-net10.log` в UTF-16LE, независимо от
системной кодировки. Обычный вариант сохраняет прежний ANSI `uninstall.log`.
Совместимость обновления/понижения между вариантами и отключение пункта меню
в самой IDE без runtime — последующие этапы, ещё не проверка готового релиза.
До их завершения установщики считаются пробными.

```powershell
# Только подготовить payload:
.\scripts\build-net10-ide-installer.ps1 -StageOnly

# Собрать новый EXE из готовых файлов:
.\scripts\build-net10-ide-installer.ps1

# Пробная сборка с отдельным именем:
.\scripts\build-net10-ide-installer.ps1 -OutputFile D:\PABC_GIT\.codex-build\trial\PascalABCNETSetupNet10.exe

# Проверки NSIS-кода (не устанавливают сам продукт):
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/InstallerTests/Test-Net10RuntimeChecker.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/InstallerTests/Test-Net10Payload.ps1 -PayloadDirectory <каталог из NET10_INSTALLER_PAYLOAD>
```

Последняя проверка распаковывает только новую секцию в `.codex-build`,
сверяет файлы и Unicode-журнал, повторную установку и удаление, проверяет
сохранность INI и постороннего пользовательского файла. GAC, ассоциации,
ярлыки и существующая установка IDE не затрагиваются.
