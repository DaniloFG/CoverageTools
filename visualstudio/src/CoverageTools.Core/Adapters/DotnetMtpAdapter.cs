namespace CoverageTools.Core.Adapters;

/// <summary>.NET projects whose tests run on Microsoft.Testing.Platform: <c>dotnet run</c> of the test application.</summary>
public sealed class DotnetMtpAdapter : IAdapter
{
    public AdapterId Id => AdapterId.DotnetMtp;

    /// <summary>The arguments that run only the tests of these classes; null for a framework without a filter known to work.</summary>
    public static IReadOnlyList<string>? FilterArguments(DotnetTestFramework? framework, IReadOnlyList<DotnetTestType> types) =>
        throw new NotImplementedException();

    public Project? Detect(string candidate, IFileReader files) => throw new NotImplementedException();

    public bool IsTestFile(Project project, string path, IFileReader files) => throw new NotImplementedException();

    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
