---
description: Разовое наполнение references скилла nuget-client-api (NuGet.Client 7.9.0 + BaGet)
---
1. Собери NuGet-библиотеку командой из AGENTS.md (раздел "Сборка")
2. Из XML-доков global cache и кода NuGet/PascalABCNet.PackageServices извлеки точные сигнатуры
   и минимальные рабочие примеры, запиши в .opencode/skills/nuget-client-api/references/:
   - PackageSearchResource, FindPackageByIdResource, PackageMetadataResource → protocol-search.md
   - PackageUpdateResource.Push → protocol-push.md
   - PackageBuilder, ManifestMetadata, Files → lib/net10.0/ → packaging-builder.md
3. BaGet: через webfetch возьми README github.com/loic-sharma/BaGet → baget.md
   (запуск docker/dotnet, ApiKey, v3/index.json, проверка push).
Каждый файл ≤300 строк, шапка: версия, дата, источник. NuGet/README.md не дублировать.