namespace PabcNuGet.Core;

public sealed record PackageInfo(
    string Id,
    string Version,
    string Authors,
    string? Description,
    IReadOnlyList<string> Dependencies);

public sealed record PackRequest(
    string DllPath,
    string Id,
    string Version,
    string Author,
    string Description,
    string TargetFramework = "net10.0");
