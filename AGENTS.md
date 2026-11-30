# Проект: NuGet-пакеты PascalABC.NET (диплом, Проект №1, этап 1)

Цель этапа: DLL → .nupkg → publish → search, консольные прототипы.
GUI, обновление пакетов и интеграция в IDE — НЕ сейчас.

## Правила
- Новый код — только в NuGetTools/ (net10.0, отдельный sln). Upstream-файлы не менять
  без явной просьбы; диффы минимальны, ничего не переформатировать.
- NuGet.Client — строго 7.9.0, как в NuGet/PascalABCNet.PackageServices. packages.lock.json коммитить.
- Restore не переписывать — переиспользовать PackageRestoreService.
- Перед работой с NuGet-кодом репозитория загрузи скилл pabc-nuget-map;
  перед написанием кода прототипов — nuget-client-api.
- Если references скилла nuget-client-api пусты — сначала выполни /docs-bootstrap.
- Перед коммитом — /ponytail-review.

## Сборка (тихий вывод, без админа)
- NuGet-библиотека: dotnet build NuGet\PascalABCNet.NuGet.slnx -c Release -v q --nologo -p:PABCNET_LEGACY_ONLY=false
- Тесты: dotnet run --project tests\NuGetRestoreTests\NuGetRestoreTests.csproj -c Release -p:PABCNET_LEGACY_ONLY=false
- NuGetTools (появится в задаче 2): dotnet build NuGetTools\PabcNuGet.slnx -c Release -v q --nologo
- scripts\build-net10-runtime.ps1 собирает bin-net10 — prerequisite для LSP-тестов.
- Флаг PABCNET_LEGACY_ONLY=false обязателен для modern/net10-проектов репозитория:
  без него dual-target собирается как net472 → CS1061/CS0117 про PABCNET_MODERN.
- ЗАПРЕЩЕНО: _RegisterHelixNUnit.bat, _GenerateAllSetups.bat, _RebuildReleaseAndRunTests.bat,
  сборка PascalABCNET.sln целиком; не читать bin/, Release/, TestSuite/ без нужды.

## Память
- В конце каждой сессии обновляй docs/agent/PROGRESS.md (≤50 строк; старое сжимай).
- Архитектурные решения записывай в docs/agent/DECISIONS.md и сохраняй в memory tool.
- Документация — по-русски, идентификаторы — по-английски.