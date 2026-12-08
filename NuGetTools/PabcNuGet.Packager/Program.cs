using PabcNuGet.Core;

try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch (IOException) { }

var positionals = new List<string>();
var nativePaths = new List<string>();
var contentPaths = new List<string>();
var rid = "win-x64";

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--native":
        case "--content":
        case "--rid":
            if (i + 1 >= args.Length)
            {
                Console.Error.WriteLine($"Не указано значение для {args[i]}.");
                return 1;
            }

            var value = args[++i];
            if (args[i - 1] == "--native")
                nativePaths.Add(value);
            else if (args[i - 1] == "--content")
                contentPaths.Add(value);
            else
                rid = value;
            break;
        default:
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"Неизвестный параметр: {args[i]}.");
                return 1;
            }
            positionals.Add(args[i]);
            break;
    }
}

if (positionals.Count < 5 || positionals.Count > 6)
{
    Console.WriteLine("Использование: PabcNuGet.Packager <dll> <packageId> <version> <author> <description> [targetFramework]");
    Console.WriteLine("  targetFramework по умолчанию: net10.0");
    Console.WriteLine("  --native <path>  нативный файл (можно повторять)");
    Console.WriteLine("  --rid <rid>      RID для --native (по умолчанию win-x64)");
    Console.WriteLine("  --content <path> content-файл (можно повторять)");
    return 1;
}

var request = new PackRequest(
    positionals[0],
    positionals[1],
    positionals[2],
    positionals[3],
    positionals[4],
    positionals.Count > 5 ? positionals[5] : "net10.0",
    nativePaths.Select(path => new NativeFile(path, rid)).ToList(),
    contentPaths);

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
