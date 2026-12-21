using PascalABCNet.Build;

Console.OutputEncoding = System.Text.Encoding.UTF8;

if (args.Length == 1 && args[0] is "--help" or "-h")
{
    Console.WriteLine("PascalABC.NET SDK prototype\npabc build <project.pabcproj>\npabc restore <project.pabcproj>\npabc run <project.pabcproj> [-- app arguments]\npabc clean <project.pabcproj>\nSupported: net10.0 / Exe / Core");
    return 0;
}

if (args.Length < 2 || args[0] is not ("restore" or "build" or "run" or "clean"))
{
    Console.Error.WriteLine("Usage: pabc restore|build|run|clean <project.pabcproj> [-- app arguments]");
    return 2;
}

string command = args[0];
string project = args[1];
if (args.Length > 2 && (command != "run" || args[2] != "--"))
{
    Console.Error.WriteLine("Only 'run' accepts application arguments after '--'.");
    return 2;
}

try
{
    var pipeline = new BuildPipeline();
    switch (command)
    {
        case "restore":
        {
            var result = pipeline.Restore(project);
            PrintDiagnostics(result.Diagnostics);
            if (!result.Success) return 1;
            Console.WriteLine("Restore succeeded: " + result.AssetsFile);
            return 0;
        }
        case "build":
        {
            var result = pipeline.Build(project);
            PrintDiagnostics(result.Diagnostics);
            if (!result.Success) return 1;
            Console.WriteLine("Build succeeded: " + result.OutputFile);
            return 0;
        }
        case "run":
        {
            var result = pipeline.Run(project, args.Skip(3).ToArray());
            PrintDiagnostics(result.Diagnostics);
            return result.Success ? 0 : result.ExitCode ?? 1;
        }
        case "clean":
        {
            var result = pipeline.Clean(project);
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
