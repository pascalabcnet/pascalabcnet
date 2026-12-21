# Журнал разработки SDK

Журнал предназначен для отслеживания идей, принятых решений и затронутых файлов. Инструкции по использованию — в [README.md](README.md), обоснование архитектуры — в [DESIGN.md](DESIGN.md).

## Правила ведения

- После выполненной работы добавлять запись: дата и время с часовым поясом, задача/идея, сделанные изменения, файлы, проверки и ограничения.
- Предложения отделять от выполненной работы: обсуждённая идея не означает реализованную функцию.
- При изменениях основного исходного проекта, вне нового SDK, обрамлять добавленные или изменённые блоки парными комментариями `Ермаков` с датой и временем. Синтаксис комментариев должен соответствовать языку файла.
- Формат для C#: `// Ермаков — начало: YYYY-MM-DD HH:mm:ss +03:00. Назначение.` и `// Ермаков — конец: YYYY-MM-DD HH:mm:ss +03:00.`
- Для нового файла в основном проекте допускается одна пара комментариев вокруг всего файла. Соседний неизменённый код не присваивать новой работе.
- Дата ретроспективной разметки — время добавления комментариев, а не вымышленное время написания кода.
- Коммиты без отдельного указания пользователя не создавать.

## Исходный прототип — ретроспективная запись от 2026-12-14 18:55:33 +03:00

### Идея

Добавить небольшой проектный слой темы № 3 поверх существующих компилятора и NuGet backend, не реализуя повторно компиляцию, dependency resolver и рабочие области темы № 2.

### Выполнено

- Строгий XML-формат `<PascalProject FormatVersion="1">`: MainFile, TargetFramework, OutputType, Platform и PackageReferences.
- Поддержан профиль `net10.0 / Exe / Core`.
- Реализована команда `pabc build <project.pabcproj>` и справка; CLI отделён от build API.
- Через штатный parser/AST собираются пакетные требования проекта и достижимых исходных модулей по uses, включая implementation uses и in-пути.
- Выполняется один существующий PackageRestoreService; готовый граф передаётся компилятору через опциональный ProjectPackageContext.
- В SDK-режиме компилятор проверяет последующие package directives без повторного restore и не затирает проектные требования.
- Для Pascal-требований передаются координаты объявления, входные коллекции контекста копируются.
- Результат направляется в bin/net10.0, restore — в obj/net10.0/restore.
- Добавлены примеры и локальные smoke-тесты.

### Файлы и роли

| Файл | Назначение |
|---|---|
| [ProjectDescription.cs](PascalABCNet.Build/ProjectDescription.cs) | Модель проекта, XML loader и валидация |
| [ProjectPackageCollector.cs](PascalABCNet.Build/ProjectPackageCollector.cs) | Предварительный сбор требований через Pascal parser |
| [PABCBuild.cs](PascalABCNet.Build/PABCBuild.cs) | Оркестратор load → collect → restore → compile |
| [PascalABCNet.Build.csproj](PascalABCNet.Build/PascalABCNet.Build.csproj) | Проект сборочной библиотеки |
| [Program.cs](PascalABCNet.Cli/Program.cs) | Тонкий CLI, диагностика и exit codes |
| [PascalABCNet.Cli.csproj](PascalABCNet.Cli/PascalABCNet.Cli.csproj) | Сборка pabc и зависимых языковых компонентов |
| [Compiler.cs](../Compiler/Compiler.cs) | Opt-in вход готового графа и предотвращение повторного restore |
| [ProjectPackageContext.cs](../Compiler/ProjectPackageContext.cs) | Контракт передачи графа, требований и происхождения |
| [HelloWorld](Samples/HelloWorld/) | Программа без внешних пакетов |
| [ProjectPackage](Samples/ProjectPackage/) | Bogus только в проекте |
| [CombinedPackages](Samples/CombinedPackages/) | Bogus в проекте и MathNet в используемом модуле |
| [SdkBuildTests](../tests/SdkBuildTests/) | Изолированный локальный feed и проверки SDK |
| [README.md](README.md) | Команды, формат, ограничения и проверенные сценарии |
| [DESIGN.md](DESIGN.md) | Принятые решения и отличия от C# project system |

### Ранее полученные результаты проверок

По результатам прогона 2026-12-07: 74 SDK checks прошли; три примера собраны и запущены; существующие NuGet module-package regressions прошли; modern CLI/CompilerWorker и legacy compiler net472 собраны. В существующем коде были предупреждения, ошибок сборки не было. Это запись результатов прошлого прогона, а не заявление о повторном запуске 2026-12-14.

### Ограничения

Нет отдельных restore/run/clean/publish, Library, проектных Debug/Release, ProjectReference, solutions, incremental build и полноценной IDE/LSP-интеграции. Пользовательские PCU-only модули без исходников в SDK-сценарии не поддерживаются. Возможности NuGet ограничены существующим backend. Подсистема темы № 2 не реализована.

## 2026-12-14 18:55:33 +03:00 — журнал и маркировка изменений

### Запрос и решение

По правилу пользователя работа документируется в Markdown внутри SDK, а изменения основного проекта выделяются комментариями «Ермаков» с датой и временем.

### Выполнено

- Создан этот журнал с картой файлов и ретроспективой прототипа.
- Пять участков интеграции в Compiler.cs обрамлены парными комментариями: свойство ProjectPackages, ApplyProjectPackages, ветка RestoreModulePackages, вызов после Reset и условное сохранение packageRequirements.
- Новый файл Compiler/ProjectPackageContext.cs обрамлён одной парой комментариев.
- Комментарии добавлены ретроспективно; функциональная логика в этой записи не изменена.

### Проверки

- Проверка tracked diff/whitespace прошла; подтверждена парность маркеров: пять пар в Compiler.cs и одна в ProjectPackageContext.cs.
- Компиляция и тесты заново не запускаются: изменения исходников состоят только из комментариев.

## 2026-12-14 19:08:15 +03:00 — общие стадии и restore/run/clean

### Задача и идея

Выделить стадии pipeline и добавить команды без повторной реализации NuGet resolver, parser и compiler. По уточнению пользователя пакетные DLL не копируются целиком или выборочно в bin при обычном build/run: используются выбранные assets из локального NuGet cache через существующий runtime manifest/probing.

### Выполнено

- BuildPipeline: общие PrepareCompilation, CollectPackageRequirements, RestorePackages и Compile; BuildCore переиспользуется build/run; преобразование ожидаемых ошибок в diagnostics общее.
- Restore: load/collect/restore без semantic compilation и EXE. Сбор требований сохраняет packages из XML и reachable Pascal-модулей; единственный backend — PackageRestoreService.
- Run: build перед каждым запуском, без запуска старого EXE при ошибке; dotnet из PATH, ArgumentList без shell, наследуемые stdin/stdout/stderr, cwd каталога проекта, возврат кода приложения.
- Clean: без компилятора и restore; главный исходник может отсутствовать. Удаляются только bin/net10.0 и obj/net10.0. Оба дерева предварительно проверяются на symlink/junction и пользовательские исходники/PCU; при обнаружении очистка не начинается. Другие TFM, .pabcproj и стандартный NuGet cache сохраняются.
- PABCBuild.Build оставлен совместимым фасадом. Public сигнатуры LoadProject/ValidateProject также сохранены, relaxed-проверка существования main доступна только внутри SDK для clean.
- Результаты операций выделены в отдельные records. CLI лишь разбирает команды, вызывает API и печатает diagnostics.
- Новые проверки используют локальный feed и изолированный кэш; пакетные DLL не появляются в bin, runtime probing направлен в кэш.

### Файлы

| Файл | Изменение |
|---|---|
| [BuildPipeline.cs](PascalABCNet.Build/BuildPipeline.cs) | Новое общее ядро команд и стадий |
| [OperationResults.cs](PascalABCNet.Build/OperationResults.cs) | Build/restore/run/clean results и общая диагностика |
| [ProjectArtifacts.cs](PascalABCNet.Build/ProjectArtifacts.cs) | Общие output/intermediate/restore пути и безопасная очистка |
| [PABCBuild.cs](PascalABCNet.Build/PABCBuild.cs) | Совместимый фасад вместо дублирования pipeline |
| [ProjectDescription.cs](PascalABCNet.Build/ProjectDescription.cs) | Внутренняя загрузка для clean без требования существования main |
| [CLI Program.cs](PascalABCNet.Cli/Program.cs) | Команды restore/build/run/clean, separator --, help и exit codes |
| [SDK tests](../tests/SdkBuildTests/Program.cs) | Проверки новых команд, cache-based runtime и защиты clean; новые блоки обрамлены «Ермаков» с временем |
| [README.md](README.md), [DESIGN.md](DESIGN.md) | Команды, стадии, cache-based model и ограничения |

### Проверки и результат

- Первый dotnet build завершился ошибкой старого Localization/MakeLangResFile (9009). Запущен существующий LanguageResMaker.exe из Utils/DefaultLanguageResMaker; исходники локализации не изменялись.
- После подготовки ресурсов CLI собран успешно (предупреждения существующих проектов, 0 ошибок).
- `dotnet build tests/SdkBuildTests/SdkBuildTests.csproj -c Release -p:TargetFramework=net10.0 -p:PABCNET_LEGACY_ONLY=false -v:q`: успешно, 0 предупреждений, 0 ошибок в последнем инкрементальном прогоне.
- `dotnet bin-net10/SdkBuildTests.dll`: `PASS: 116 SDK checks.`
- Среди проверок — реальные CLI restore/run/clean, один restore при run, cached restore, ошибка локального feed, аргументы с пробелами/кавычками/пустой строкой, stdin/stderr, cwd, exit code 7, запрет stale EXE, clean без исходника, отсутствие изменений кэша/других TFM, отказ на junction и misplaced source до удаления.
- Полные NuGet regressions и legacy compiler build в этом шаге повторно не запускались: компилятор и NuGet services не менялись. Коммитов не создавалось.

### Ограничения

Нет --no-build/--no-restore, отмены процесса или параллельных операций на одном output. Clean не является транзакцией при IO-ошибке после начала удаления. Bin/obj данного TFM общие для проектов в одной папке и зарезервированы под generated artifacts. Cache-based build/run не является publish и не переносим без доступного NuGet cache. Не выполняется trimming по реально вызванным методам: выбираются assets NuGet для TFM/RID/графа.

## 2026-12-21 19:21:28 +03:00 — Debug/Release, AssemblyName и разделение результатов

### Задача и решения

Первый следующий этап SDK: явная конфигурация и имя результата с использованием существующих настроек компилятора. Без MSBuild evaluation, новых optimizers, resolver и изменения cache-based модели NuGet.

- Необязательные XML-поля Configuration и AssemblyName в FormatVersion=1. Приоритет Configuration: CLI/API override → XML → Debug.
- Имя сборки по умолчанию — basename главного .pas. Явное имя не содержит пути/исполняемого расширения, недопустимых символов и Windows device names; точки, пробелы и Unicode разрешены; длина до 120 символов.
- Старые публичные API сохранены; добавлены overloads с configuration. Новый loader валидирует XML даже при override.
- Debug использует CompilerOptions.Debug=true: DEBUG, штатные debug attributes/Portable PDB. Release использует false: RELEASE и без PDB. Специальный ForDebugging и новые оптимизации не включаются.
- Build/restore/run/clean выбирают одну конфигурацию, общий package collector использует тот же флаг Debug, что и parser компилятора.
- Layout: bin/<Configuration>/net10.0 и obj/<Configuration>/net10.0/restore. Clean удаляет только выбранную конфигурацию/TFM; добавлена проверка нового уровня пути на symlink/junction.
- Это намеренное изменение прежнего неявного Release/default layout. Старые bin/net10.0 и obj/net10.0 не удаляются и не мигрируют автоматически.
- PackageRestoreService и compiler/runtime services не менялись; DLL пакетов остаются в локальном NuGet cache.

### Файлы

| Файл | Изменение |
|---|---|
| [ProjectDescription.cs](PascalABCNet.Build/ProjectDescription.cs) | Configuration/AssemblyName, defaults и строгая валидация |
| [BuildPipeline.cs](PascalABCNet.Build/BuildPipeline.cs) | Общий выбор конфигурации, Debug и OutputFileName компилятора |
| [PABCBuild.cs](PascalABCNet.Build/PABCBuild.cs) | Совместимый overload configuration |
| [ProjectArtifacts.cs](PascalABCNet.Build/ProjectArtifacts.cs) | Config-specific bin/obj и проверки clean |
| [CLI Program.cs](PascalABCNet.Cli/Program.cs) | --configuration до --, одинаково для четырёх команд |
| [Configurations](Samples/Configurations/) | Пример Configured.Hello с условным выводом режима |
| [ConfigurationTests.cs](../tests/SdkBuildTests/ConfigurationTests.cs) | Валидация, реальная сборка/запуск, PDB metadata, override, изоляция |
| [SDK tests Program.cs](../tests/SdkBuildTests/Program.cs) | Переход SDK assertions на Debug layout; обычный compiler-сценарий оставлен без изменений |
| [README.md](README.md), [DESIGN.md](DESIGN.md) | Контракт, команды, defaults и совместимость |

Все новые изменения в tests вне SDK помечены парными комментариями «Ермаков» с временем. Исходники Compiler/NETGenerator/NuGet и старые IDE-проекты в этом этапе не изменяются.

### Проверки

- Первая сборка остановилась на прежнем Localization/MakeLangResFile, код 9009. Существующий генератор запущен из Utils/DefaultLanguageResMaker; исходники локализации не менялись.
- После подготовки локализации SDK/tests собраны: 0 ошибок, 169 предупреждений существующих проектов.
- Полный SDK smoke runner: `PASS: 180 SDK checks.` (первый расширенный прогон — 177, после дополнительных проверок — 180).
- Реальный CLI sample Configurations в Debug и Release запущен успешно: правильный режим и AssemblyName=Configured.Hello в обоих случаях.
- Проверены defines, условные пакеты модулей, один restore на build, custom AssemblyName с точками/кириллицей/пробелами, Portable PDB с sequence points только в Debug, раздельные bin/obj, сохранение другой конфигурации и старой раскладки, отказ clean на configuration-level junction.
- При одном повторе build/test пересеклись во времени: Windows заблокировала SdkBuildTests.dll, MSB3021/MSB3027. Финальный последовательный прогон завершён успешно: сборка 0 предупреждений/0 ошибок, `PASS: 180 SDK checks.`
- Полные NuGet regressions и legacy build повторно не запускаются: исходники компилятора и package services не менялись. Обычный directive-driven compiler-сценарий входит в SDK smoke tests.
- Whitespace check прошёл. Проверена парность новых маркеров «Ермаков»: 14 пар в Program.cs и одна пара вокруг нового ConfigurationTests.cs. Коммитов не создавалось.

### Ограничения

Конфигурации только Debug/Release, имя результата не является DLL reference или ProjectReference. Произвольные выходные пути, новые оптимизации и debugger-интеграция не добавлены. Layout остаётся общим для проектов одной конфигурации/TFM в одной папке; разные AssemblyName не дают отдельного project graph/output ownership. Нет автопереноса или удаления результатов старой раскладки. Коммиты не создаются.

## Обсуждённые идеи — ещё не реализованы

- Улучшить структурированную диагностику.
- Затем рассмотреть Library, ProjectReference и IDE-адаптеры.

Этот список отражает предложения, а не утверждённый объём следующей реализации.
