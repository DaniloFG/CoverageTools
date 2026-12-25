namespace CoverageTools.Core.Adapters;

/// <summary>.NET projects whose tests run on Microsoft.Testing.Platform: <c>dotnet run</c> of the test application.</summary>
public sealed class DotnetMtpAdapter : IAdapter
{
    private const string Hint =
        "The test project did not write a coverage report. "
        + "Microsoft.Testing.Platform projects need the \"Microsoft.Testing.Extensions.CodeCoverage\" package.";

    /// <summary>A filter that matches no test ends the application without a report, too.</summary>
    private const string PartialHint =
        "The test project did not write a coverage report. Either no test matched the selection, "
        + "or the project lacks the \"Microsoft.Testing.Extensions.CodeCoverage\" package.";

    private const string NoPartialHint =
        "This test framework cannot run part of a project on Microsoft.Testing.Platform; run the whole project instead.";

    public AdapterId Id => AdapterId.DotnetMtp;

    /// <summary>The arguments that run only the tests of these classes; null for a framework without a filter known to work.</summary>
    public static IReadOnlyList<string>? FilterArguments(DotnetTestFramework? framework, IReadOnlyList<DotnetTestType> types) => framework switch
    {
        DotnetTestFramework.MSTest or DotnetTestFramework.NUnit => ["--filter", DotnetSource.FullyQualifiedNameFilter(types)],
        DotnetTestFramework.Xunit3 => types.SelectMany(type => new[] { "--filter-class", type.Name }).ToArray(),
        DotnetTestFramework.TUnit => ["--treenode-filter", TreeNodeFilter(types)],
        _ => null,
    };

    public Project? Detect(string candidate, IFileReader files) =>
        DotnetProjects.TestFactsOf(candidate, files) is { UsesTestingPlatform: true } facts
            ? DotnetProjects.Of(Id, candidate, facts, HasFilter(facts), files.Rules)
            : null;

    public bool IsTestFile(Project project, string path, IFileReader files) =>
        DotnetSource.IsTestFile(project.Directory, path, files, project.Facts?.Framework);

    /// <summary>
    /// The test project is a program, so <c>dotnet run</c> serves every SDK and every mode of <c>dotnet test</c>. Its launch profile is for people.
    /// </summary>
    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken)
    {
        var facts = DotnetProjects.FactsOf(project, context.Files);
        if (!target.IsFull && !HasFilter(facts)) return Task.FromResult(DotnetProjects.NothingToRun(context, NoPartialHint));
        return Task.FromResult(DotnetProjects.Plan(project, facts, target, context, Arguments, target.IsFull ? Hint : PartialHint, cancellationToken));

        IReadOnlyList<string> Arguments(IReadOnlyList<DotnetTestType> types, string directory) =>
        [
            "run", "--project", DotnetProjects.FileOf(project), "--no-launch-profile",
            .. facts.TargetFrameworks.Count > 1 ? (string[])["--framework", facts.TargetFrameworks[0]] : [],
            "--",
            "--coverage", "--coverage-output-format", "cobertura",
            "--coverage-output", context.Files.Rules.Join(directory, "coverage.cobertura.xml"),
            "--results-directory", directory,
            .. types.Count > 0 ? FilterArguments(facts.Framework, types)! : [],
            .. context.Settings.DotnetExtraArgs,
        ];
    }

    private static bool HasFilter(ProjectFacts facts) => FilterArguments(facts.Framework, []) is not null;

    /// <summary>
    /// <c>/assembly/namespace/class/test</c>. Each part has its own alternatives, so classes of several namespaces also bring those of the same name
    /// in the other namespaces.
    /// </summary>
    private static string TreeNodeFilter(IReadOnlyList<DotnetTestType> types)
    {
        var names = types.Select(type =>
        {
            var nested = type.Name.IndexOf('+');
            var dot = type.Name.LastIndexOf('.', nested < 0 ? type.Name.Length - 1 : nested);
            return (Namespace: dot < 0 ? "" : type.Name.Substring(0, dot), Class: type.Name.Substring(dot + 1));
        }).ToArray();
        // Nothing names the global namespace but the sign for every one.
        var namespaces = names.Any(name => name.Namespace.Length == 0) ? "*" : AnyOf(names.Select(name => name.Namespace));
        return $"/*/{namespaces}/{AnyOf(names.Select(name => name.Class))}/*";
    }

    private static string AnyOf(IEnumerable<string> names)
    {
        var distinct = names.Distinct().ToArray();
        return distinct.Length == 1 ? distinct[0] : $"({string.Join("|", distinct)})";
    }
}
