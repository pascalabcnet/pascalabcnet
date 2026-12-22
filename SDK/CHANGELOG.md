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

## 2026-12-21 19:45:26 +03:00 — имя проекта, DLL references, Files и выходные базы

### Идея и выполненная работа

- Name — отображаемое имя, default basename проекта, отдельно от AssemblyName.
- Files/File Include — явная editor membership, нормализованные пути и main автоматически. Пропавшие файлы сохраняются как метаданные. Не добавлялись glob, Compile items и content copy; реальный граф по-прежнему uses.
- References/Reference Include — явные DLL paths, нормализация/дедупликация и XML coordinates. Для build/restore требуется файл, clean допускает исчезнувшие inputs.
- Узкий opt-in CompilerOptions.ProjectReferences переводится в semantic reference directives внутри GetReferences для каждого unit. Далее используются существующие provider/resolver/stager, проверки collectible references, preload и compile. Пользовательские .pas не переписываются. Старый ProjectInfo и обычная компиляция без списка не меняются.
- Прямые DLL используют штатный copy-local только объявленных файлов; соседние DLL и транзитивные runtime DLL не сканируются автоматически. PackageReference по-прежнему использует NuGet cache без copy-local.
- BaseOutputPath/BaseIntermediateOutputPath задают базы внутри проекта, по умолчанию bin/obj. Добавляются Configuration и TFM. Запрещены внешние/абсолютные/пересекающиеся пути и inputs внутри деревьев результата.
- Все предки путей проверяются на symlink/junction. Для custom конечных деревьев создаётся .pabc-sdk-output с project/config/TFM/kind identity; nonempty unowned деревья не принимаются build/restore, а clean требует правильный маркер. Оба дерева проверяются до начала удаления. Default layout сохраняет совместимость без маркеров.
- Добавлены пример ProjectModel с отдельно собираемой DLL и локальные тесты расширенной модели.

### Файлы

| Файл | Назначение изменения |
|---|---|
| [ProjectDescription.cs](PascalABCNet.Build/ProjectDescription.cs) | Name, References, Files, base output paths и XML validation |
| [ProjectPaths.cs](PascalABCNet.Build/ProjectPaths.cs) | Общие normalization/containment/layout checks |
| [ProjectArtifacts.cs](PascalABCNet.Build/ProjectArtifacts.cs) | Custom layout, ownership markers и guarded clean/write |
| [BuildPipeline.cs](PascalABCNet.Build/BuildPipeline.cs) | Передача ссылок компилятору и подготовка owned trees |
| [Compiler.cs](../Compiler/Compiler.cs) | Опциональная коллекция DLL-ссылок и интеграция с существующим GetReferences |
| [ProjectAssemblyReference.cs](../Compiler/ProjectAssemblyReference.cs) | Неизменяемая ссылка с координатами проекта |
| [PackageRuntimeManifestWriter.cs](../NuGet/PascalABCNet.PackageServices/PackageRuntimeManifestWriter.cs) | Совместимый overload с reference runtime entries для .NET host |
| [PackagePublisher.cs](../NuGet/PascalABCNet.PackageServices/PackagePublisher.cs) | Reference entries копируются из output по явному списку, без поиска в NuGet cache и сканирования соседних DLL |
| [ProjectModelTests.cs](../tests/SdkBuildTests/ProjectModelTests.cs) | Проверки модели, DLL, metadata-only файлов, custom clean и cache-based пакетов |
| [SDK tests Program.cs](../tests/SdkBuildTests/Program.cs) | Вызов нового набора тестов |
| [ProjectModel sample](Samples/ProjectModel/) | Name/Files, unlisted reachable unit, внешняя DLL и custom output |
| [README.md](README.md), [DESIGN.md](DESIGN.md) | Новый контракт и ограничения безопасности |

Все изменения исходного проекта вне SDK обрамлены комментариями «Ермаков» со временем этой записи.

### Проверки

- Первый build обнаружил конфликт локального имени references в XML loader; исправлен переименованием DLL-списка в dllReferences.
- Первый запуск с DLL прошёл компиляцию, но завершился FileNotFoundException: существующий deps.json содержал только package entries. Добавлен совместимый overload PackageRuntimeManifestWriter и reference runtime entries для явно выбранных DLL. PackagePublisher берёт эти DLL из output по явному списку, не из NuGet cache; сохраняются и ссылки без статического использования в программе. Отдельная SDK-команда publish не добавлялась.
- Реальный пример ProjectModel повторно собран и запущен: `Hello from an explicit DLL reference`.
- Первый полный последовательный прогон: `PASS: 239 SDK checks.`; modern PABCNETCclear и CompilerWorker собраны; `NuGetRestoreTests --module-packages` завершён успешно; legacy Compiler/net472 собран с 142 предупреждениями существующего кода и 0 ошибок.
- Финальный последовательный повтор после правки publish: SDK/tests собраны с 0 предупреждений и 0 ошибок; `dotnet bin-net10/SdkBuildTests.dll` — `PASS: 241 SDK checks.` Включена проверка сохранения явно объявленных DLL без статического использования и отсутствия соседней DoNotCopy.dll при публикации.
- Helper примера ProjectModel повторно собран (0 предупреждений/0 ошибок), реальный `pabc run` вывел `Hello from an explicit DLL reference`; Notes.txt не скопирован в output.
- Финальные `NuGetRestoreTests` собраны с 0 предупреждений/0 ошибок; `--module-packages` завершён с кодом 0, включая native manifest/publication и обычные compiler/PCU-сценарии.
- Whitespace check прошёл; проверена парность маркеров текущего этапа: Compiler.cs — 3, ProjectAssemblyReference.cs — 1, PackageRuntimeManifestWriter.cs — 3, PackagePublisher.cs — 1, tests/Program.cs — 1, ProjectModelTests.cs — 1. Коммитов не создавалось.

### Ограничения

Это не IDE integration, ProjectReference или Library. Внешние output paths сознательно не разрешены. Маркер не является защитой от конкурентного изменения файлов: одновременные операции в одном output не поддерживаются. Clean не транзакционен при IO-сбое после начала удаления. Content items не копируются и не встраиваются. Внешние DLL runtime-зависимости нужно перечислять явно или задавать через NuGet. Для default bin/obj остаётся shared ownership проектов одной конфигурации/TFM в одной папке. Коммиты не создаются.

## 2026-12-21 23:03:25 +03:00 — краткий PDF о состоянии SDK

- Подготовлен [SDK_STATUS.pdf](SDK_STATUS.pdf): две страницы с кратким описанием реализованных возможностей и предлагаемых следующих этапов.
- Разделены рабочий прототип и планы; указаны текущие ограничения, повторное использование compiler/NuGet services и cache-based build/run.
- Проверены обе страницы визуально, отсутствие обрезанного текста и извлечение кириллицы. Результаты 241 SDK checks приведены по ранее выполненному прогону; тесты для подготовки документа повторно не запускались.
- Исходный код не изменялся, коммитов не создавалось.

## 2026-12-21 22:55:11 +03:00 — предлагаемые следующие этапы

**Статус: план, реализация не начата.** Порядок ниже — рекомендация для развития текущего прототипа, а не утверждение о готовности функций или согласованные сроки. Реализация каждого этапа начинается по отдельному запросу. Уже реализованные build/restore/run/clean, Debug/Release и расширенная модель остаются основой.

### Этап 1. Улучшить диагностику и закрепить контракт build API

**Задачи:**

- Согласовать коды и категории ошибок загрузки проекта, сбора требований, restore, compile и запуска.
- Передавать точные координаты XML-объявлений пакетных требований до диагностики компилятора, а не только начало файла проекта.
- Сохранять исходные причины ошибок существующих сервисов без дублирования сообщений и потери контекста.
- Добавить необязательный машиночитаемый вывод CLI для будущих редакторов, сохранив обычный текстовый вывод.

**Основные места:** [OperationResults.cs](PascalABCNet.Build/OperationResults.cs), [ProjectDescription.cs](PascalABCNet.Build/ProjectDescription.cs), [ProjectPackageCollector.cs](PascalABCNet.Build/ProjectPackageCollector.cs), [BuildPipeline.cs](PascalABCNet.Build/BuildPipeline.cs), [CLI Program.cs](PascalABCNet.Cli/Program.cs).

**Критерий готовности:** ошибки XML, Pascal и NuGet имеют проверяемые код, сообщение и доступное место объявления; CLI и API сообщают согласованные результаты; старые вызовы API и обычный вывод не ломаются.

### Этап 2. Поддержать библиотечные проекты

**Задачи:**

- Добавить `OutputType=Library` поверх существующего режима компилятора, предварительно проверить ограничения этого режима для modern .NET.
- Определить допустимый главный исходник библиотеки, имя DLL, состав результатов и правила использования её зависимостей.
- Явно отклонять `run` для библиотеки с понятным сообщением.
- Подготовить пример: библиотека PascalABC.NET и отдельное приложение, использующее её через уже реализованный `Reference`.

**Основные места:** модель/валидация проекта, BuildPipeline, ProjectArtifacts, существующий compiler API; новые samples и SDK tests.

**Критерий готовности:** библиотека собирается в Debug/Release, отдельное приложение компилируется и запускается с ней; проверены библиотека без пакетов и сценарий с NuGet-зависимостью. Поддержка Library не должна означать автоматическое обещание любых способов экспорта Pascal-модулей или упаковки в NuGet.

### Этап 3. Добавить ссылки между проектами — ProjectReference

**Зависимость:** проверенная сборка Library из этапа 2.

**Задачи:**

- Описать явные ссылки на другие `.pabcproj`, отдельно от `uses`, внешних DLL и PackageReference.
- Построить небольшой граф проектных зависимостей: порядок сборки, обнаружение циклов, отсутствие повторной сборки одного проекта в одной операции.
- Согласованно передавать конфигурацию, результаты библиотек и необходимые runtime-зависимости.
- Определить изоляцию выходных каталогов проектов и диагностику конфликтов имён до записи результатов.
- Определить контракт restore для нескольких проектов: переиспользовать существующий backend, не писать новый NuGet resolver; не вводить общий граф пакетов без проверки его семантики.
- Определить поведение clean явно; не удалять результаты зависимых проектов молча.

**Основные места:** модель проекта, новый небольшой оркестратор проектного графа поверх BuildPipeline, ProjectArtifacts и SDK tests.

**Критерий готовности:** приложение с несколькими библиотеками собирается и запускается; общая зависимость обрабатывается однократно; цикл и несовместимые результаты дают понятные ошибки; источники и чужие результаты сохраняются.

Это граф сборки проектов темы № 3, не реализация рабочих областей темы № 2. Формат solutions и графический интерфейс графа на этом этапе не обязательны.

### Этап 4. Подключить проектный контекст к редактору

**Задачи:**

- Выделить пригодный для редактора снимок контекста: главный файл, Files, конфигурация, явные DLL и выбранные compile assets пакетов.
- Подключить один выбранный клиент — классическую IDE или расширение VS Code — через общий API, а не повторную реализацию loader/restore.
- Обеспечить проектные ссылки для анализа кода и автодополнения; определить обновление контекста после изменения проекта или конфигурации.
- Использовать общие диагностики и команды сборки/запуска. Отладочную интеграцию рассматривать отдельно, без создания собственного отладчика.

**Основные места:** публичный build/project API и выбранный IDE/LSP-адаптер. Конкретные файлы адаптера определяются после выбора клиента.

**Критерий готовности:** редактор понимает зависимости, заданные только в `.pabcproj`, показывает диагностику с переходом к месту ошибки и использует ту же конфигурацию, что CLI. Наличие одной VS Code task не считается выполнением этого этапа.

### Этап 5. Добавить явную команду publish

**Задачи:**

- Определить контракт framework-dependent распространения для поддерживаемого профиля .NET 10.
- Добавить команду над существующим PackagePublisher, не смешивая публикацию с обычными build/run.
- Определить безопасный каталог публикации с учётом BaseOutputPath и AssemblyName; проверить пригодность текущего сервиса, у которого путь назначения связан с исходником.
- Включать только необходимые выбранные runtime/native assets и явно объявленные DLL, не все файлы NuGet-пакетов или соседних каталогов.
- Сохранить предыдущий успешный результат при ошибке публикации и не перезаписывать пользовательские каталоги без проверки принадлежности.

**Основные места:** BuildPipeline, CLI, ProjectArtifacts и существующий [PackagePublisher.cs](../NuGet/PascalABCNet.PackageServices/PackagePublisher.cs).

**Критерий готовности:** опубликованное приложение запускается из другого каталога при недоступности исходного NuGet-кэша, но с установленным требуемым .NET runtime. Self-contained, AOT и trimming в этот этап не входят.

### Этап 6. Рассмотреть инкрементальную сборку

**Зависимость:** стабильные правила входов/выходов и проектных ссылок. Оптимизацию добавлять после проверки корректности полного build.

**Задачи:**

- Определить fingerprint всех значимых входов: проекта, достижимых исходников/includes, конфигурации, версии компилятора, явных DLL, разрешённых package assets и результатов зависимых проектов.
- Разделить существующий cached restore и пропуск компиляции: это разные механизмы.
- Не считать старый EXE успешным результатом после неудачной сборки; проверять наличие полного набора ожидаемых outputs.
- Начать с пропуска полностью неизменившейся сборки, а не с новой системы пофайловой компиляции или PCU-кэша.

**Критерий готовности:** неизменившийся проект пропускает компиляцию; изменение любого значимого входа или потеря результата вызывает пересборку; тесты подтверждают отсутствие stale output как успешного результата.

### Общие правила для всех этапов

- Не менять обычный путь компилятора без SDK-контекста и не дублировать существующие NuGet/compiler services.
- Сохранять cache-based build/run: пакетные DLL не копируются в bin; независимая от кэша раскладка относится к publish.
- Для каждого этапа добавлять пример, автоматизированные проверки и запись о фактическом результате в этом журнале; обновлять README/DESIGN при изменении контракта.
- Изменения основного проекта обрамлять комментариями «Ермаков» с временем; коммиты без отдельного запроса не создавать.
- Не включать автоматически `pabc.workspace.json`, `pabcdeps`, offline export, LightPT, собственный resolver, универсальный MSBuild, произвольные TFM/RID и solutions.

**Рекомендуемый ближайший шаг:** этап 1 — диагностика и контракт API; затем Library. Это подготовит основу для проектных ссылок и подключения редактора.
