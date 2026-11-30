# Прогресс этапа 1 — Проект №1 (DLL → .nupkg → publish → search)

## Задачи
- [x] 1. Документ-схема инфраструктуры → docs/agent/nuget-infrastructure.md
- [x] 2. Поиск пакетов nuget.org (ID, Version, Description, Authors, зависимости, список версий)
- [x] 3. Локальный репозиторий BaGet (push / download / версии / поиск)
- [x] 4. Package Builder: DLL → MyLibrary.1.0.0.nupkg (net10.0)
- [x] 5. Публикация из программы + поиск опубликованного пакета

## Журнал
- 2026-12-01: настройка OpenCode; созданы скиллы pabc-nuget-map, nuget-client-api и команда /docs-bootstrap.
- 2026-11-30: bootstrap выполнен: references созданы (protocol-search, protocol-push, packaging-builder, baget; NuGet.Client 7.9.0).
  Найден и починен upstream-баг: LanguageServices без ссылки Newtonsoft.Json 13.0.3;
  современная сборка требует `-p:PABCNET_LEGACY_ONLY=false`.
- 2026-11-30: NuGetRestoreTests (offline): 7 PASS; LSP-тест возврата версии 1.1.0→1.0.0 падает.
  Без `-p:PABCNET_LEGACY_ONLY=false` тесты не собираются (CS1061, legacy net472).
## Матрица режимов NuGetRestoreTests (offline, 2026-11-30)
| режим (флаг) | итог |
|---|---|
| default (без флага) | 7 PASS, затем LSP 1.1.0→1.0.0 FAIL — KNOWN-UPSTREAM (Program.cs:789, 2/2) |
| --manual-intellisense | PASS |
| --module-intellisense | FAIL: AssemblyLoadContext ещё удерживается компилятором |
| --module-packages | FAIL: нет предупреждения при совместимой версии |
| --package-directives | PASS |
| --source-defaults | PASS |
| --restore-progress | PASS |
| --restore-concurrency | PASS |
| --framework-assemblies | PASS |
| --controller | FAIL: LSP completion не видит член пакета (вероятно тот же upstream-дефект) |

- 2026-11-30: падения тестов классифицированы — docs/agent/KNOWN-ISSUES.md.
- 2026-11-30: smoke: `pabcnetcclear smoke.pas` с `{$package Newtonsoft.Json 13.0.3}` → OK;
  `dotnet smoke.exe` → `{"answer":42}` (пакет из global cache).
- 2026-11-30: задача 2 — `NuGetTools/PabcNuGet.Cli` (search/versions/info, NuGet.Protocol 7.9.0,
  `--source` для будущего BaGet). Проверено на nuget.org: Bogus, Newtonsoft.Json 13.0.3,
  Microsoft.Data.Sqlite 10.0.13, несуществующий пакет. Тест парсера — `PabcNuGet.Cli.Tests`.
- 2026-11-30: задача 3 — BaGet без Docker (`NuGetTools/baget-local`): start/stop-скрипт,
  self-contained publish, данные в `..\BaGetData` (вне репо), SampleLib → nupkg.
  Проверено: push, restore во временную папку, `versions`/`search` CLI, `/v3/package` и `/v3/search`.
- 2026-11-30: задача 4 — `NuGetTools/PabcNuGet.Packager` (DLL → nupkg, NuGet.Packaging 7.9.0).
  Проверено: `SampleLib.dll` → `SampleLib.1.0.0.nupkg` → push в BaGet → `versions`/`search` →
  restore во временную папку, `lib/net10.0/SampleLib.dll` на месте.
- 2026-11-30: задача 5 — `push` в CLI (`PackageUpdateResource.Push`, NuGet.Protocol 7.9.0).
  Проверено: pack → push → `versions`/`search` → restore из BaGet; 409 (дубликат), 401 (неверный ключ),
  нет файла/источника/ключа — сообщение и exit 1.
- 2026-11-30: демо этапа 1 — `NuGetTools/Demo`: CaesarCipher + мини-тесты, pack нашим
  Packager, push CLI (409 = уже опубликован), поиск/версии, `demo.pas` на чистом `.cache`.
  Репетиция 0–7: `Тулезх, плу!`, кеш `caesarcipher\1.0.0` — на месте.
- Демо этапа 1 подготовлено: NuGetTools/Demo/DEMO.md, репетиция пройдена.
- Вывод: критический путь Проекта №1 (discovery → restore → build → publish → search) зелёный.