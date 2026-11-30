---
name: pabc-nuget-map
description: Карта NuGet-инфраструктуры PascalABC.NET. Использовать при задачах про {$package}, restore, PackageServices, источники пакетов, global cache и для документа-схемы по задаче 1.
---

## Читать в этом порядке
1. NuGet/README.md — API PackageRestoreService, кеш, NuGet.Config, native assets
2. SDK_NUGET_PLAN.md — целевая архитектура: ResolvedPackageGraph, manifest, run/publish
3. tests/NuGetRestoreTests/README.md — режимы проверок; fixture-проекты уже строят локальные .nupkg

## Код (пути от корня)
- NuGet/PascalABCNet.PackageServices — restore backend (NuGet.Commands/ProjectModel/Protocol 7.9.0)
- NuGet/Shared — общий код
- Compiler — обработка директивы {$package}
- PascalABCNet.CompilerController / CompilerWorker — IPC компиляции
- NETGenerator — deps.json, native-зависимости
- CodeCompletion — IntelliSense по пакетам

## Задача 1: документ-схема
Результат: docs/agent/nuget-infrastructure.md.
Схема: {$package} → compiler → PackageRestoreService → ResolvedPackageGraph → compile references.
Ответить: как выполняется restore; какие библиотеки NuGet.Client в поставке; как определяется
global cache; как хранятся ID/Version; как работают источники; что переиспользовать.
Не дублировать NuGet/README.md — ссылаться. Restore не переписывать.