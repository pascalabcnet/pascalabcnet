---
name: nuget-client-api
description: NuGet.Client 7.9.0 — поиск пакетов, версии, метаданные, сборка .nupkg из DLL, публикация; тестовый сервер BaGet. Использовать при написании кода прототипов NuGetTools.
---

Версия библиотек строго 7.9.0 (как в NuGet/PascalABCNet.PackageServices).

## Маршрутизация
- Поиск / версии / метаданные → references/protocol-search.md
- Публикация → references/protocol-push.md
- Сборка .nupkg из DLL → references/packaging-builder.md
- Локальный сервер → references/baget.md
Если references пусты или ответа нет — сначала выполни /docs-bootstrap.

## Правила
1. Паттерны вызова сначала смотреть в коде NuGet/PascalABCNet.PackageServices — они уже верны для 7.9.0.
2. Сигнатуры не выдумывать: сверять с XML-доками пакетов из global cache
   (%USERPROFILE%\.nuget\packages\nuget.protocol\7.9.0\lib\<tfm>\NuGet.Protocol.xml)
   или с исходниками NuGet/NuGet.Client на GitHub (тег 7.9.0) через webfetch.
3. Нашёл новое — дистиллируй в соответствующий references-файл
   (≤300 строк; шапка: версия, дата, источник).