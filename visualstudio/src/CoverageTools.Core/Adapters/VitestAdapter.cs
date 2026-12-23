namespace CoverageTools.Core.Adapters;

/// <summary>Node projects tested with Vitest: its own coverage, with the provider the project has.</summary>
public sealed class VitestAdapter : IAdapter
{
    public AdapterId Id => AdapterId.Vitest;

    public Project? Detect(string candidate, IFileReader files) => throw new NotImplementedException();

    public bool IsTestFile(Project project, string path, IFileReader files) => throw new NotImplementedException();

    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
