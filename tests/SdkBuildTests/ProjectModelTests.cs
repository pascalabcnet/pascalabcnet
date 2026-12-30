// Ермаков — начало: 2026-12-21 19:45:26 +03:00. Расширенная модель проектов и защита каталогов.
using System.Diagnostics;
using System.Xml.Linq;
using PascalABCNet.Build;

internal static class ProjectModelTests
{
    public static async Task RunAsync(string work, string cli, string fixtures, Action<bool, string> check,
        Func<string[], Task<(int Code, string Text)>> run)
    {
        string directory = Directory.CreateDirectory(Path.Combine(work, "модель проекта с пробелами")).FullName;
        string project = Path.Combine(directory, "Sample.pabcproj");
        string main = Path.Combine(directory, "Program.pas");
        File.WriteAllText(main, "begin Println(7); end.");
        XDocument Document(params XElement[] extra) => new(new XElement("PascalProject", new XAttribute("FormatVersion", "1"),
            new XElement("MainFile", "Program.pas"), new XElement("TargetFramework", "net10.0"),
            new XElement("OutputType", "Exe"), new XElement("Platform", "Core"), extra));
        void Save(params XElement[] extra) => Document(extra).Save(project);
        XElement References(params string[] paths) => new("References", paths.Select(p => new XElement("Reference", new XAttribute("Include", p))));
        XElement Files(params string[] paths) => new("Files", paths.Select(p => new XElement("File", new XAttribute("Include", p))));
        var customPaths = new[] { new XElement("BaseOutputPath", "artifacts/bin"), new XElement("BaseIntermediateOutputPath", "artifacts/obj") };
        Save();
        var defaults = ProjectLoader.LoadProject(project);
        check(defaults.Name == "Sample" && defaults.Files.Count == 1 && defaults.Files[0].FilePath == main && defaults.References.Count == 0, "project model defaults, main membership and project name independent of assembly");
        check(defaults.BaseOutputPath == Path.Combine(directory, "bin") && defaults.BaseIntermediateOutputPath == Path.Combine(directory, "obj"), "model exposes normalized absolute output bases");
        foreach (string field in new[] { "Name", "BaseOutputPath", "BaseIntermediateOutputPath" })
        {
            Invalid(new XElement(field, ""));
            Invalid(new XElement(field, "foo"), new XElement(field, "bar"));
            Invalid(new XElement(field, new XAttribute("Unknown", "x"), "foo"));
            Invalid(new XElement(field, new XElement("Nested")));
        }
        foreach (string path in new[] { ".", "..", "../outside", "/absolute", "C:/absolute", "a/../b", ".git/out", "a/.hidden", "a/*", "CON", "out.", "out//bin" })
            Invalid(new XElement("BaseOutputPath", path));
        Invalid(new XElement("BaseOutputPath", "obj"));
        Invalid(new XElement("BaseOutputPath", "build"), new XElement("BaseIntermediateOutputPath", "build/obj"));
        Invalid(new XElement("BaseOutputPath", "a/b"), new XElement("BaseIntermediateOutputPath", "a"));
        Invalid(new XElement("Files", new XAttribute("Unknown", "x")));
        Invalid(new XElement("Files", new XElement("Compile", new XAttribute("Include", "Program.pas"))));
        Invalid(Files("*.pas"));
        Invalid(new XElement("Files", new XElement("File")));
        Invalid(new XElement("Files", new XElement("File", new XAttribute("Include", "Program.pas"), new XElement("Nested"))));
        Invalid(new XElement("References", new XElement("Reference", new XAttribute("Include", "Library.exe"))));
        Invalid(new XElement("References", new XElement("Reference", new XAttribute("Include", "Lib.dll"), new XAttribute("Unknown", "x"))));
        Invalid(new XElement("References", new XElement("Unknown")));
        Invalid(new XElement("References", "text"));
        Invalid(References("missing.dll"));
        Invalid(Files("bin/Debug/net10.0/User.txt"));
        Save(Files("Program.pas", "./Program.pas", "Missing.txt"), new XElement("Name", "Проект для редактора"));
        var editor = ProjectLoader.LoadProject(project);
        check(editor.Name == "Проект для редактора" && editor.AssemblyName == "Program" && editor.Files.Count == 2, "files deduplicate main; missing editor item retained without changing AssemblyName");
        File.WriteAllText(Path.Combine(directory, "Unrelated.pas"), "this is deliberately not Pascal");
        Save(Files("Program.pas", "Unrelated.pas", "Missing.txt"));
        var metadataOnly = await run([cli, "run", project]);
        check(metadataOnly.Code == 0 && metadataOnly.Text.Trim() == "7", "listed Pascal files are not implicit compilation inputs: " + metadataOnly.Text);

        string libraries = Directory.CreateDirectory(Path.Combine(directory, "lib with spaces")).FullName;
        foreach (string assembly in new[] { "TestRoot", "TestDependency" })
            File.Copy(Path.Combine(fixtures, assembly, "bin", "Release", "net10.0", assembly + ".dll"), Path.Combine(libraries, assembly + ".dll"));
        File.WriteAllText(Path.Combine(libraries, "DoNotCopy.dll"), "unselected neighboring file");
        string unit = Path.Combine(directory, "Unit1.pas");
        File.WriteAllText(unit, "unit Unit1; interface function Value: integer; implementation function Value: integer; begin Result := NuGetRestoreFixture.Root.Value; end; end.");
        File.WriteAllText(main, "uses Unit1; begin Println(Value); end.");
        string[] dlls = ["lib with spaces/TestRoot.dll", "lib with spaces/TestDependency.dll"];
        Save(new XElement("Name", "DLL sample"), References(dlls.Concat(["lib with spaces/./TestRoot.dll"]).ToArray()), Files("Program.pas", "Unrelated.pas"), customPaths[0], customPaths[1]);
        var model = ProjectLoader.LoadProject(project);
        check(model.References.Count == 2 && model.References[0].Line > 1 && model.References[0].FilePath == Path.Combine(libraries, "TestRoot.dll"), "DLL paths normalized, deduplicated and retain XML origin");
        string Output(string configuration) => Path.Combine(directory, "artifacts", "bin", configuration, "net10.0");
        string Intermediate(string configuration) => Path.Combine(directory, "artifacts", "obj", configuration, "net10.0");
        var restore = await run([cli, "restore", project]);
        check(restore.Code == 0 && File.Exists(Path.Combine(Intermediate("Debug"), "restore", "project.assets.json")) && !Directory.Exists(Output("Debug")), "restore uses custom intermediate path without creating bin");
        var buildRun = await run([cli, "run", project]);
        check(buildRun.Code == 0 && buildRun.Text.Trim() == "43", "XML DLL references work in an unlisted reachable Pascal unit: " + buildRun.Text);
        check(File.Exists(Path.Combine(Output("Debug"), "TestRoot.dll")) && File.Exists(Path.Combine(Output("Debug"), "TestDependency.dll")) && !File.Exists(Path.Combine(Output("Debug"), "DoNotCopy.dll")), "only explicit DLL references copy local; neighboring DLLs are not scanned");
        check(File.Exists(Path.Combine(Output("Debug"), ".pabc-sdk-output")) && File.Exists(Path.Combine(Intermediate("Debug"), ".pabc-sdk-output")), "custom trees carry project ownership markers");
        check(File.ReadAllText(main) == "uses Unit1; begin Println(Value); end.", "SDK does not inject reference directives into source");
        var release = await run([cli, "run", project, "--configuration", "Release"]);
        check(release.Code == 0 && release.Text.Trim() == "43" && File.Exists(Path.Combine(Output("Release"), "Program.exe")), "custom layout and references support Release");
        var published = PascalABCNet.PackageServices.PackagePublisher.Publish(Path.Combine(Output("Debug"), "Program.exe"), main, Path.GetDirectoryName(cli)!);
        var publishedRun = await run([Path.Combine(published, "Program.exe")]);
        check(publishedRun.Code == 0 && publishedRun.Text.Trim() == "43" && !File.Exists(Path.Combine(published, "DoNotCopy.dll")), "existing publisher handles reference entries without NuGet lookup: " + publishedRun.Text);
        File.WriteAllText(main, "begin Println(7); end.");
        var unusedReferenceBuild = await run([cli, "build", project]);
        check(unusedReferenceBuild.Code == 0, "declared references need not be statically used: " + unusedReferenceBuild.Text);
        string declaredPublish = PascalABCNet.PackageServices.PackagePublisher.Publish(Path.Combine(Output("Debug"), "Program.exe"), main, Path.GetDirectoryName(cli)!);
        var declaredPublishRun = await run([Path.Combine(declaredPublish, "Program.exe")]);
        check(declaredPublishRun.Code == 0 && declaredPublishRun.Text.Trim() == "7" &&
            File.Exists(Path.Combine(declaredPublish, "TestRoot.dll")) && File.Exists(Path.Combine(declaredPublish, "TestDependency.dll")) &&
            !File.Exists(Path.Combine(declaredPublish, "DoNotCopy.dll")), "publisher preserves explicitly declared runtime DLLs without static assembly references");
        File.WriteAllText(main, "uses Unit1; begin Println(Value); end.");
        var clean = await run([cli, "clean", project]);
        check(clean.Code == 0 && !Directory.Exists(Output("Debug")) && !Directory.Exists(Intermediate("Debug")) && File.Exists(Path.Combine(Output("Release"), "Program.exe")), "custom clean deletes owned Debug only");
        check(File.Exists(main) && File.Exists(unit) && File.Exists(Path.Combine(libraries, "TestRoot.dll")), "custom clean preserves source and reference inputs");

        // An explicit DLL can coexist with a NuGet dependency; the latter stays in the cache.
        Save(References("lib with spaces/TestRoot.dll"), new XElement("PackageReferences", new XElement("PackageReference", new XAttribute("Include", "Sdk.TestDependency"), new XAttribute("Version", "1.0.0"))), customPaths[0], customPaths[1]);
        var mixed = await run([cli, "run", project]);
        check(mixed.Code == 0 && mixed.Text.Trim() == "43" && !File.Exists(Path.Combine(Output("Debug"), "TestDependency.dll")), "explicit DLL plus NuGet dependency uses package cache: " + mixed.Text);

        // No mutation or recursive delete of unowned nonstandard trees, including ordinary text files.
        string customBin = Path.Combine(directory, "unowned", "bin", "Debug", "net10.0");
        Directory.CreateDirectory(customBin);
        string keep = Path.Combine(customBin, "keep.txt");
        File.WriteAllText(keep, "user data");
        Save(new XElement("BaseOutputPath", "unowned/bin"), new XElement("BaseIntermediateOutputPath", "unowned/obj"));
        var unownedBuild = await run([cli, "build", project]);
        check(unownedBuild.Code == 1 && File.ReadAllText(keep) == "user data" && !Directory.Exists(Path.Combine(directory, "unowned", "obj")), "build rejects unowned output before restore writes");
        var unownedClean = await run([cli, "clean", project]);
        check(unownedClean.Code == 1 && File.Exists(keep), "clean refuses unowned custom tree");
        File.WriteAllText(Path.Combine(customBin, ".pabc-sdk-output"), "some other project");
        var wrongMarker = await run([cli, "clean", project]);
        check(wrongMarker.Code == 1 && File.Exists(keep), "clean rejects foreign/tampered ownership marker");

        // Missing inputs should not prevent cleaning generated trees owned by this project.
        Save(References(dlls), customPaths[0], customPaths[1]);
        File.Delete(main); // Own fixtures only; original DLL inputs remain unchanged elsewhere.
        File.Delete(Path.Combine(libraries, "TestRoot.dll"));
        var missingInputClean = await run([cli, "clean", project]);
        check(missingInputClean.Code == 0 && !Directory.Exists(Output("Debug")), "clean works after main/DLL input disappears");

        // Check every new ancestor, not only the final TFM directory.
        string external = Directory.CreateDirectory(Path.Combine(work, "outside-custom-layout")).FullName;
        string externalKeep = Path.Combine(external, "keep.txt");
        File.WriteAllText(externalKeep, "external data");
        string link = Path.Combine(directory, "linked-output");
        if (OperatingSystem.IsWindows())
        {
            using var junction = Process.Start(new ProcessStartInfo("cmd.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, ArgumentList = { "/c", "mklink", "/J", link, external } })!;
            await junction.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(1));
            check(junction.ExitCode == 0, "create isolated custom-path junction");
        }
        else Directory.CreateSymbolicLink(link, external);
        Save(new XElement("BaseOutputPath", "linked-output/nested/bin"), new XElement("BaseIntermediateOutputPath", "safe-obj"));
        var linkedClean = await run([cli, "clean", project]);
        check(linkedClean.Code == 1 && File.Exists(externalKeep), "custom clean checks every ancestor for links");

        void Invalid(params XElement[] extras)
        {
            Save(extras);
            try { ProjectLoader.LoadProject(project); throw new Exception("Accepted invalid project model: " + string.Join(" ", extras.Select(e => e.ToString()))); }
            catch (ProjectException) { check(true, "invalid extended model rejected"); }
        }
    }
}
// Ермаков — конец: 2026-12-21 19:45:26 +03:00.
