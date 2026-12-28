# Архитектурные решения

## 2026-11-30 — `PABCNET_LEGACY_ONLY=false` для modern/net10-сборок
Dual-target проекты (`CodeCompletion`, `PascalABCLanguageInfo`, `PascalABCNet.LanguageServices`)
по умолчанию собираются как net472: `Directory.Build.props` выставляет
`PABCNET_LEGACY_ONLY=true`, пока `TargetFramework != net10.0` и флаг не задан.
Из-за порядка импорта props явный `-p:TargetFramework=net10.0` не помогает.
Решение: все команды сборки/тестов modern-кода передают `-p:PABCNET_LEGACY_ONLY=false`;
канонические команды — в AGENTS.md. `Directory.Build.props` не меняли (задело бы
весь репозиторий и legacy-сборки).

## 2026-11-30 — Newtonsoft.Json 13.0.3 в LanguageServices
`PascalABCNet.LanguageServices/InlineCompletionProtocol.cs` использует Newtonsoft.Json,
но ссылки на пакет в проекте не было (upstream-баг: net10-сборка падала с CS0246).
Решение: добавить `PackageReference Newtonsoft.Json 13.0.3` в
`PascalABCNet.LanguageServices.csproj`; версия уже есть в global cache.
`packages.lock.json` тестов перегенерирован `dotnet restore --force-evaluate`,
дифф — одна строка транзитивной зависимости.

## 2026-11-30 — Падение LSP-теста версий — upstream-дефект
Тест `Program.cs:788` (переключение 1.1.0 → 1.0.0) воспроизводится 2/2 после
сборки `bin-net10`. Гипотеза: кэш IntelliSense-моделей в LanguageServer не
возвращает DLL исходной версии. К restore/search/pack отношения не имеет;
вне скоупа Проекта №1. При необходимости — issue в pascalabcnet/pascalabcnet
с воспроизведением.

## 2026-11-30 — NuGetTools изолирован от корневого Directory.Build.props
Корневой props задаёт `PABCNET_LEGACY_ONLY`/`PABCNET_MODERN` и уводит вывод
dual-target проектов в корневой `bin-net10`. Консольным прототипам это не нужно.
`NuGetTools/Directory.Build.props` пустой: MSBuild останавливает поиск props
на ближайшем файле, наследование корневого не происходит. Все проекты
NuGetTools — чистый net10.0 и собираются без флага `PABCNET_LEGACY_ONLY=false`.

## 2026-11-30 — Package Builder: сигнатура и выходной файл
`PabcNuGet.Packager <dll> <packageId> <version> <author> <description> [targetFramework]`,
targetFramework по умолчанию `net10.0`. Аргументы позиционные, без флагов — минимум
ветвящейся логики. DLL кладётся в `lib/<tfm>/<имя>.dll` (`PhysicalPackageFile`),
выходной файл — `<Id>.<normalized Version>.nupkg` в текущем каталоге (путь печатается).
Ошибки (нет DLL, невалидные version/PackageId, пустые author/description, число
аргументов) — короткое сообщение и exit 1, без стектрейса.
## 2026-11-30 — Программная публикация: сигнатура push и ApiKey
`PabcNuGet.Cli push <nupkg> --source <url> --api-key <key>`; источник и ключ обязательны,
без них — ошибка и exit 1. Используется `PackageUpdateResource.Push` (NuGet.Protocol 7.9.0)
с `skipDuplicate: false`: 409 → «пакет уже существует», 401/403 → сообщение о ключе/доступе.
`allowInsecureConnections` включается только для http-loopback (127.0.0.1/localhost) — BaGet.
ApiKey нигде не хранится: передаётся только аргументом командной строки; ключ тестового
BaGet задаётся в `baget.ps1` через env `ApiKey`.

## 2026-12-08 — PabcNuGet.Core: публичный API, CLI/Packager — тонкие фронтенды
`NuGetTools/PabcNuGet.Core` (net10.0 classlib, NuGet.Protocol/Packaging 7.9.0) — единственное
место логики NuGet и пользовательских ошибок. Публичный API:
`PackageSearch.SearchAsync/GetVersionsAsync/GetMetadataAsync` (record `PackageInfo`),
`PackageFactory.CreatePackage(PackRequest)` и `PackagePublisher.PushAsync`.
Ошибки — `PabcNuGetException` с готовым текстом; «не найдено» и пустой поиск возвращаются
как `null`/пустой список, чтобы CLI сохранил прежние stdout-сообщения и коды возврата.
CLI и Packager только разбирают аргументы и печатают; внешние сигнатуры команд и тексты
вывода не менялись (DEMO.md и run-demo.ps1 работают без правок). Ветвящаяся логика Core
покрыта assert-тестами: выбор последней стабильной версии и маппинг 401/403/409.

## 2026-12-08 — Валидация входов в Core; CancellationToken отложен
Проверка пустых source/apiKey/term/id и отсутствующих файлов перенесена в Core
(`InputGuard`, guard-броски `PabcNuGetException` с прежними текстами CLI). CLI-парсер
оставляет только разбор аргументов/usage; для `push` без `--source` передаёт пустую
строку, чтобы Core выдал «Не указан источник…», а не ушёл на nuget.org.
`CancellationToken` в публичный API не добавлен: потребителя пока нет, отмена
не требуется консольным прототипам. Отсрочка до появления GUI/долгих операций.

## 2026-12-08 — native/content в PackageFactory; CancellationToken отложен
`PackRequest` расширен обратно совместимо: `NativeFiles` (`NativeFile(Path, Rid)`) и `ContentFiles`.
Без новых полей поведение прежнее — только `lib/<tfm>/`. Native кладётся в
`runtimes/<rid>/native/<имя файла>`; RID проверяется `InputGuard.Rid` (не пустой, без `/` и `\`,
не `.`/`..`). Content кладётся в `contentFiles/any/any/<имя файла>`, в nuspec пишется
`ManifestContentFiles` с `buildAction=None`, `copyToOutput=true`.
Packager сохраняет прежние позиционные аргументы и `[targetFramework]`; добавлены
`--native`, `--rid` (по умолчанию `win-x64`, применяется ко всем native) и `--content`.
`ref/`, `build/`, `tools/` и `runtimes/<rid>/lib/` в builder не добавляем: потребителя нет.
`CancellationToken` в публичном API по-прежнему отсутствует: нет потребителя, отложено до GUI
и длительных операций.

## 2026-12-08 — ChaseCipher: односторонний шифр, BigInteger, латиница
`NuGetTools/Demo/ChaseCipher` — демонстрационная библиотека с одним публичным методом
`Chase.Encrypt(string)`. Алгоритм повторяет эталонный Python: таблица 3×10, множитель 9,
`BigInteger` для нижнего числа (на словах >19 символов `long` переполняется), верхняя
строка дополняется `'1'`, индекс столбца ищется через `cols.IndexOf(c)`, а не `c - '0'`.
`ToUpperInvariant` сохраняет поведение эталона: валидны только `A–Z` и `@`, строчные
греческие `φ/ω/λ` после upper недоступны. Пустая строка и неизвестный символ —
`ArgumentException` с понятным текстом. Расшифровки нет: шифр односторонний.

## 2026-12-08 — guard дубликатов путей в PackageFactory
`PackageFactory` собирает все целевые пути (`lib/<tfm>/...`, `runtimes/<rid>/native/...`,
`contentFiles/any/any/...`) в `HashSet` с `OrdinalIgnoreCase`; при повторном пути
бросает `PabcNuGetException("Дублирующийся путь в пакете: <путь>")` до записи `.nupkg`.
Это защищает от молчаливой перезаписи двух одноимённых native/content-файлов.

## 2026-12-29 — BaGet вне репозитория; bootstrap через pinned commit
Перенос `BaGet`/`BaGetData` в репозиторий отменён: исходники и данные сервера остаются
вне репо, `.gitignore` не расширяется, данные не трогаются. Воспроизводимость
обеспечивает `baget.ps1`: если каталога исходников нет, он клонирует
`https://github.com/loic-sharma/BaGet.git` во внешний путь, переключается на
зафиксированный commit `5a8502ca4e3b21acd369d4a98c2529dac2d81cfe` и применяет
`baget-local/baget.patch`, если тот есть. Патч коммитится только при локальных правках
upstream; сами исходники BaGet в git не попадают. Текущий `git status --porcelain` BaGet
пуст, поэтому патч не создавался.
