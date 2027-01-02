# PabcNuGet.Packager

Сборка `.nupkg` из готовой DLL и необязательных native/content-файлов.
Использует `PabcNuGet.Core` (`PackageBuilder`, `NuGet.Packaging` 7.9.0), без MSBuild и
`.NET SDK`-упаковки. Раскладка пакета описана в [nupkg-structure.md](../../docs/agent/nupkg-structure.md).

Запуск из корня репозитория:

```powershell
dotnet NuGetTools\PabcNuGet.Packager\bin\Release\net10.0\PabcNuGet.Packager.dll <dll> <packageId> <version> <author> <description> [targetFramework] [флаги]
```

```text
Использование: PabcNuGet.Packager <dll> <packageId> <version> <author> <description> [targetFramework]
  targetFramework по умолчанию: net10.0
  --native <path>  нативный файл (можно повторять)
  --rid <rid>      RID для --native (по умолчанию win-x64)
  --content <path> content-файл (можно повторять)
```

## Аргументы

| Аргумент | Назначение |
|---|---|
| `<dll>` | управляемая DLL; кладётся в `lib/<targetFramework>/<имя>.dll` |
| `<packageId>` | идентификатор пакета (проверяется `PackageIdValidator`) |
| `<version>` | версия NuGet (`NuGetVersion`); нормализуется в имени файла |
| `<author>` | автор(ы), непустая строка |
| `<description>` | описание, непустая строка |
| `[targetFramework]` | TFM для `lib/`, по умолчанию `net10.0` |
| `--native <path>` | native-файл → `runtimes/<rid>/native/<имя>`; можно повторять |
| `--rid <rid>` | RID для всех `--native`; по умолчанию `win-x64` |
| `--content <path>` | content-файл → `contentFiles/any/any/<имя>`; можно повторять |

Выходной файл — `<packageId>.<normalized version>.nupkg` в текущем каталоге; путь
печатается в stdout. Старые позиционные аргументы без флагов работают как раньше.

## Раскладка

| Что | Куда |
|---|---|
| управляемая DLL | `lib/<tfm>/<имя>.dll` |
| native | `runtimes/<rid>/native/<имя>` |
| content | `contentFiles/any/any/<имя>` + запись `contentFiles` в `.nuspec` |

Для content в `.nuspec` пишется `buildAction="None"` и `copyToOutput="true"`.
`ref/`, `build/`, `tools/` и `runtimes/<rid>/lib/` Packager не добавляет.
Одинаковые целевые пути запрещены: проверка идёт по всем записям без учёта регистра
(намеренно, ради кроссплатформенности), при коллизии — ошибка до записи файла.

## Примеры

Обычная упаковка:

```powershell
dotnet NuGetTools\PabcNuGet.Packager\bin\Release\net10.0\PabcNuGet.Packager.dll `
  NuGetTools\Demo\ChaseCipher\bin\Release\net10.0\ChaseCipher.dll `
  PabcNuGet.DocsSample 1.0.0 PascalABC.NET "Пример упаковки." net10.0
```

```text
D:\...\PabcNuGet.DocsSample.1.0.0.nupkg
```

Содержимое:

```text
_rels/.rels
PabcNuGet.DocsSample.nuspec
lib/net10.0/ChaseCipher.dll
[Content_Types].xml
package/services/metadata/core-properties/nuget.psmdcp
```

Native и content:

```powershell
$native = "$env:USERPROFILE\.nuget\packages\sqlitepclraw.lib.e_sqlite3\2.1.13\runtimes\win-x64\native\e_sqlite3.dll"
dotnet NuGetTools\PabcNuGet.Packager\bin\Release\net10.0\PabcNuGet.Packager.dll `
  NuGetTools\Demo\ChaseCipher\bin\Release\net10.0\ChaseCipher.dll `
  PabcNuGet.DocsNative 1.0.0 PascalABC.NET "Пример native/content." net10.0 `
  --native $native --rid win-x64 --content NuGetTools\Demo\NuGet.Config
```

Содержимое:

```text
contentFiles/any/any/NuGet.Config
lib/net10.0/ChaseCipher.dll
runtimes/win-x64/native/e_sqlite3.dll
```

Фрагмент `.nuspec`:

```xml
<contentFiles>
  <files include="contentFiles/any/any/NuGet.Config" buildAction="None" copyToOutput="true" />
</contentFiles>
```

## Ошибки

Все ошибки — короткое сообщение в stderr и exit 1, без стектрейса.

| Ситуация | Сообщение |
|---|---|
| два native/content с одинаковым именем | `Ошибка: Дублирующийся путь в пакете: runtimes/win-x64/native/e_sqlite3.dll` |
| нет native-файла | `Ошибка: Нативный файл не найден: <полный путь>` |
| нет content-файла | `Ошибка: Content-файл не найден: <полный путь>` |
| плохой RID | `Ошибка: Некорректный RID: ../x` |
| нет DLL | `Ошибка: DLL не найдена: <полный путь>` |
| плохая версия | `Ошибка: некорректная версия: bad` |
| плохой PackageId | `Ошибка: некорректный PackageId: bad id` |
| нет значения флага | `Не указано значение для --native.` |
| неизвестный флаг | `Неизвестный параметр: --bogus.` |

Дубликаты путей и остальные решения builder описаны в [DECISIONS.md](../../docs/agent/DECISIONS.md).
Для публикации готового `.nupkg` используйте `push` из [cli.md](cli.md) или
`dotnet nuget push` (см. [baget-local.md](baget-local.md)).
