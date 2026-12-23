namespace CoverageTools.Core.Adapters;

/// <summary>
/// The command line of a <c>coverageTools.commands</c> entry, run by the platform's shell in the folder of the project, with every
/// <c>${coverageDir}</c> replaced by the temporary directory of the run. The report is looked for there; when the command does not mention it, in the
/// folder of the project, where only reports written during the run count.
/// </summary>
public sealed class CustomAdapter : IAdapter
{
    private const string CoverageDirectory = "${coverageDir}";

    private const string Hint =
        "The custom command wrote no coverage report the extension can read. "
        + "Write an Istanbul JSON, Cobertura or LCOV report into \"${coverageDir}\".";

    public AdapterId Id => AdapterId.Custom;

    /// <summary>None: these projects come from the settings (see <see cref="Project.ForCommand"/>).</summary>
    public Project? Detect(string candidate, IFileReader files) => null;

    /// <summary>No: a command is run whole.</summary>
    public bool IsTestFile(Project project, string path, IFileReader files) => false;

    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken)
    {
        // Put in as it is: whoever wrote the command line quotes it when the path may have spaces.
        var command = project.Command ?? "";
        return Task.FromResult(new RunPlan
        {
            Steps = [new CommandSpec(command.Replace(CoverageDirectory, context.TempDirectory), [], project.Directory) { Shell = true }],
            ReportSearchDirectory = command.Contains(CoverageDirectory) ? context.TempDirectory : project.Directory,
            Hint = Hint,
        });
    }
}
