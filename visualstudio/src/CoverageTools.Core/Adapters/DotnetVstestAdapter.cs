namespace CoverageTools.Core.Adapters;

/// <summary>.NET projects whose tests run on VSTest: <c>dotnet test</c> with the data collector the project has.</summary>
public sealed class DotnetVstestAdapter : IAdapter
{
    private const string Hint = "No coverage report was produced. Check that the test project builds and that its tests run with \"dotnet test\".";

    public AdapterId Id => AdapterId.DotnetVstest;

    public Project? Detect(string candidate, IFileReader files) =>
        DotnetProjects.TestFactsOf(candidate, files) is { UsesTestingPlatform: false } facts
            ? DotnetProjects.Of(Id, candidate, facts, supportsPartial: true, files.Rules)
            : null;

    public bool IsTestFile(Project project, string path, IFileReader files) => DotnetSource.IsTestFile(project.Directory, path, files);

    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken)
    {
        var facts = DotnetProjects.FactsOf(project, context.Files);
        var plan = DotnetProjects.Plan(project, facts, target, context, Arguments, Hint, cancellationToken);
        // One report for each target framework: together they are the coverage of the project.
        return Task.FromResult(plan.Steps.Count > 0 ? plan with { UnionReports = true } : plan);

        IReadOnlyList<string> Arguments(IReadOnlyList<DotnetTestType> types, string directory) =>
        [
            "test", DotnetProjects.FileOf(project),
            .. CollectionArguments(facts, context.Settings.DotnetCollector, directory),
            "--results-directory", directory,
            .. types.Count > 0 ? (string[])["--filter", DotnetSource.FullyQualifiedNameFilter(types)] : [],
            .. context.Settings.DotnetExtraArgs,
        ];
    }

    /// <summary>
    /// What makes the tests write a Cobertura report into a directory: the collector of the setting; or what the project has of coverlet, its
    /// collector before its MSBuild integration; or the collector of Microsoft, which comes with <c>Microsoft.NET.Test.Sdk</c>.
    /// </summary>
    private static IReadOnlyList<string> CollectionArguments(ProjectFacts facts, string setting, string directory)
    {
        var collector = setting.Trim();
        // As it is written for a shell. There is none here to take the quotes away.
        if (collector.Length > 1 && collector[0] == '"' && collector[collector.Length - 1] == '"')
            collector = collector.Substring(1, collector.Length - 2).Trim();
        if (collector.Length > 0) return [$"--collect:{collector}"];
        if (facts.Packages.Contains("coverlet.collector")) return ["--collect:XPlat Code Coverage"];
        return facts.Packages.Contains("coverlet.msbuild")
            // A backslash at the end would escape the quote that Windows needs after a path with a blank.
            ? ["/p:CollectCoverage=true", "/p:CoverletOutputFormat=cobertura", $"/p:CoverletOutput={directory}/"]
            : ["--collect:Code Coverage;Format=cobertura"];
    }
}
