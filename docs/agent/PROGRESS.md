# Прогресс этапа 1 — Проект №1 (DLL → .nupkg → publish → search)

## Задачи
- [x] 1. Документ-схема инфраструктуры → docs/agent/nuget-infrastructure.md
- [x] 2. Поиск пакетов nuget.org (ID, Version, Description, Authors, зависимости, список версий)
- [x] 3. Локальный репозиторий BaGet (push / download / версии / поиск)
- [x] 4. Package Builder: DLL → MyLibrary.1.0.0.nupkg (net10.0)
- [x] 5. Публикация из программы + поиск опубликованного пакета
- [x] 6. PabcNuGet.Core (публичный API) + тонкие CLI/Packager
- [x] 7. Структура .nupkg, native/content в builder
- [x] 8. Демо ChaseCipher (множитель 9), guard дубликатов путей

## Журнал
- 2026-12-01: настройка OpenCode; скиллы pabc-nuget-map, nuget-client-api, /docs-bootstrap.
- 2026-11-30: bootstrap references (NuGet.Client 7.9.0); починен upstream-баг LanguageServices
  (Newtonsoft.Json 13.0.3); modern-сборка требует `-p:PABCNET_LEGACY_ONLY=false`.
- 2026-11-30: NuGetRestoreTests (offline): 7 PASS; LSP 1.1.0→1.0.0 FAIL — KNOWN-UPSTREAM.
  Остальные режимы: --manual/--package/--source/--restore-progress/--restore-concurrency/
  --framework PASS; --module-intellisense/--module-packages/--controller FAIL → KNOWN-ISSUES.md.
- 2026-11-30: smoke: `{$package Newtonsoft.Json 13.0.3}` → OK, `dotnet smoke.exe` → `{"answer":42}`.
- 2026-11-30: задача 2 — `NuGetTools/PabcNuGet.Cli` (search/versions/info, `--source`).
  Проверено на nuget.org: Bogus, Newtonsoft.Json 13.0.3, Microsoft.Data.Sqlite 10.0.13.
- 2026-11-30: задача 3 — BaGet без Docker (`NuGetTools/baget-local`), данные вне репо;
  push, restore, `versions`/`search`, `/v3/package`, `/v3/search`.
- 2026-11-30: задача 4 — `PabcNuGet.Packager` (DLL → nupkg); push → versions/search → restore.
- 2026-11-30: задача 5 — `push` в CLI (`PackageUpdateResource.Push`); 409/401, ошибки аргументов.
- 2026-11-30: демо этапа 1 — `NuGetTools/Demo`: CaesarCipher, pack/push/search/versions,
  `demo.pas` на чистом `.cache` → `Тулезх, плу!`; репетиция 0–7 пройдена.
- 2026-12-08: задача 6 — `PabcNuGet.Core` (PackageSearch/PackageFactory/PackagePublisher),
  CLI/Packager — тонкие фронтенды, внешние сигнатуры не менялись.
  Сборка slnx: 0 предупреждений; тесты CLI/Core OK; `run-demo.ps1` → «ИТОГ: демо пройдено.».
- 2026-12-08: задача 7 — шаг 0: валидация входов в Core (`InputGuard`), CLI только парсит/печатает;
  CancellationToken отложен. Коммит `e6128319f`.
- 2026-12-08: задача 7 — шаг 1: `docs/agent/nupkg-structure.md` (раскладка, TFM, RID, native, content, pack API).
- 2026-12-08: задача 7 — шаг 2: `PackRequest.NativeFiles/ContentFiles`, Packager `--native/--rid/--content`;
  старые аргументы без флагов работают как раньше.
- 2026-12-08: задача 7 — шаг 3: `PabcNuGet.NativeSample 1.0.0` (`SampleLib.dll` + `e_sqlite3.dll`,
  RID win-x64) → BaGet; restore во временную папку: native в global cache и output,
  `project.assets.json`/`deps.json` содержат `assetType: native`, `rid: win-x64`.
  Сборка 0 предупреждений; тесты OK; `run-demo.ps1` → «ИТОГ: демо пройдено.».
- 2026-12-08: задача 8 — guard дубликатов путей в `PackageFactory` (`44f06eb7b`):
  два одноимённых native/content-файла → `PabcNuGetException`, без молчаливой перезаписи.
- 2026-12-08: задача 8 — `ChaseCipher` (`BigInteger`, только A–Z/@), `demo-chase.pas`,
  `run-chase-demo.ps1`: pack → push → versions/search → `ODBPNO`/`LCφλPCU`,
  кеш `chasecipher\1.0.0`. Регрессия: сборка 0 предупреждений; Core/Cli/Chase тесты OK;
  `run-demo.ps1` → «ИТОГ: демо пройдено.».
- 2026-12-29: пользовательская документация `NuGetTools/docs/` (README, cli, packager, core-api,
  baget-local, demo); примеры проверены, ссылки валидны.
- 2026-12-29: BaGet bootstrap: pin `5a8502c`, auto-clone/checkout в `baget.ps1` (+ опциональный `baget.patch`); исходники/данные вне репо.
- Вывод: критический путь Проекта №1 (discovery → restore → build → publish → search) зелёный.
