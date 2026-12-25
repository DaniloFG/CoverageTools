namespace CoverageTools.Core.Adapters;

/// <summary>What the two .NET adapters have in common.</summary>
internal static class DotnetProjects
{
    /// <summary>
    /// The most that the test classes of one command may take. Windows ends a command line at 32,767 characters; the rest is for the paths and for
    /// what the user adds.
    /// </summary>
    private const int MaxFilterLength = 24_000;

    /// <summary>What <c>FullyQualifiedName~</c> and the signs around it, the longest way to name a class, add to its name.</summary>
    private const int LengthPerClass = 21;

    /// <summary>The project of a <c>.csproj</c> with these facts.</summary>
    public static Project Of(AdapterId adapter, string projectFile, ProjectFacts facts, bool supportsPartial, PathRules rules) => new()
    {
        Key = Project.KeyOf(projectFile),
        Adapter = adapter,
        Directory = rules.DirName(projectFile),
        DefiningFile = projectFile,
        Name = rules.BaseNameWithoutExtension(projectFile),
        SupportsPartial = supportsPartial,
        Facts = facts,
    };

    /// <summary>What a <c>.csproj</c> says of a test project; null for any other candidate.</summary>
    public static ProjectFacts? TestFactsOf(string candidate, IFileReader files) =>
        candidate.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && ProjectFacts.Read(candidate, files) is { IsTest: true } facts ? facts : null;

    public static ProjectFacts FactsOf(Project project, IFileReader files) => project.Facts ?? ProjectFacts.Read(FileOf(project), files);

    public static string FileOf(Project project) => project.DefiningFile ?? project.Directory;

    /// <summary>A run of the whole project, or of the test classes of the target, in as many commands as they need.</summary>
    /// <param name="arguments">Those of <c>dotnet</c>, from the classes to run, none for all, and the directory for the report.</param>
    public static RunPlan Plan(
        Project project,
        ProjectFacts facts,
        RunTarget target,
        PlanContext context,
        Func<IReadOnlyList<DotnetTestType>, string, IReadOnlyList<string>> arguments,
        string hint,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<IReadOnlyList<DotnetTestType>> parts = [[]];
        if (!target.IsFull)
        {
            var types = DotnetSource.TestTypesOf(target.Paths, context.Settings.Exclude, facts.Framework, context.Files, cancellationToken);
            if (types.Count == 0) return NothingToRun(context, DotnetSource.NoTestClassesHint);
            parts = Split(types, context.CommandLineLimit ?? (context.Files.Rules.IsWindows ? MaxFilterLength : int.MaxValue));
        }
        var steps = parts.Select((types, i) =>
        {
            var directory = parts.Count == 1 ? context.TempDirectory : context.Files.Rules.Join(context.TempDirectory, $"part-{i + 1}");
            return new CommandSpec("dotnet", arguments(types, directory), project.Directory);
        });
        return new RunPlan
        {
            Steps = steps.ToArray(),
            ReportSearchDirectory = context.TempDirectory,
            UnionReports = parts.Count > 1,
            Hint = hint,
        };
    }

    public static RunPlan NothingToRun(PlanContext context, string hint) =>
        new() { Steps = [], ReportSearchDirectory = context.TempDirectory, Hint = hint };

    private static IReadOnlyList<IReadOnlyList<DotnetTestType>> Split(IReadOnlyList<DotnetTestType> types, int limit)
    {
        var parts = new List<List<DotnetTestType>>();
        var length = 0;
        foreach (var type in types)
        {
            var added = type.Name.Length + LengthPerClass;
            if (parts.Count == 0 || length > limit - added)
            {
                parts.Add([]);
                length = 0;
            }
            parts[parts.Count - 1].Add(type);
            length += added;
        }
        return parts;
    }
}
