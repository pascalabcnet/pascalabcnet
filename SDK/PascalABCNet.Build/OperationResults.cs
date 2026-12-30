namespace PascalABCNet.Build;

public sealed record BuildDiagnostic(string Severity, string Code, string Message, string? File = null, int Line = 1, int Column = 1)
{
    public override string ToString() => (File == null ? "" : $"{File}({Line},{Column}): ") + $"{Severity.ToLowerInvariant()} {Code}: {Message}";
}

public sealed record BuildResult(bool Success, string? OutputFile, IReadOnlyList<BuildDiagnostic> Diagnostics);
public sealed record RestoreResult(bool Success, string? AssetsFile, IReadOnlyList<BuildDiagnostic> Diagnostics);
/// <summary>ExitCode is null when build or process startup fails; otherwise it is the application's exit code.</summary>
public sealed record RunResult(bool Success, int? ExitCode, IReadOnlyList<BuildDiagnostic> Diagnostics);
/// <summary>DeletedDirectories also reports completed deletions if a later deletion fails.</summary>
public sealed record CleanResult(bool Success, IReadOnlyList<string> DeletedDirectories, IReadOnlyList<BuildDiagnostic> Diagnostics);
