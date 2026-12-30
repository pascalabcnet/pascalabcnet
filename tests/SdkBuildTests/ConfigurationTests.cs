// Ермаков — начало: 2026-12-21 19:21:28 +03:00. Конфигурации SDK, имя результата и PDB.
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;
using PascalABCNet.Build;

internal static class ConfigurationTests
{
    public static int ApiChild(string[] args)
    {
        var operations = new HashSet<string>();
        PascalABCNet.PackageServices.PackageRestoreService.RestoreProgress += p => operations.Add(p.OperationId);
        var pipeline = new BuildPipeline();
        IReadOnlyList<BuildDiagnostic> diagnostics;
        bool success;
        switch (args[1])
        {
            case "build":
                var build = new PABCBuild().Build(args[2], args[3]);
                diagnostics = build.Diagnostics;
                success = build.Success;
                break;
            case "restore":
                var restore = pipeline.Restore(args[2], args[3]);
                diagnostics = restore.Diagnostics;
                success = restore.Success;
                break;
            case "clean":
                var clean = pipeline.Clean(args[2], args[3]);
                diagnostics = clean.Diagnostics;
                success = clean.Success;
                break;
            default: throw new ArgumentException("Unknown operation");
        }
        foreach (var diagnostic in diagnostics) Console.WriteLine(diagnostic);
        Console.WriteLine("RESTORE_OPERATIONS=" + operations.Count);
        return success ? 0 : 1;
    }

    public static async Task RunAsync(string work, string cli, string self, Action<bool, string> check,
        Func<string[], Task<(int Code, string Text)>> run)
    {
        const string fields = "<MainFile>Program.pas</MainFile><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><Platform>Core</Platform>";
        string folder = Directory.CreateDirectory(Path.Combine(work, "configuration-tests")).FullName;
        File.WriteAllText(Path.Combine(folder, "Program.pas"), "begin end.");
        string WriteProject(string name, string extra)
        {
            string file = Path.Combine(folder, name + ".pabcproj");
            File.WriteAllText(file, "<PascalProject FormatVersion=\"1\">" + fields + extra + "</PascalProject>");
            return file;
        }
        var defaults = ProjectLoader.LoadProject(WriteProject("defaults", ""));
        check(defaults.Configuration == "Debug" && defaults.AssemblyName == "Program", "project defaults: Debug and main basename");
        var explicitSettings = ProjectLoader.LoadProject(WriteProject("explicit", "<Configuration>Release</Configuration><AssemblyName>Моя.App</AssemblyName>"));
        check(explicitSettings.Configuration == "Release" && explicitSettings.AssemblyName == "Моя.App", "loader reads explicit configuration and dotted Unicode assembly name");
        foreach (string value in new[] { "Fast", "debug", "../outside", "" })
            Invalid("<Configuration>" + value + "</Configuration>");
        foreach (string value in new[] { "../outside", "sub/App", "sub\\App", "C:App", "..", ".hidden", "App.", "App.exe", "App.DLL", "App.pdb", "CON", "nul.txt", "LPT1", "COM¹", "bad:name", "bad*name", "", new string('x', 121) })
            Invalid(new XElement("AssemblyName", value).ToString());
        Invalid("<Configuration>Debug</Configuration><Configuration>Release</Configuration>");
        Invalid("<AssemblyName>A</AssemblyName><AssemblyName>B</AssemblyName>");
        Invalid("<Configuration Unknown=\"x\">Debug</Configuration>");
        Invalid("<AssemblyName><Nested/></AssemblyName>");
        // Public programmatic models pass through the same validation contract.
        try { ProjectLoader.ValidateProject(defaults with { Configuration = "../escape" }); check(false, "ValidateProject accepted invalid config"); }
        catch (ProjectException) { check(true, "ValidateProject rejects invalid configuration"); }
        try { ProjectLoader.ValidateProject(defaults with { AssemblyName = "../escape" }); check(false, "ValidateProject accepted invalid name"); }
        catch (ProjectException) { check(true, "ValidateProject rejects invalid assembly name"); }

        string directory = Directory.CreateDirectory(Path.Combine(folder, "проект с пробелами")).FullName;
        string sub = Directory.CreateDirectory(Path.Combine(directory, "sub")).FullName;
        string project = Path.Combine(directory, "App.pabcproj");
        var document = new XDocument(new XElement("PascalProject", new XAttribute("FormatVersion", "1"),
            new XElement("MainFile", "sub/Main.pas"), new XElement("TargetFramework", "net10.0"),
            new XElement("OutputType", "Exe"), new XElement("Platform", "Core"),
            new XElement("Configuration", "Release"), new XElement("AssemblyName", "Моя.App")));
        document.Save(project);
        File.WriteAllText(Path.Combine(sub, "Main.pas"), "uses ModeUnit;\nbegin\n{$ifdef DEBUG} Println('DEBUG'); {$else} Println('RELEASE'); {$endif}\nPrintln(System.Reflection.Assembly.GetExecutingAssembly.GetName.Name); Println(ModeValue);\nvar a := System.Environment.GetCommandLineArgs; for var i := 1 to a.Length-1 do Println(a[i]); end.");
        File.WriteAllText(Path.Combine(sub, "ModeUnit.pas"), "{$ifdef DEBUG}{$package Sdk.TestRoot 1.0.0}{$else}{$package Sdk.TestDependency 1.0.0}{$endif}\nunit ModeUnit; interface function ModeValue: integer; implementation function ModeValue: integer; begin\n{$ifdef DEBUG} Result := NuGetRestoreFixture.Root.Value; {$else} Result := NuGetRestoreFixture.Dependency.Value; {$endif}\nend; end.");
        string Output(string config) => Path.Combine(directory, "bin", config, "net10.0", "Моя.App.exe");
        string Assets(string config) => Path.Combine(directory, "obj", config, "net10.0", "restore", "project.assets.json");
        var restoreDebug = await run([self, "--configuration-api", "restore", project, "Debug"]);
        check(restoreDebug.Code == 0 && restoreDebug.Text.Contains("RESTORE_OPERATIONS=1") && File.Exists(Assets("Debug")), "API override restores Debug once: " + restoreDebug.Text);
        check(!Directory.Exists(Path.Combine(directory, "bin")), "configuration restore does not compile");
        var debug = await run([self, "--configuration-api", "build", project, "Debug"]);
        check(debug.Code == 0 && debug.Text.Contains("RESTORE_OPERATIONS=1"), "build API/PABCBuild override, one restore: " + debug.Text);
        check(File.Exists(Output("Debug")) && !File.Exists(Path.Combine(directory, "bin", "Debug", "net10.0", "Main.exe")), "AssemblyName preserves dots instead of source basename");
        var debugRun = await run([Output("Debug")]);
        check(debugRun.Code == 0 && Normalize(debugRun.Text) == "DEBUG\nМоя.App\n43", "Debug defines match parser/collector/compiler: " + debugRun.Text);
        CheckSymbols(Output("Debug"), true);
        byte[] debugBytes = File.ReadAllBytes(Output("Debug"));
        byte[] debugPdb = File.ReadAllBytes(Path.ChangeExtension(Output("Debug"), ".pdb"));
        // A stale Release PDB must not survive rebuilding this configuration.
        Directory.CreateDirectory(Path.GetDirectoryName(Output("Release"))!);
        File.WriteAllText(Path.ChangeExtension(Output("Release"), ".pdb"), "stale symbols");
        var release = await run([cli, "run", project]);
        check(release.Code == 0 && Normalize(release.Text) == "RELEASE\nМоя.App\n42", "XML selects Release, custom assembly runs: " + release.Text);
        CheckSymbols(Output("Release"), false);
        check(debugBytes.SequenceEqual(File.ReadAllBytes(Output("Debug"))) && debugPdb.SequenceEqual(File.ReadAllBytes(Path.ChangeExtension(Output("Debug"), ".pdb"))), "Release leaves Debug executable and symbols unchanged");
        check(File.Exists(Assets("Release")) && File.Exists(Assets("Debug")), "restore artifacts separated by configuration");
        check(File.ReadAllText(Assets("Debug")).Contains("Sdk.TestRoot/1.0.0") && !File.ReadAllText(Assets("Release")).Contains("Sdk.TestRoot/1.0.0"), "conditional module package requirements differ by configuration");
        foreach (string config in new[] { "Debug", "Release" })
        {
            string outputDirectory = Path.GetDirectoryName(Output(config))!;
            check(!File.Exists(Path.Combine(outputDirectory, "TestRoot.dll")) && !File.Exists(Path.Combine(outputDirectory, "TestDependency.dll")), config + " package DLLs stay in cache");
            check(File.Exists(Path.ChangeExtension(Output(config), ".runtimeconfig.json")) && File.Exists(Path.ChangeExtension(Output(config), ".deps.json")), config + " runtime files share AssemblyName");
        }
        var overrideRun = await run([cli, "run", project, "--configuration", "Debug", "--", "--configuration", "Release", "два слова"]);
        check(overrideRun.Code == 0 && Normalize(overrideRun.Text) == "DEBUG\nМоя.App\n43\n--configuration\nRelease\nдва слова", "CLI overrides XML and does not parse application options after --: " + overrideRun.Text);
        var restoreRelease = await run([cli, "restore", project, "--configuration", "Release"]);
        check(restoreRelease.Code == 0 && restoreRelease.Text.Contains(Assets("Release")), "CLI restore uses selected configuration");
        var invalidApi = await run([self, "--configuration-api", "build", project, "../escape"]);
        check(invalidApi.Code == 1 && invalidApi.Text.Contains("RESTORE_OPERATIONS=0"), "API rejects unknown configuration before restore");
        string badXml = WriteProject("bad-override", "<Configuration>Fast</Configuration>");
        var badOverride = await run([cli, "build", badXml, "--configuration", "Debug"]);
        check(badOverride.Code == 1, "valid CLI override does not hide malformed project settings");
        foreach (var arguments in new[] {
            new[] { "build", project, "--configuration" }, new[] { "run", project, "--configuration", "debug" },
            new[] { "restore", project, "--configuration", "Fast" }, new[] { "clean", project, "--configuration", "../escape" },
            new[] { "build", project, "--configuration", "Debug", "--configuration", "Release" },
            new[] { "build", project, "--configuration", "Debug", "--" } })
        {
            var invalid = await run(new[] { cli }.Concat(arguments).ToArray());
            check(invalid.Code == 2, "CLI rejects invalid config arguments: " + string.Join(' ', arguments));
        }
        // Old layout is not deleted implicitly; user data may have been stored there.
        string legacy = Directory.CreateDirectory(Path.Combine(directory, "bin", "net10.0")).FullName;
        File.WriteAllText(Path.Combine(legacy, "keep.txt"), "legacy output");
        var cleanDebug = await run([cli, "clean", project, "--configuration", "Debug"]);
        check(cleanDebug.Code == 0 && !Directory.Exists(Path.GetDirectoryName(Output("Debug"))) && !Directory.Exists(Path.Combine(directory, "obj", "Debug", "net10.0")), "clean selected Debug artifacts");
        check(File.Exists(Output("Release")) && File.Exists(Assets("Release")) && File.Exists(Path.Combine(legacy, "keep.txt")), "clean preserves Release and legacy output");
        File.Delete(Path.Combine(sub, "Main.pas")); // Own temporary fixture only.
        var cleanRelease = await run([self, "--configuration-api", "clean", project, "Release"]);
        check(cleanRelease.Code == 0 && cleanRelease.Text.Contains("RESTORE_OPERATIONS=0") && !Directory.Exists(Path.GetDirectoryName(Output("Release"))), "configuration clean without source or restore");

        File.WriteAllText(Path.Combine(folder, "Program.pas"), "begin Println(System.Reflection.Assembly.GetExecutingAssembly.GetName.Name); end.");
        string spacedProject = WriteProject("spaced-name", "<AssemblyName>Моя сборка.App</AssemblyName>");
        var spacedRun = await run([cli, "run", spacedProject]);
        check(spacedRun.Code == 0 && Normalize(spacedRun.Text) == "Моя сборка.App", "assembly names with spaces run without shell quoting: " + spacedRun.Text);
        string linkProject = WriteProject("configuration-link", "");
        // The preceding fixture created bin/Debug. Use a different parent (obj) for the junction.
        Directory.CreateDirectory(Path.Combine(folder, "obj"));
        string link = Path.Combine(folder, "obj", "Release");
        string external = Directory.CreateDirectory(Path.Combine(work, "outside-configuration")).FullName;
        string externalTarget = Directory.CreateDirectory(Path.Combine(external, "net10.0")).FullName;
        File.WriteAllText(Path.Combine(externalTarget, "keep.txt"), "outside project artifacts");
        if (OperatingSystem.IsWindows())
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, ArgumentList = { "/c", "mklink", "/J", link, external } })!;
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(1));
            check(process.ExitCode == 0, "create isolated configuration-level junction");
        }
        else Directory.CreateSymbolicLink(link, external);
        var cleanLink = await run([cli, "clean", linkProject, "--configuration", "Release"]);
        check(cleanLink.Code == 1 && File.Exists(Path.Combine(externalTarget, "keep.txt")), "clean refuses junction at configuration level");

        void Invalid(string extra)
        {
            string file = WriteProject("invalid", extra);
            try { ProjectLoader.LoadProject(file); throw new Exception("Accepted invalid configuration/name: " + extra); }
            catch (ProjectException) { check(true, "reject " + extra); }
        }
        void CheckSymbols(string executable, bool debug)
        {
            string pdb = Path.ChangeExtension(executable, ".pdb");
            using var peStream = File.OpenRead(executable);
            using var pe = new PEReader(peStream);
            check(pe.ReadDebugDirectory().Any(e => e.Type == DebugDirectoryEntryType.CodeView) == debug, "PE debug directory matches configuration");
            check(File.Exists(pdb) == debug, "PDB presence matches configuration");
            if (!debug) return;
            using var pdbStream = File.OpenRead(pdb);
            using var provider = MetadataReaderProvider.FromPortablePdbStream(pdbStream);
            var reader = provider.GetMetadataReader();
            check(reader.Documents.Count > 0 && reader.MethodDebugInformation.Any(h => reader.GetMethodDebugInformation(h).GetSequencePoints().Any()), "Debug emits readable Portable PDB documents and sequence points");
        }
    }
    private static string Normalize(string value) => value.Replace("\r", "").TrimEnd();
}
// Ермаков — конец: 2026-12-21 19:21:28 +03:00.
