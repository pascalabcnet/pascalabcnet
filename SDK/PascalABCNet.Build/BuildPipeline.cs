using System.ComponentModel;
using System.Diagnostics;
using Languages.Integration;
using PascalABCCompiler;
using PascalABCCompiler.Errors;
using PascalABCNet.PackageServices;

namespace PascalABCNet.Build;

/// <summary>Shared stages for all SDK commands. Not safe for parallel in-process compilation.</summary>
public sealed class BuildPipeline
{
    public BuildResult Build(string projectFile) => Build(projectFile, configuration: null);

    public BuildResult Build(string projectFile, string? configuration) => Execute(projectFile,
        diagnostics => BuildCore(projectFile, configuration, diagnostics),
        diagnostics => new BuildResult(false, null, diagnostics));

    public RestoreResult Restore(string projectFile) => Restore(projectFile, configuration: null);

    public RestoreResult Restore(string projectFile, string? configuration) => Execute(projectFile, diagnostics =>
    {
        var state = PrepareCompilation(ProjectLoader.LoadProject(projectFile, requireMainFile: true, configuration));
        var packages = CollectPackageRequirements(state);
        var graph = RestorePackages(state.Project, packages.Requirements, diagnostics);
        return new RestoreResult(!HasErrors(diagnostics), HasErrors(diagnostics) ? null : graph.AssetsFilePath, diagnostics);
    }, diagnostics => new RestoreResult(false, null, diagnostics));

    /// <summary>Builds first, inherits console streams, waits, and returns the application's exit code.</summary>
    public RunResult Run(string projectFile, IReadOnlyList<string>? arguments = null) => Run(projectFile, arguments, configuration: null);

    public RunResult Run(string projectFile, IReadOnlyList<string>? arguments, string? configuration) => Execute(projectFile, diagnostics =>
    {
        var build = BuildCore(projectFile, configuration, diagnostics);
        if (!build.Success)
            return new RunResult(false, null, diagnostics);
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(projectFile))!
        };
        start.ArgumentList.Add(build.OutputFile!);
        foreach (var argument in arguments ?? Array.Empty<string>())
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Не удалось запустить приложение.");
        process.WaitForExit();
        return new RunResult(process.ExitCode == 0, process.ExitCode, diagnostics);
    }, diagnostics => new RunResult(false, null, diagnostics));

    public CleanResult Clean(string projectFile) => Clean(projectFile, configuration: null);

    public CleanResult Clean(string projectFile, string? configuration)
    {
        var deleted = new List<string>();
        return Execute(projectFile, diagnostics =>
        {
            // Clean needs valid project metadata, but never a parser, compiler or NuGet restore.
            var project = ProjectLoader.LoadProject(projectFile, requireMainFile: false, configuration);
            ProjectArtifacts.Clean(project, deleted);
            return new CleanResult(true, deleted, diagnostics);
        }, diagnostics => new CleanResult(false, deleted, diagnostics));
    }

    private static BuildResult BuildCore(string projectFile, string? configuration, List<BuildDiagnostic> diagnostics)
    {
        var state = PrepareCompilation(ProjectLoader.LoadProject(projectFile, requireMainFile: true, configuration));
        var packages = CollectPackageRequirements(state);
        var graph = RestorePackages(state.Project, packages.Requirements, diagnostics);
        if (HasErrors(diagnostics)) return new BuildResult(false, null, diagnostics);
        state.Options.ProjectPackages = new ProjectPackageContext(graph, packages.Requirements, state.Project.ProjectFile, packages.Origins);
        return Compile(state, diagnostics);
    }

    private static CompilationState PrepareCompilation(ProjectDescription project)
    {
        ProjectArtifacts.ValidateForWrite(project);
        if (!Languages.Facade.LanguageProvider.Instance.Languages.Any())
            LanguageIntegrator.LoadAllLanguages();
        var compiler = new Compiler();
        var options = new CompilerOptions(project.MainFile, CompilerOptions.OutputType.ConsoleApplicaton)
        {
            OutputDirectory = ProjectArtifacts.OutputDirectory(project),
            // OutputFileName's setter strips one extension: append .exe to preserve dotted AssemblyName.
            OutputFileName = project.AssemblyName + ".exe",
            Debug = project.Configuration == "Debug",
            ProjectReferences = project.References.ToArray(),
            SavePCU = false, SaveDocumentation = false, Rebuild = true, UseDllForSystemUnits = false
        };
        compiler.CompilerOptions = options;
        return new CompilationState(project, compiler, options);
    }

    private static CollectedPackages CollectPackageRequirements(CompilationState state)
    {
        var collector = new ProjectPackageCollector(state.Compiler, state.Project);
        return new CollectedPackages(collector.Collect(), collector.Origins);
    }

    private static ResolvedPackageGraph RestorePackages(ProjectDescription project, IReadOnlyList<PackageRequirement> requirements,
        List<BuildDiagnostic> diagnostics)
    {
        ProjectArtifacts.EnsureIntermediate(project);
        var graph = new PackageRestoreService().RestoreAsync(new PackageRestoreRequest
        {
            Packages = requirements, TargetFramework = project.TargetFramework,
            ProgramFilePath = project.MainFile, ConfigurationDirectory = project.Directory,
            RestoreDirectory = ProjectArtifacts.RestoreDirectory(project)
        }).GetAwaiter().GetResult();
        diagnostics.AddRange(graph.Diagnostics.Select(d => new BuildDiagnostic(d.Severity, d.Code, d.Message, project.ProjectFile)));
        return graph;
    }

    private static BuildResult Compile(CompilationState state, List<BuildDiagnostic> diagnostics)
    {
        ProjectArtifacts.EnsureOutput(state.Project);
        string? output = state.Compiler.Compile(state.Options);
        diagnostics.AddRange(state.Compiler.ErrorsList.Select(FromCompilerError));
        diagnostics.AddRange(state.Compiler.Warnings.Select(w => new BuildDiagnostic("Warning", "PABC1002", w.ToString())));
        bool success = output != null && !HasErrors(diagnostics) && File.Exists(output);
        return new BuildResult(success, success ? output : null, diagnostics);
    }

    private static bool HasErrors(IEnumerable<BuildDiagnostic> diagnostics) =>
        diagnostics.Any(d => d.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase));

    // One diagnostic boundary for project loading, parser, restore, IO and process startup.
    private static T Execute<T>(string projectFile, Func<List<BuildDiagnostic>, T> operation,
        Func<IReadOnlyList<BuildDiagnostic>, T> failure)
    {
        var diagnostics = new List<BuildDiagnostic>();
        try { return operation(diagnostics); }
        catch (ProjectException e) { diagnostics.Add(new("Error", "PABC2001", e.Message, e.File, e.Line, e.Column)); }
        catch (Error e) { diagnostics.Add(FromCompilerError(e)); }
        catch (PackageRestoreException e)
        { diagnostics.AddRange(e.Diagnostics.Select(d => new BuildDiagnostic(d.Severity, d.Code, d.Message, projectFile))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or Win32Exception or InvalidOperationException)
        { diagnostics.Add(new("Error", "PABC2002", e.Message, projectFile)); }
        return failure(diagnostics);
    }

    private static BuildDiagnostic FromCompilerError(Error error)
    {
        if (error is LocatedError located)
            return new("Error", "PABC1001", error.ToString(), located.FileName,
                located.SourceLocation?.BeginPosition.Line ?? 1, located.SourceLocation?.BeginPosition.Column ?? 1);
        return new("Error", "PABC1001", error.ToString());
    }

    private sealed record CompilationState(ProjectDescription Project, Compiler Compiler, CompilerOptions Options);
    private sealed record CollectedPackages(IReadOnlyList<PackageRequirement> Requirements,
        IReadOnlyDictionary<string, ProjectPackageOrigin> Origins);
}
