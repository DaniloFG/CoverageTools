namespace CoverageTools.Core.Adapters;

/// <summary>Node projects with a <c>test</c> script of another tool: under c8, or with Node's own coverage for <c>node --test</c>.</summary>
public sealed class NodeGenericAdapter : IAdapter
{
    public AdapterId Id => AdapterId.NodeGeneric;

    public Project? Detect(string candidate, IFileReader files) => throw new NotImplementedException();

    public bool IsTestFile(Project project, string path, IFileReader files) => throw new NotImplementedException();

    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
