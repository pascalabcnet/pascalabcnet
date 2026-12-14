using System.Diagnostics;
using System.Xml.Linq;
using NuGet.Frameworks;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Versioning;
using PascalABCNet.Build;
using PascalABCNet.PackageServices;

Console.OutputEncoding = System.Text.Encoding.UTF8;

// Validate the compiler boundary independently of restore: an invalid graph must
// report the original Pascal declaration, even after the caller changes its inputs.
if (args.Length == 2 && args[0] == "--context-origin")
{
    Languages.Integration.LanguageIntegrator.LoadAllLanguages();
    var requirements = new List<PackageRequirement> { new("Sdk.TestRoot", "1.0.0") };
    var origins = new Dictionary<string, PascalABCCompiler.ProjectPackageOrigin>(StringComparer.OrdinalIgnoreCase)
    { ["sdk.testroot"] = new(args[1], 7, 3) };
    var graph = new ResolvedPackageGraph("net10.0", "", [
        new ResolvedPackage("Sdk.TestRoot", "1.0.0", "", [new("Missing.Dependency", "[1.0.0]")], [], [])
    ], false, 0, [])
    { Configuration = new PackageRestoreConfiguration("", "", [], []) };
    var context = new PascalABCCompiler.ProjectPackageContext(graph, requirements, "App.pabcproj", origins);
    requirements.Clear();
    origins.Clear();
    var compiler = new PascalABCCompiler.Compiler();
    var options = new PascalABCCompiler.CompilerOptions(args[1], PascalABCCompiler.CompilerOptions.OutputType.ConsoleApplicaton)
    { ProjectPackages = context, SavePCU = false, SaveDocumentation = false };
    var output = compiler.Compile(options);
    return output == null && compiler.ErrorsList.OfType<PascalABCCompiler.Errors.LocatedError>().Any(e =>
        e.FileName == args[1] && e.SourceLocation?.BeginPosition.Line == 7 && e.SourceLocation?.BeginPosition.Column == 3) ? 0 : 1;
}

// Each compiler invocation has its own process, as in the CLI product.
if (args.Length == 2 && args[0] is "--build" or "--ordinary")
{
    var operations = new HashSet<string>();
    PackageRestoreService.RestoreProgress += p => operations.Add(p.OperationId);
    bool success;
    if (args[0] == "--ordinary")
    {
        Languages.Integration.LanguageIntegrator.LoadAllLanguages();
        var compiler = new PascalABCCompiler.Compiler();
        var options = new PascalABCCompiler.CompilerOptions(args[1], PascalABCCompiler.CompilerOptions.OutputType.ConsoleApplicaton)
        { SavePCU = false, SaveDocumentation = false, Rebuild = true, OutputDirectory = Path.Combine(Path.GetDirectoryName(args[1])!, "bin", "net10.0") };
        Directory.CreateDirectory(options.OutputDirectory);
        success = compiler.Compile(options) != null;
        foreach (var error in compiler.ErrorsList) Console.WriteLine(error);
    }
    else
    {
        var result = new PABCBuild().Build(args[1]);
        foreach (var diagnostic in result.Diagnostics) Console.WriteLine(diagnostic);
        success = result.Success;
        Console.WriteLine("OUTPUT=" + (result.OutputFile ?? "<none>"));
    }
    Console.WriteLine("RESTORE_OPERATIONS=" + operations.Count);
    return success ? 0 : 1;
}

var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
var work = Path.Combine(Path.GetTempPath(), "pabc-sdk-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
int checks = 0;
try
{
    var feed = Directory.CreateDirectory(Path.Combine(work, "feed")).FullName;
    var cache = Path.Combine(work, "cache");
    var fixtures = Path.Combine(root, "tests", "NuGetRestoreTests", "Fixtures");
    Pack("Sdk.TestDependency", "TestDependency", false);
    Pack("Sdk.TestRoot", "TestRoot", true);
    new XDocument(new XElement("configuration",
        new XElement("packageSources", new XElement("clear"), new XElement("add", new XAttribute("key", "local"), new XAttribute("value", feed))),
        new XElement("config", new XElement("add", new XAttribute("key", "globalPackagesFolder"), new XAttribute("value", cache)))))
        .Save(Path.Combine(work, "NuGet.Config"));
    string Fields = "<MainFile>Program.pas</MainFile><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><Platform>Core</Platform>";
    string Xml(string fields) => "<PascalProject FormatVersion=\"1\">" + fields + "</PascalProject>";
    string Package(string id = "Sdk.TestRoot", string version = "1.0.0") => $"<PackageReference Include=\"{id}\" Version=\"{version}\"/>";
    string Packages(params string[] entries) => "<PackageReferences>" + string.Concat(entries) + "</PackageReferences>";
    string Project(string name, string source = "begin Println(7); end.", string packages = "")
    {
        var directory = Directory.CreateDirectory(Path.Combine(work, name)).FullName;
        File.WriteAllText(Path.Combine(directory, "Program.pas"), source);
        string file = Path.Combine(directory, "App.pabcproj");
        File.WriteAllText(file, Xml(Fields + packages));
        return file;
    }
    string Write(string name, string text)
    {
        string file = Path.Combine(work, name);
        File.WriteAllText(file, text);
        return file;
    }
    void Invalid(string name, string xml)
    {
        string file = Write(name + ".pabcproj", xml);
        try { ProjectLoader.LoadProject(file); throw new Exception("Accepted invalid project: " + name); }
        catch (ProjectException) { Check(true, name); }
    }
    File.WriteAllText(Path.Combine(work, "Program.pas"), "begin end.");
    var contextOrigin = await Run([Self(), "--context-origin", Path.Combine(work, "Program.pas")]);
    Check(contextOrigin.Code == 0, "compiler preserves package origins and snapshots input collections: " + contextOrigin.Text);
    Invalid("legacy", "<Project FileVersion=\"2\"/>");
    Invalid("malformed", "<PascalProject");
    Invalid("version", Xml(Fields).Replace("FormatVersion=\"1\"", "FormatVersion=\"2\""));
    Invalid("dtd", "<!DOCTYPE PascalProject [<!ENTITY x 'test'>]>" + Xml(Fields));
    Invalid("unknown", Xml(Fields + "<Unknown/>"));
    Invalid("attribute", Xml(Fields).Replace("<MainFile>", "<MainFile Unknown=\"x\">"));
    Invalid("duplicate", Xml(Fields + "<MainFile>Program.pas</MainFile>"));
    Invalid("missing", Xml(Fields.Replace("<MainFile>Program.pas</MainFile>", "")));
    Invalid("missing-file", Xml(Fields.Replace("Program.pas", "Missing.pas")));
    Invalid("framework", Xml(Fields.Replace("net10.0", "net9.0")));
    Invalid("library", Xml(Fields.Replace(">Exe<", ">Library<")));
    Invalid("platform", Xml(Fields.Replace(">Core<", ">Windows<")));
    Invalid("range", Xml(Fields + Packages(Package(version: "[1.0.0]"))));
    Invalid("package-id", Xml(Fields + Packages(Package(id: "bad id"))));
    Invalid("versions", Xml(Fields + Packages(Package(), Package(version: "2.0.0"))));
    var duplicates = ProjectLoader.LoadProject(Write("duplicates.pabcproj", Xml(Fields + Packages(Package(), Package("sdk.testroot")))));
    Check(duplicates.PackageReferences.Count == 1, "case-insensitive identical requirements");

    await BuildCase(Project("пробелы и кириллица"), "7");
    await BuildCase(Project("project-only", "begin Println(NuGetRestoreFixture.Root.Value); end.", Packages(Package())), "43");
    string combined = Project("combined", "uses Unit1; begin Println(NuGetRestoreFixture.Root.Value); end.", Packages(Package()));
    File.WriteAllText(Path.Combine(Path.GetDirectoryName(combined)!, "Unit1.pas"),
        "{$package Sdk.TestDependency 1.0.0}\nunit Unit1; interface implementation initialization Println(NuGetRestoreFixture.Dependency.Value); end.");
    await BuildCase(combined, "42\n43");
    string repeated = Project("repeated", "{$package Sdk.TestRoot 1.0.0}\nbegin Println(NuGetRestoreFixture.Root.Value); end.", Packages(Package()));
    await BuildCase(repeated, "43");
    string conditional = Project("conditional", "{$ifdef NEVER_DEFINED}{$package Missing.Package 1.0.0}{$endif}\n{$include deps.inc}\n{$ifdef RELEASE}{$package Sdk.TestRoot 1.0.0}{$endif}\nbegin Println(NuGetRestoreFixture.Root.Value); end.");
    File.WriteAllText(Path.Combine(Path.GetDirectoryName(conditional)!, "deps.inc"), "{$package Sdk.TestRoot 1.0.0}");
    await BuildCase(conditional, "43");
    string implementation = Project("implementation-in", "uses A in 'sub/A.pas'; begin Println(Value); end.");
    string sub = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(implementation)!, "sub")).FullName;
    File.WriteAllText(Path.Combine(sub, "A.pas"), "unit A; interface function Value: integer; implementation uses B; function Value: integer; begin Result := NuGetRestoreFixture.Root.Value; end; end.");
    File.WriteAllText(Path.Combine(sub, "B.pas"), "{$package Sdk.TestRoot 1.0.0}\nunit B; interface implementation end.");
    await BuildCase(implementation, "43");
    await Failure(Project("conflict", "{$package Sdk.TestRoot 2.0.0}\nbegin end.", Packages(Package())), "Конфликт", 0);
    await Failure(Project("target", "{$target windows}\nbegin end."), "Директива", 0);
    await Failure(Project("unit-main", "unit Sample; interface implementation end."), "главный файл", 0);
    await Failure(Project("syntax", "begin Println(; end."), "PABC1001", 0);
    string stale = Project("stale", "begin Println(UnknownIdentifier); end.");
    string staleOutput = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(stale)!, "bin", "net10.0")).FullName;
    File.WriteAllText(Path.Combine(staleOutput, "Program.exe"), "old output");
    await Failure(stale, "PABC1001", 1);
    var ordinary = await Run([Self(), "--ordinary", Path.Combine(Path.GetDirectoryName(repeated)!, "Program.pas")]);
    Check(ordinary.Code == 0, "ordinary directive-driven compilation: " + ordinary.Text);
    var ordinaryRun = await Run([Path.Combine(Path.GetDirectoryName(repeated)!, "bin", "net10.0", "Program.exe")]);
    Check(ordinaryRun.Code == 0 && ordinaryRun.Text.Trim() == "43", "ordinary package runtime");
    var help = await Run([Path.Combine(AppContext.BaseDirectory, "pabc.dll"), "--help"]);
    Check(help.Code == 0 && help.Text.Contains("pabc build"), "CLI help");
    var badArgs = await Run([Path.Combine(AppContext.BaseDirectory, "pabc.dll"), "run"]);
    Check(badArgs.Code == 2, "CLI argument exit code");
    var cli = await Run([Path.Combine(AppContext.BaseDirectory, "pabc.dll"), "build", combined]);
    Check(cli.Code == 0 && cli.Text.Contains("Build succeeded"), "real CLI build");
    var cliError = await Run([Path.Combine(AppContext.BaseDirectory, "pabc.dll"), "build", stale]);
    Check(cliError.Code == 1, "CLI compile failure code");
    Console.WriteLine($"PASS: {checks} SDK checks.");
    return 0;

    void Pack(string id, string assembly, bool dependency)
    {
        var builder = new PackageBuilder { Id = id, Version = NuGetVersion.Parse("1.0.0"), Description = "SDK local test fixture" };
        builder.Authors.Add("SDK tests");
        string directory = Path.Combine(fixtures, assembly);
        builder.Files.Add(new PhysicalPackageFile { SourcePath = Path.Combine(directory, "bin", "Release", "net10.0", assembly + ".dll"), TargetPath = "lib/net10.0/" + assembly + ".dll" });
        builder.Files.Add(new PhysicalPackageFile { SourcePath = Path.Combine(directory, "obj", "Release", "net10.0", "ref", assembly + ".dll"), TargetPath = "ref/net10.0/" + assembly + ".dll" });
        if (dependency) builder.DependencyGroups.Add(new PackageDependencyGroup(NuGetFramework.ParseFolder("net10.0"), [new PackageDependency("Sdk.TestDependency", VersionRange.Parse("[1.0.0]"))]));
        using var stream = File.Create(Path.Combine(feed, id + ".1.0.0.nupkg"));
        builder.Save(stream);
    }
    async Task BuildCase(string file, string expected)
    {
        string directory = Path.GetDirectoryName(file)!;
        var sources = Directory.GetFiles(directory, "*.pas", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllBytes);
        var result = await Run([Self(), "--build", file]);
        Check(result.Code == 0, "build " + file + "\n" + result.Text);
        Check(result.Text.Contains("RESTORE_OPERATIONS=1"), "exactly one restore operation\n" + result.Text);
        string output = Path.Combine(directory, "bin", "net10.0", "Program.exe");
        var run = await Run([output]);
        Check(run.Code == 0 && run.Text.Trim().Replace("\r", "") == expected, "runtime " + file + "\n" + run.Text);
        Check(File.Exists(Path.Combine(directory, "obj", "net10.0", "restore", "project.assets.json")), "restore in obj");
        Check(sources.All(p => p.Value.SequenceEqual(File.ReadAllBytes(p.Key))), "sources unchanged");
        Check(sources.Keys.All(p => !File.Exists(Path.ChangeExtension(p, ".pcu")) && !File.Exists(Path.ChangeExtension(p, ".xml"))), "no PCU/documentation beside source");
    }
    async Task Failure(string file, string message, int restores)
    {
        var result = await Run([Self(), "--build", file]);
        Check(result.Code == 1 && result.Text.Contains(message), "failure diagnostic " + file + "\n" + result.Text);
        Check(result.Text.Contains("OUTPUT=<none>"), "failure does not return stale output");
        Check(result.Text.Contains("RESTORE_OPERATIONS=" + restores), "failure restore count\n" + result.Text);
    }
    async Task<(int Code, string Text)> Run(string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = work };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["NUGET_PACKAGES"] = cache;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2)); }
        catch { process.Kill(true); throw; }
        return (process.ExitCode, await stdout + await stderr);
    }
}
catch (Exception e) { Console.Error.WriteLine(e); Console.Error.WriteLine("Test artifacts: " + work); return 1; }
// Preserve artifacts on failure; these are isolated, newly created test files.

void Check(bool condition, string message)
{
    if (!condition) throw new Exception("FAIL: " + message);
    checks++;
}
static string Self() => typeof(Program).Assembly.Location;
