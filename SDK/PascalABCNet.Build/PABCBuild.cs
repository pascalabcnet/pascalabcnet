namespace PascalABCNet.Build;

/// <summary>Compatibility facade for the original build API. All stages live in BuildPipeline.</summary>
public sealed class PABCBuild
{
    public BuildResult Build(string projectFile) => new BuildPipeline().Build(projectFile);
    public BuildResult Build(string projectFile, string? configuration) => new BuildPipeline().Build(projectFile, configuration);
}
