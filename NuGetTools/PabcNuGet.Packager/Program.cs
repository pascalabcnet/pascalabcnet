using PabcNuGet.Core;

try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch (IOException) { }

if (args.Length < 5 || args.Length > 6)
{
    Console.WriteLine("Использование: PabcNuGet.Packager <dll> <packageId> <version> <author> <description> [targetFramework]");
    Console.WriteLine("  targetFramework по умолчанию: net10.0");
    return 1;
}

var request = new PackRequest(
    args[0],
    args[1],
    args[2],
    args[3],
    args[4],
    args.Length > 5 ? args[5] : "net10.0");

try
{
    var nupkgPath = PackageFactory.CreatePackage(request);
    Console.WriteLine(nupkgPath);
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Ошибка: {ex.Message}");
    return 1;
}
