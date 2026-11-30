# Сборка .nupkg из DLL — NuGet.Packaging 7.9.0

- Версия: NuGet.Packaging 7.9.0 (net8.0)
- Дата: 2026-11-30
- Источники: XML-доки `~/.nuget/packages/nuget.packaging/7.9.0/lib/net8.0/NuGet.Packaging.xml`,
  reflection по `NuGet.Packaging.dll` 7.9.0. Пример скомпилирован под net10.0.

Пространства имён: `NuGet.Packaging`, `NuGet.Packaging.Core`, `NuGet.Versioning`, `NuGet.Frameworks`.
Пакет `NuGet.Packaging` приходит транзитивно с `NuGet.Protocol`, но лучше указать явно.

## PackageBuilder

Конструкторы (публичные):

```csharp
PackageBuilder(bool deterministic);
PackageBuilder(bool deterministic, ILogger logger);
PackageBuilder();                                   // пустой, свойства задаются вручную
PackageBuilder(Stream stream, string basePath);     // из .nuspec
PackageBuilder(string path, Func<string,string> propertyProvider, bool includeEmptyDirectories);
PackageBuilder(string path, string basePath, Func<string,string> propertyProvider,
    bool includeEmptyDirectories[, bool deterministic[, ILogger logger[, string versionOverride]]]);
```

Для «DLL → .nupkg» достаточно `new PackageBuilder()` и свойств:

```csharp
string Id, Title, Description, Summary, ReleaseNotes, Language, Copyright, Readme, Icon,
       OutputName, MinClientVersion;
NuGetVersion Version { get; set; }
ISet<string> Authors, Owners, Tags { get; set; }
ICollection<IPackageFile> Files { get; set; }
Collection<PackageDependencyGroup> DependencyGroups { get; set; }
IList<NuGetFramework> TargetFrameworks { get; set; }
Collection<FrameworkAssemblyReference> FrameworkReferences { get; set; }
ICollection<PackageType> PackageTypes { get; set; }
ICollection<ManifestContentFiles> ContentFiles { get; set; }
ICollection<PackageReferenceSet> PackageAssemblyReferences { get; set; }
Uri IconUrl, LicenseUrl, ProjectUrl;
Boolean RequireLicenseAcceptance, DevelopmentDependency, Serviceable;
LicenseMetadata LicenseMetadata { get; set; }
RepositoryMetadata Repository { get; set; }
Dictionary<string,string> Properties { get; set; }
string DeterministicTimestamp { set; }
```

Методы:

```csharp
void AddFiles(string basePath, string source, string destination, string exclude = null);
void Populate(ManifestMetadata manifestMetadata);
void PopulateFiles(string basePath, IEnumerable<ManifestFile> files);
void Save(Stream stream);
void ValidateReferenceAssemblies(IEnumerable<IPackageFile> files,
    IEnumerable<PackageReferenceSet> packageAssemblyReferences);
```

`Save(string path)` **нет** — только `Save(Stream)`.

## ManifestMetadata

```csharp
ManifestMetadata();
ManifestMetadata(IPackageMetadata copy);

string Id, Title, Description, Summary, ReleaseNotes, Copyright, Language, Tags, Readme;
NuGetVersion Version; Version MinClientVersion; string MinClientVersionString;
IEnumerable<string> Authors, Owners;
string Icon; LicenseMetadata LicenseMetadata;
RepositoryMetadata Repository;
IEnumerable<PackageDependencyGroup> DependencyGroups;
IEnumerable<FrameworkReferenceGroup> FrameworkReferenceGroups;
IEnumerable<FrameworkAssemblyReference> FrameworkReferences;
IEnumerable<PackageReferenceSet> PackageAssemblyReferences;
IEnumerable<ManifestContentFiles> ContentFiles;
IEnumerable<PackageType> PackageTypes;
Boolean RequireLicenseAcceptance, EmitRequireLicenseAcceptance, DevelopmentDependency, Serviceable;

void SetIconUrl(string iconUrl);
void SetLicenseUrl(string licenseUrl);
void SetProjectUrl(string projectUrl);
IEnumerable<string> Validate();   // список ошибок; пустой = ок
```

`Id` и `Version` — обязательны; `Description` и `Authors` также обязательны для валидного nuspec.

## Файлы пакета

```csharp
// NuGet.Packaging.PhysicalPackageFile
string SourcePath { get; set; }   // файл на диске
string TargetPath { get; set; }   // путь внутри пакета, напр. lib/net10.0/MyLibrary.dll
string EffectivePath { get; set; }
NuGetFramework NuGetFramework { get; set; }
FrameworkName TargetFramework { get; set; }
Stream GetStream();
```

Альтернатива: `PackageBuilder.AddFiles(basePath, source, destination)`, где `source`
поддерживает glob (`**/*.dll`), `destination` — папка внутри пакета.

## Минимальный рабочий пример: DLL → lib/net10.0/

```csharp
using NuGet.Packaging;
using NuGet.Versioning;

static void Pack(string dllPath, string nupkgPath)
{
    var builder = new PackageBuilder();
    builder.Id = "MyLibrary";
    builder.Version = NuGetVersion.Parse("1.0.0");
    builder.Description = "Demo package";
    builder.Authors.Add("PascalABC.NET");
    builder.Files.Add(new PhysicalPackageFile
    {
        SourcePath = dllPath,
        TargetPath = "lib/net10.0/MyLibrary.dll"    // обязательный префикс lib/<tfm>/
    });

    using var output = File.Create(nupkgPath);
    builder.Save(output);
}
```

Через `ManifestMetadata` (когда метаданные уже собраны отдельно):

```csharp
var metadata = new ManifestMetadata
{
    Id = "MyLibrary",
    Version = NuGetVersion.Parse("1.0.0"),
    Authors = new[] { "PascalABC.NET" },
    Description = "Demo package"
};

var builder = new PackageBuilder();
builder.Populate(metadata);
builder.Files.Add(new PhysicalPackageFile { SourcePath = dllPath, TargetPath = "lib/net10.0/MyLibrary.dll" });
using var output = File.Create(nupkgPath);
builder.Save(output);
```

## Проверка результата

```csharp
using var reader = new PackageArchiveReader(nupkgPath);
foreach (string file in reader.GetFiles())
    Console.WriteLine(file);   // ожидается lib/net10.0/MyLibrary.dll и *.nuspec

var nuspec = reader.NuspecReader;
Console.WriteLine($"{nuspec.GetId()} {nuspec.GetVersion()}");
```

`PackageArchiveReader(string filePath)` — конструктор с необязательными провайдерами framework.

## Замечания

- `TargetPath` должен начинаться с `lib/net10.0/`, иначе DLL не попадёт в compile/runtime assets
  и restore не увидит сборку.
- PDB рядом с DLL кладётся отдельным `PhysicalPackageFile` с тем же `lib/net10.0/`.
- Для зависимостей добавлять `PackageDependencyGroup` в `DependencyGroups`
  (или `PackageReferenceSet`/`FrameworkReferenceGroup` для framework assemblies).
- XML-док рядом с DLL (`MyLibrary.xml`) — тоже отдельный файл в `lib/net10.0/`.
- `PackageBuilder` не проверяет, что DLL действительно net10.0; соответствие `TargetPath`
  целевому TFM — ответственность вызывающего кода.
- `builder.Save` перезаписывает файл; писать во временный путь и затем переименовывать,
  если нужна атомарность.