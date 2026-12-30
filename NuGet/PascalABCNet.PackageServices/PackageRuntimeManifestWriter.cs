using System.Text.Json;
using System.Text.Json.Nodes;

namespace PascalABCNet.PackageServices;

/// <summary>
/// Describes restored runtime assets to the .NET host without copying NuGet DLLs
/// beside a compiled Pascal program. Publishing a portable layout is separate.
/// </summary>
public static class PackageRuntimeManifestWriter
{
    private const string Target = ".NETCoreApp,Version=v10.0";
    private const string Marker = "pascalABCNET";

    // Ермаков — начало: 2026-12-21 19:45:26 +03:00. Совместимый overload для DLL-ссылок проекта.
    public static void WriteForExecutable(ResolvedPackageGraph graph, string executablePath) =>
        WriteForExecutable(graph, executablePath, Array.Empty<string>());

    public static void WriteForExecutable(ResolvedPackageGraph graph, string executablePath, IReadOnlyList<string> projectReferences)
    {
        // Ермаков — конец: 2026-12-21 19:45:26 +03:00.
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (!string.Equals(graph.TargetFramework, "net10.0", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(graph.TargetFramework, "net10.0-windows10.0.19041.0", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only .NET 10 runtime manifests are supported.", nameof(graph));

        string executable = Path.GetFullPath(executablePath);
        string runtimeConfigPath = Path.ChangeExtension(executable, ".runtimeconfig.json");
        string depsPath = Path.ChangeExtension(executable, ".deps.json");
        if (!File.Exists(executable) || !File.Exists(runtimeConfigPath))
            throw new FileNotFoundException("The compiled EXE and its runtimeconfig.json must exist before writing NuGet runtime assets.");

        var versions = graph.Packages.ToDictionary(package => package.Id, package => package.Version,
            StringComparer.OrdinalIgnoreCase);
        var targets = new JsonObject();
        var libraries = new JsonObject();
        string runtimeTarget = graph.RuntimeIdentifier is null ? Target : Target + "/" + graph.RuntimeIdentifier;
        foreach (var package in graph.Packages.OrderBy(package => package.Id, StringComparer.OrdinalIgnoreCase))
        {
            string key = package.Id + "/" + package.Version;
            var runtime = new JsonObject();
            foreach (string asset in package.RuntimeAssemblies)
            {
                string relative = Path.GetRelativePath(package.Directory, asset);
                if (Path.IsPathRooted(relative) || relative == ".." ||
                    relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new InvalidDataException("NuGet runtime asset escapes its package: " + asset);
                runtime[relative.Replace('\\', '/')] = new JsonObject();
            }

            var targetLibrary = new JsonObject { ["runtime"] = runtime };
            if (package.NativeLibraries.Count != 0)
            {
                var native = new JsonObject();
                foreach (string asset in package.NativeLibraries)
                {
                    string relative = Path.GetRelativePath(package.Directory, asset);
                    if (Path.IsPathRooted(relative) || relative == ".." ||
                        relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                        throw new InvalidDataException("NuGet native asset escapes its package: " + asset);
                    native[relative.Replace('\\', '/')] = new JsonObject();
                }
                targetLibrary["native"] = native;
            }
            if (package.Dependencies.Count != 0)
            {
                var dependencies = new JsonObject();
                foreach (var dependency in package.Dependencies)
                {
                    if (!versions.TryGetValue(dependency.Id, out string? version))
                        throw new InvalidDataException("NuGet runtime dependency is absent: " + dependency.Id);
                    dependencies[dependency.Id] = version;
                }
                targetLibrary["dependencies"] = dependencies;
            }
            targets[key] = targetLibrary;

            string normalizedId = package.Id.ToLowerInvariant();
            string normalizedVersion = package.Version.ToLowerInvariant();
            string hashPath = normalizedId + "." + normalizedVersion + ".nupkg.sha512";
            string hashFile = Path.Combine(package.Directory, hashPath);
            string hash = File.Exists(hashFile) ? "sha512-" + File.ReadAllText(hashFile).Trim() : "";
            libraries[key] = new JsonObject
            {
                ["type"] = "package",
                ["serviceable"] = true,
                ["sha512"] = hash,
                ["path"] = normalizedId + "/" + normalizedVersion,
                ["hashPath"] = hashPath
            };
        }

        // Ермаков — начало: 2026-12-21 19:45:26 +03:00. Выбранные DLL copy-local нужны .NET host даже при наличии deps.json.
        AddProjectReferences(graph, executable, projectReferences, targets, libraries);
        // Ермаков — конец: 2026-12-21 19:45:26 +03:00.
        var root = new JsonObject
        {
            ["runtimeTarget"] = new JsonObject { ["name"] = runtimeTarget, ["signature"] = "" },
            ["compilationOptions"] = new JsonObject(),
            ["targets"] = new JsonObject { [runtimeTarget] = targets },
            ["libraries"] = libraries,
            [Marker] = new JsonObject { ["generatedNuGetManifest"] = true }
        };

        var config = JsonNode.Parse(File.ReadAllText(runtimeConfigPath)) as JsonObject
            ?? throw new InvalidDataException("Invalid runtimeconfig.json: " + runtimeConfigPath);
        var options = config["runtimeOptions"] as JsonObject
            ?? throw new InvalidDataException("runtimeOptions is missing: " + runtimeConfigPath);
        var probing = options["additionalProbingPaths"] as JsonArray;
        if (probing == null)
        {
            probing = new JsonArray();
            options["additionalProbingPaths"] = probing;
        }
        string packagesDirectory = Path.GetFullPath(graph.Configuration.PackagesDirectory);
        // Direct Win32 LoadLibrary does not participate in CoreCLR's .deps probing.
        // Carry only this graph's selected native directories into the executable's
        // process bootstrap; never scan the cache or change the system/IDE PATH.
        string[] nativeDirectories = graph.RuntimeIdentifier?.StartsWith("win-", StringComparison.Ordinal) == true
            ? graph.Packages.SelectMany(p => p.NativeLibraries).Select(p => Path.GetDirectoryName(Path.GetFullPath(p))!)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray()
            : Array.Empty<string>();
        const string nativeSearchKey = "PascalABCNET.NativeSearchPaths";
        var properties = options["configProperties"] as JsonObject;
        if (nativeDirectories.Length != 0)
        {
            // A semicolon cannot be represented as one directory in a Windows PATH.
            if (nativeDirectories.Any(p => p.Contains(';')))
                throw new InvalidDataException("Native package directories must not contain a PATH separator.");
            if (properties == null) options["configProperties"] = properties = new JsonObject();
            properties[nativeSearchKey] = string.Join(';', nativeDirectories);
        }
        else properties?.Remove(nativeSearchKey);
        if (!probing.Any(path => string.Equals((string?)path, packagesDirectory,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
            probing.Add(packagesDirectory);

        WriteAtomically(depsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        WriteAtomically(runtimeConfigPath, config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    // Ермаков — начало: 2026-12-21 19:45:26 +03:00. Только объявленные DLL; никакого сканирования каталога или нового resolver.
    private static void AddProjectReferences(ResolvedPackageGraph graph, string executable, IReadOnlyList<string> references,
        JsonObject targets, JsonObject libraries)
    {
        var packageAssemblies = graph.Packages.SelectMany(p => p.RuntimeAssemblies)
            .Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string reference in references)
        {
            string name = Path.GetFileName(reference);
            if (!seen.Add(name) || packageAssemblies.Contains(name)) continue;
            string staged = Path.Combine(Path.GetDirectoryName(executable)!, name);
            var identity = System.Reflection.AssemblyName.GetAssemblyName(staged);
            string key = identity.Name + "/" + identity.Version;
            if (libraries.ContainsKey(key))
                throw new InvalidDataException("Project reference conflicts with a package library: " + key);
            targets[key] = new JsonObject { ["runtime"] = new JsonObject { [name] = new JsonObject() } };
            libraries[key] = new JsonObject { ["type"] = "reference", ["serviceable"] = false, ["sha512"] = "" };
        }
    }
    // Ермаков — конец: 2026-12-21 19:45:26 +03:00.

    /// <summary>Remove only a deps file previously generated by this writer.</summary>
    public static void RemoveGeneratedManifest(string executablePath)
    {
        string depsPath = Path.ChangeExtension(Path.GetFullPath(executablePath), ".deps.json");
        if (!File.Exists(depsPath)) return;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(depsPath));
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(Marker, out var marker) ||
                marker.ValueKind != JsonValueKind.Object ||
                !marker.TryGetProperty("generatedNuGetManifest", out var generated) ||
                generated.ValueKind != JsonValueKind.True)
                return;
        }
        catch (JsonException) { return; }
        File.Delete(depsPath);
    }

    private static void WriteAtomically(string path, string content)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, content);
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
