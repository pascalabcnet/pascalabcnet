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