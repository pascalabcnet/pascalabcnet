using Languages.Integration;
using PascalABCCompiler;
using PascalABCCompiler.Errors;
using PascalABCNet.PackageServices;

namespace PascalABCNet.Build;

public sealed record BuildDiagnostic(string Severity, string Code, string Message, string? File = null, int Line = 1, int Column = 1)
{
    public override string ToString() => (File == null ? "" : $"{File}({Line},{Column}): ") + $"{Severity.ToLowerInvariant()} {Code}: {Message}";
}
public sealed record BuildResult(bool Success, string? OutputFile, IReadOnlyList<BuildDiagnostic> Diagnostics);

/// <summary>Single-build orchestrator. Compiler services are not safe for parallel in-process builds.</summary>
public sealed class PABCBuild
{
    public BuildResult Build(string projectFile)
    {
        var diagnostics = new List<BuildDiagnostic>();
        try
        {
            var project = ProjectLoader.LoadProject(projectFile);
            if (!Languages.Facade.LanguageProvider.Instance.Languages.Any())
                LanguageIntegrator.LoadAllLanguages();
            var compiler = new Compiler();
            var options = new CompilerOptions(project.MainFile, CompilerOptions.OutputType.ConsoleApplicaton)
            {
                OutputDirectory = Path.Combine(project.Directory, "bin", project.TargetFramework),
                SavePCU = false, SaveDocumentation = false, Rebuild = true, UseDllForSystemUnits = false
            };
            compiler.CompilerOptions = options;
            var collector = new ProjectPackageCollector(compiler, project);
            var requirements = collector.Collect();
            var graph = new PackageRestoreService().RestoreAsync(new PackageRestoreRequest
            {
                Packages = requirements, TargetFramework = project.TargetFramework,
                ProgramFilePath = project.MainFile, ConfigurationDirectory = project.Directory,
                RestoreDirectory = Path.Combine(project.Directory, "obj", project.TargetFramework, "restore")
            }).GetAwaiter().GetResult();
            diagnostics.AddRange(graph.Diagnostics.Select(d => new BuildDiagnostic(d.Severity, d.Code, d.Message, project.ProjectFile)));
            options.ProjectPackages = new ProjectPackageContext(graph, requirements, project.ProjectFile, collector.Origins);
            Directory.CreateDirectory(options.OutputDirectory);
            string? output = compiler.Compile(options);
            diagnostics.AddRange(compiler.ErrorsList.Select(FromCompilerError));
            diagnostics.AddRange(compiler.Warnings.Select(w => new BuildDiagnostic("Warning", "PABC1002", w.ToString())));
            bool success = output != null && compiler.ErrorsList.Count == 0 && File.Exists(output);
            return new BuildResult(success, success ? output : null, diagnostics);
        }
        catch (ProjectException e) { diagnostics.Add(new("Error", "PABC2001", e.Message, e.File, e.Line, e.Column)); }
        catch (Error e) { diagnostics.Add(FromCompilerError(e)); }
        catch (PackageRestoreException e) { diagnostics.AddRange(e.Diagnostics.Select(d => new BuildDiagnostic(d.Severity, d.Code, d.Message, projectFile))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        { diagnostics.Add(new("Error", "PABC2002", e.Message, projectFile)); }
        return new BuildResult(false, null, diagnostics);
    }

    private static BuildDiagnostic FromCompilerError(Error error)
    {
        if (error is LocatedError located)
            return new("Error", "PABC1001", error.ToString(), located.FileName,
                located.SourceLocation?.BeginPosition.Line ?? 1, located.SourceLocation?.BeginPosition.Column ?? 1);
        return new("Error", "PABC1001", error.ToString());
    }
}
