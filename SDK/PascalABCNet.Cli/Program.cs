using PascalABCNet.Build;

Console.OutputEncoding = System.Text.Encoding.UTF8;
const string usage = "pabc <build|restore|run|clean> <project.pabcproj> [--configuration Debug|Release] [-- app arguments]";
if (args.Length == 1 && args[0] is "--help" or "-h")
{
    Console.WriteLine("PascalABC.NET SDK prototype\npabc build <project.pabcproj> [--configuration Debug|Release]\npabc restore <project.pabcproj> [--configuration Debug|Release]\npabc run <project.pabcproj> [--configuration Debug|Release] [-- app arguments]\npabc clean <project.pabcproj> [--configuration Debug|Release]\nConfiguration: CLI > project > Debug. Supported: net10.0 / Exe / Core");
    return 0;
}

if (args.Length < 2 || args[0] is not ("restore" or "build" or "run" or "clean"))
{
    Console.Error.WriteLine("Usage: " + usage);
    return 2;
}

string command = args[0];
string project = args[1];
string? configuration = null;
string[] applicationArguments = [];
for (int i = 2; i < args.Length; i++)
{
    if (args[i] == "--" && command == "run")
    {
        applicationArguments = args.Skip(i + 1).ToArray();
        break;
    }
    if (args[i] == "--configuration" && configuration == null && i + 1 < args.Length && args[i + 1] is "Debug" or "Release")
    {
        configuration = args[++i];
        continue;
    }
    Console.Error.WriteLine("Invalid arguments. Usage: " + usage);
    return 2;
}

try
{
    var pipeline = new BuildPipeline();
    switch (command)
    {
        case "restore":
        {
            var result = pipeline.Restore(project, configuration);
            PrintDiagnostics(result.Diagnostics);
            if (!result.Success) return 1;
            Console.WriteLine("Restore succeeded: " + result.AssetsFile);
            return 0;
        }
        case "build":
        {
            var result = pipeline.Build(project, configuration);
            PrintDiagnostics(result.Diagnostics);
            if (!result.Success) return 1;
            Console.WriteLine("Build succeeded: " + result.OutputFile);
            return 0;
        }
        case "run":
        {
            var result = pipeline.Run(project, applicationArguments, configuration);
            PrintDiagnostics(result.Diagnostics);
            return result.Success ? 0 : result.ExitCode ?? 1;
        }
        case "clean":
        {
            var result = pipeline.Clean(project, configuration);
            PrintDiagnostics(result.Diagnostics);
            foreach (var directory in result.DeletedDirectories)
                Console.WriteLine("Deleted: " + directory);
            if (!result.Success) return 1;
            Console.WriteLine("Clean succeeded.");
            return 0;
        }
        default:
            return 2;
    }
}
catch (Exception e)
{
    Console.Error.WriteLine("error PABC9000: " + e.Message);
    return 1;
}

static void PrintDiagnostics(IEnumerable<BuildDiagnostic> diagnostics)
{
    foreach (var diagnostic in diagnostics)
    {
        var writer = diagnostic.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase)
            ? Console.Error : Console.Out;
        writer.WriteLine(diagnostic);
    }
}
