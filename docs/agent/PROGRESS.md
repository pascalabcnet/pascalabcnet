# Прогресс этапа 1 — Проект №1 (DLL → .nupkg → publish → search)

## Задачи
- [ ] 1. Документ-схема инфраструктуры → docs/agent/nuget-infrastructure.md
- [ ] 2. Поиск пакетов nuget.org (ID, Version, Description, Authors, зависимости, список версий)
- [ ] 3. Локальный репозиторий BaGet (push / download / версии / поиск)
- [ ] 4. Package Builder: DLL → MyLibrary.1.0.0.nupkg (net10.0)
- [ ] 5. Публикация из программы + поиск опубликованного пакета

## Журнал
- 2026-12-01: настройка OpenCode; созданы скиллы pabc-nuget-map, nuget-client-api и команда /docs-bootstrap.
- 2026-11-30: bootstrap выполнен: references созданы (protocol-search, protocol-push, packaging-builder, baget; NuGet.Client 7.9.0).
  Найден и починен upstream-баг: LanguageServices без ссылки Newtonsoft.Json 13.0.3;
  современная сборка требует `-p:PABCNET_LEGACY_ONLY=false`.
- 2026-11-30: NuGetRestoreTests (offline): 7 PASS; LSP-тест возврата версии 1.1.0→1.0.0 падает.
  Без `-p:PABCNET_LEGACY_ONLY=false` тесты не собираются (CS1061, legacy net472).