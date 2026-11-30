# NuGet-инфраструктура PascalABC.NET — обзор (этап 1)

Дата: 2026-11-30. Версия NuGet.Client: 7.9.0. Подробности API restore — в
`NuGet/README.md`; здесь схема и ответы на вопросы ТЗ, без дублирования.

## 1. Схема pipeline

```text
{$package Id Version}            главный файл или unit
  -> modern parser               compiler_directive_package
  -> Compiler.RestoreModulePackages (Compiler/Compiler.cs:911)
       собирает требования, запрещает молчаливую замену уже выбранной версии
  -> PackageRestoreService.RestoreAsync (NuGet/PascalABCNet.PackageServices/PackageRestoreService.cs:26)
       in-memory PackageSpec -> RestoreRunner -> project.assets.json
  -> ResolvedPackageGraph (PackageRestoreModels.cs)
       CompileAssemblies | RuntimeAssemblies | NativeLibraries
  -> семантика/компиляция по CompileAssemblies
  -> PackageRuntimeManifestWriter (Compiler/Compiler.cs:1947)
       <программа>.deps.json + additionalProbingPaths в runtimeconfig.json
  -> dotnet <программа>.exe загружает DLL из global NuGet cache
```

Ключевое: restore выполняется внутри библиотеки, без `dotnet restore`,
сгенерированного `.csproj` и установленного SDK; повторный restore — no-op.
Параллельные запросы компилятора и IntelliSense сериализуются файловой
блокировкой `PascalABCNET.restore` в `RestoreDirectory`.

## 2. Ответы на вопросы ТЗ

### 2.1 Как сейчас выполняется restore

`RestoreAsync` валидирует точные версии, строит `PackageSpec`/`DependencyGraphSpec`
в памяти и вызывает `RestoreRunner.RunAsync` из `NuGet.Commands`; затем читает
`project.assets.json` через `LockFileFormat` и превращает выбранный target в
`ResolvedPackageGraph`. Ошибки NuGet приходят как `PackageRestoreException` с
кодами `NU...`; `ForceRestore` отключает no-op, `LocalPackagesOnly` запрещает сеть.
Файлы: `PackageRestoreService.cs` (`RestoreAsync`, `RestoreCoreAsync`),
`PackageRestoreModels.cs`, `RestoreEnvironment.cs`. Поддерживаются target
`net10.0` и `net10.0-windows10.0.19041.0`, RID `win-x64`/`linux-x64`.
Restore не переписываем — переиспользуем этот сервис.

### 2.2 Какие библиотеки NuGet.Client входят в поставку

Прямые `PackageReference` (`PascalABCNet.PackageServices.csproj`): `NuGet.Commands`,
`NuGet.ProjectModel`, `NuGet.Protocol` — все 7.9.0. Транзитивные из
`packages.lock.json` (закоммичен, `CopyLocalLockFileAssemblies`): `NuGet.Common`,
`NuGet.Configuration`, `NuGet.Credentials`, `NuGet.DependencyResolver.Core`,
`NuGet.Frameworks`, `NuGet.LibraryModel`, `NuGet.Packaging`, `NuGet.Versioning` —
все 7.9.0. Отдельно закреплён `System.Security.Cryptography.Pkcs` 8.0.2 вместо
уязвимого 8.0.1. В поставку `bin-net10` попадают DLL библиотеки и эти зависимости.

### 2.3 Как определяется global NuGet cache

Приоритет: явный `PackageRestoreRequest.PackagesDirectory` → иначе
`SettingsUtility.GetGlobalPackagesFolder(settings)`, то есть `NUGET_PACKAGES`,
затем `globalPackagesFolder` из NuGet.Config (относительный путь считается от
конфига), затем default `%USERPROFILE%\.nuget\packages` (Linux — `~/.nuget/packages`).
`RestoreEnvironment.cs:48`. Рядом, но отдельно — скрытый `RestoreDirectory`
(`%LOCALAPPDATA%\PascalABC.NET\NuGet\Restore\<sha256 пути программы>`): там
`project.assets.json`, рядом с `.pas` ничего не создаётся.

### 2.4 Как хранятся Package ID и Version

Вход — `PackageRequirement(Id, Version)` с точной строкой версии; ID проверяется
`PackageIdValidator`, версия — `NuGetVersion.TryParse`; два разных требования
одного ID дают `ArgumentException`. Внутри NuGet работает с `NuGetVersion` и
`VersionRange` `[v,v]`; наружу версия отдаётся `ToNormalizedString()`.
Layout кеша: `<cache>/<id в нижнем регистре>/<normalized version>/` с `ref/<tfm>/`,
`lib/<tfm>/`, `runtimes/<rid>/native/` и `.nuspec`; абсолютные пути собираются из
`lockFile.PackageFolders` + `library.Path` (`PackageRestoreService.cs:150-170`).

### 2.5 Как система работает с источниками

Настройки читаются `Settings.LoadDefaultSettings` от папки программы вверх по
дереву + пользовательские/машинные (`XPlatMachineWideSetting`); `NuGetConfigFile`
загружает один файл, `ConfigurationDirectory` задаёт начало поиска. Действует
штатная иерархия NuGet.Config, включая `<clear/>`, отключённые источники и
относительные пути. Если секции `packageSources` нет и источники не настроены —
подставляется `https://api.nuget.org/v3/index.json`; явный `<clear/>` или пустой
список не обходится и даёт ошибку. `Request.Sources` переопределяет конфиг,
пустой список — ошибка. Пользовательский конфиг не переписывается.
Файл: `RestoreEnvironment.cs:8-47`; просмотр — `PackageRestoreService.GetConfiguration`.

### 2.6 Что переиспользуем

| Задача | Готовый компонент | Ссылка |
|---|---|---|
| 2. Поиск в nuget.org | `NuGet.Protocol`: `PackageSearchResource`, `PackageMetadataResource`, `FindPackageByIdResource` | `.opencode/skills/nuget-client-api/references/protocol-search.md` |
| 3. Локальный BaGet | BaGet: docker/`dotnet BaGet.dll`, ApiKey, `v3/index.json` | `references/baget.md` |
| 4. DLL → .nupkg | `PackageBuilder`/`ManifestMetadata`, `AddFiles(..., "lib/net10.0/")`; fixture-подход из `tests/NuGetRestoreTests` | `references/packaging-builder.md` |
| 5. Публикация и поиск | `PackageUpdateResource.Push`; поиск — компонент задачи 2 | `references/protocol-push.md` |

Restore/search по источникам уже есть в `PackageDiscoveryService.cs` — брать
паттерны оттуда, а не писать заново.

## 3. Проверено на практике

- Сборка net10: `dotnet build ... -p:PABCNET_LEGACY_ONLY=false` (см. `AGENTS.md`).
- `scripts\build-net10-runtime.ps1` собирает `bin-net10` — prerequisite LSP-тестов.
- Smoke: `pabcnetcclear smoke.pas` с `{$package Newtonsoft.Json 13.0.3}` → OK;
  `dotnet smoke.exe` → `{"answer":42}`, DLL из global cache.
- Матрица режимов и известные падения: `docs/agent/PROGRESS.md`,
  `docs/agent/KNOWN-ISSUES.md`. Критический путь этапа 1 зелёный.

## 4. Границы этапа 1

GUI, module-level packages и LSP в этапе 1 не разрабатываем и не проверяем как
продукт; они остаются в существующем коде и отмечены в KNOWN-ISSUES. Задача
этапа — консольные прототипы: DLL → .nupkg → publish → search.