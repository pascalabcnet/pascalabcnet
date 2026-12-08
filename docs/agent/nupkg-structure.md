# Структура .nupkg и упаковка native/content

Версия: NuGet.Client 7.9.0. Дата: 2026-12-08.
Источники: пакеты из global cache (`%USERPROFILE%\.nuget\packages`), XML-доки и reflection
NuGet.Packaging 7.9.0, `NuGet/README.md`. Список NuGet.Client DLL — в
`docs/agent/nuget-infrastructure.md`.

## 1. Контейнер

`.nupkg` — ZIP (OPC). Обязательные части:

| путь | назначение |
|---|---|
| `<id>.nuspec` | метаданные: id, version, authors, description, dependencies, contentFiles |
| `[Content_Types].xml` | MIME-типы частей OPC |
| `_rels/.rels` | связи OPC, указывают на nuspec |
| `package/services/metadata/core-properties/*.psmdcp` | служебные свойства пакета |

Дальше — полезная нагрузка по соглашениям NuGet.

## 2. Раскладка полезной нагрузки

| путь | что кладут | когда используется |
|---|---|---|
| `lib/<tfm>/` | managed DLL | compile + runtime |
| `ref/<tfm>/` | reference assembly | только compile |
| `runtimes/<rid>/lib/<tfm>/` | managed DLL под RID | compile/runtime для RID |
| `runtimes/<rid>/native/` | `.dll`, `.so`, `.dylib` | runtime, копируется в вывод |
| `contentFiles/any/any/` | файлы content v2 | по правилам nuspec |
| `build/` | `.props`, `.targets` | импорт в проект потребителя |
| `tools/` | утилиты, скрипты | вручную или через `build/` |

`lib/` и `ref/` взаимоисключающи по смыслу: если есть `ref/`, компилятор берёт его,
а `lib/` остаётся для runtime. В наших пакетах `ref/` пока не используем.

### Выбор TFM

NuGet выбирает ближайшую совместимую группу: точное совпадение, затем совместимый
TFM, затем `netstandard2.0`. Для net10.0 подходят `net10.0`, `net9.0`, …,
`netstandard2.0`. Пустой файл `_._` означает «ассетов нет» и часто стоит в
meta-пакетах и в чужих TFM-группах.

## 3. Native

RID — идентификатор платформы: `win-x64`, `win-arm64`, `linux-x64`, `osx-arm64`.
RID-граф задаёт совместимость (`win-x64` → `win` → `any`); конкретный RID точнее
fallback-а.

Native-файлы лежат в `runtimes/<rid>/native/`. При restore NuGet записывает их в
`project.assets.json` как `runtimeTargets` с `assetType: native`. При сборке
`.deps.json` содержит запись `runtimes/<rid>/native/<file>`; host (`dotnet`)
ищет файл по этому манифесту и путям probing. В PascalABC.NET путь к global cache
добавляется в `additionalProbingPaths` — см. `docs/agent/nuget-infrastructure.md`.

`runtimes/<rid>/lib/<tfm>/` — managed-ассеты, зависящие от RID; `native/` — только
бинарники, без TFM.

## 4. contentFiles

`contentFiles/any/any/<file>` — content v2, не привязанный к TFM/RID. В nuspec
описывается так:

```xml
<contentFiles>
  <files include="contentFiles/any/any/appsettings.json"
         buildAction="None" copyToOutput="true" />
</contentFiles>
```

`buildAction` — действие MSBuild (`None`, `Content`, `Compile`); `copyToOutput` —
копировать ли в выходную папку. `any/any` — язык и TFM; для C# обычно `cs/any`.
Мы используем `any/any`, `None`, `copyToOutput=true`.

## 5. Кто создаёт пакет

Штатный путь:

```
dotnet pack
  → NuGet.Build.Tasks.Pack (MSBuild-задача)
  → PackTask
  → NuGet.Packaging.PackageBuilder
  → .nupkg
```

`PackageBuilder` — нижний слой: принимает `ManifestMetadata` и файлы
(`PhysicalPackageFile`), сам пишет nuspec и OPC-контейнер. Мы вызываем его напрямую
из `PabcNuGet.Core`, без MSBuild и .NET SDK — это требование руководителя.
`dotnet pack` в наших прототипах не участвует.

## 6. Образцы в global cache

| пакет | что демонстрирует |
|---|---|
| `Newtonsoft.Json 13.0.3` | `lib/` для net20…net6.0 и netstandard1.0/1.3/2.0; выбор TFM и fallback; группы зависимостей по TFM |
| `Microsoft.Data.Sqlite 10.0.13` | meta-пакет: только `lib/netstandard2.0/_._`, реальные ассеты и зависимости в `Microsoft.Data.Sqlite.Core` |
| `SQLitePCLRaw.lib.e_sqlite3 2.1.13` | `runtimes/<rid>/native/e_sqlite3.dll` для win-x64/x86/arm64, linux, osx; `buildTransitive` |
| `MathNet.Numerics.MKL.Win-x64 3.0.0` | native `libMathNetNumericsMKL.dll` + вторичная `libiomp5md.dll` (OpenMP); `build/` и `buildTransitive` |
| `Microsoft.ML.LightGbm 5.0.0` | managed `lib/netstandard2.0` и транзитивная цепочка до `LightGBM 4.6.0`, где лежат native `lib_lightgbm.dll`/`.so`/`.dylib` |

Эти пакеты уже проверены restore-ом; своих C-бинарников не собираем.

## 7. Что используем в задаче 7

- `lib/<tfm>/` — managed DLL (как раньше);
- `runtimes/<rid>/native/` — флаг `--native`, RID `--rid` (по умолчанию `win-x64`);
- `contentFiles/any/any/` + nuspec `contentFiles` — флаг `--content`.

`ref/`, `build/`, `tools/`, `runtimes/<rid>/lib/` в builder пока не добавляем:
потребителя нет. Это осознанное ограничение, а не недоделка.
