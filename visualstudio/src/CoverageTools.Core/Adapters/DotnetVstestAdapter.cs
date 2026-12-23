namespace CoverageTools.Core.Adapters;

/// <summary>.NET projects whose tests run on VSTest: <c>dotnet test</c> with the data collector the project has.</summary>
public sealed class DotnetVstestAdapter : IAdapter
{
    public AdapterId Id => AdapterId.DotnetVstest;

    public Project? Detect(string candidate, IFileReader files) => throw new NotImplementedException();

    public bool IsTestFile(Project project, string path, IFileReader files) => throw new NotImplementedException();

    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
