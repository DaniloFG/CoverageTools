using System.Text.RegularExpressions;

namespace CoverageTools.Core.Adapters;

/// <summary>Node projects tested with Jest: its own coverage, through the <c>test</c> script when that hands its arguments to Jest.</summary>
public sealed class JestAdapter : IAdapter
{
    private const string Hint = "Jest did not write a coverage report. Check that the project's tests run with \"--coverage\".";

    /// <summary>Create React App runs Jest as <c>react-scripts test</c>.</summary>
    private static readonly Regex Tool = new($@"^(?:jest|react-scripts test)(?:{NodeShared.Space}|\z)", RegexOptions.CultureInvariant);

    /// <summary>The watch flags that <c>CI=true</c> does not turn off. Jest's <c>-w</c> is none of them: it sets the number of workers.</summary>
    private static readonly Regex Watch =
        new($@"{NodeShared.Space}--watch(?:All)?(?:=true)?(?:{NodeShared.Space}|\z)", RegexOptions.CultureInvariant);

    private static readonly string[] ConfigurationFiles =
        ["jest.config.js", "jest.config.ts", "jest.config.mjs", "jest.config.cjs", "jest.config.mts", "jest.config.cts", "jest.config.json"];

    public AdapterId Id => AdapterId.Jest;

    public Project? Detect(string candidate, IFileReader files)
    {
        var file = NodeShared.PackageFileOf(candidate, files.Rules);
        return PackageJson.Read(file, files) is { } package && IsJest(package, files.Rules.DirName(file), files)
            ? NodeShared.ProjectOf(Id, file, package, supportsPartial: true, files.Rules)
            : null;
    }

    public bool IsTestFile(Project project, string path, IFileReader files) =>
        NodeShared.PathOfProject(project.Directory, path, files.Rules) is { } relative && NodeShared.IsTestFileName(relative);

    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken)
    {
        var rules = context.Files.Rules;
        var package = PackageJson.Read(rules.Join(project.Directory, "package.json"), context.Files) ?? PackageJson.Empty;
        var manager = NodeShared.PackageManagerOf(project.Directory, context.Files, project.WorkspaceFolder);
        var script = NodeShared.ScriptTailCalls(package, Tool, Watch);
        IReadOnlyList<IReadOnlyList<string>> selections = [[]];
        if (!target.IsFull)
        {
            var tests = NodeShared.SelectedTestFiles(
                project.Directory, target.Paths, context.Files, context.Settings.Exclude, NodeShared.IsTestFileName, cancellationToken);
            if (tests.Count == 0) return Task.FromResult(NodeShared.NothingToRun(context, NodeShared.NoTestFilesHint));
            selections = NodeShared.SplitByCost(
                tests.Select(test => rules.RelativePosix(project.Directory, test)).ToArray(),
                NodeShared.LineLength(Call(NodeShared.ChunkDirectory(context.TempDirectory, 9999, 2, rules), [])),
                NodeShared.CommandLineLimit(context));
        }
        return Task.FromResult(NodeShared.PlanOf(project, context, script, selections, Call, Hint));

        CommandCall Call(string directory, IReadOnlyList<string> selection)
        {
            string[] arguments =
            [
                "--coverage", "--coverageReporters=json", $"--coverageDirectory={directory}", .. context.Settings.NodeExtraArgs,
                // Without it, they would be patterns, next to any pattern the script has.
                .. target.IsFull ? [] : (string[])["--runTestsByPath", .. selection],
            ];
            return script is null ? NodeShared.RunLocalBin(manager, "jest", arguments) : NodeShared.RunScript(manager, script.Script, arguments);
        }
    }

    internal static bool IsJest(PackageJson package, string directory, IFileReader files) =>
        package.Has("jest")
        || NodeShared.ScriptTailCalls(package, Tool) is not null
        || ConfigurationFiles.Any(name => files.Exists(files.Rules.Join(directory, name)));
}
