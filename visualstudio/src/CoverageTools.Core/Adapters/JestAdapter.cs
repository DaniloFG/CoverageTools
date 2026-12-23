namespace CoverageTools.Core.Adapters;

/// <summary>Node projects tested with Jest: its own coverage, through the <c>test</c> script when that hands its arguments to Jest.</summary>
public sealed class JestAdapter : IAdapter
{
    public AdapterId Id => AdapterId.Jest;

    public Project? Detect(string candidate, IFileReader files) => throw new NotImplementedException();

    public bool IsTestFile(Project project, string path, IFileReader files) => throw new NotImplementedException();

    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
