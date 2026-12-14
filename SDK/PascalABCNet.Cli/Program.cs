using PascalABCNet.Build;

Console.OutputEncoding = System.Text.Encoding.UTF8;

if (args.Length == 1 && args[0] is "--help" or "-h")
{
    Console.WriteLine("PascalABC.NET SDK prototype\npabc build <project.pabcproj>\nSupported: net10.0 / Exe / Core");
    return 0;
}
if (args.Length != 2 || args[0] != "build")
{
    Console.Error.WriteLine("Usage: pabc build <project.pabcproj>");
    return 2;
}
try
{
    var result = new PABCBuild().Build(args[1]);
    foreach (var diagnostic in result.Diagnostics)
        (diagnostic.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase) ? Console.Error : Console.Out).WriteLine(diagnostic);
    if (!result.Success) return 1;
    Console.WriteLine("Build succeeded: " + result.OutputFile);
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine("error PABC9000: " + e.Message);
    return 1;
}
