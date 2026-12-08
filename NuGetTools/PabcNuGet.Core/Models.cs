namespace PabcNuGet.Core;

public sealed record PackageInfo(
    string Id,
    string Version,
    string Authors,
    string? Description,
    IReadOnlyList<string> Dependencies);

public sealed record NativeFile(string Path, string Rid);

public sealed record PackRequest(
    string DllPath,
    string Id,
    string Version,
    string Author,
    string Description,
    string TargetFramework = "net10.0",
    IReadOnlyList<NativeFile>? NativeFiles = null,
    IReadOnlyList<string>? ContentFiles = null);
