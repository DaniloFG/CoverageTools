namespace CoverageTools.Core.Adapters;

/// <summary>
/// The command line of a <c>coverageTools.commands</c> entry, run by the platform's shell in the folder of the project, with every
/// <c>${coverageDir}</c> replaced by the temporary directory of the run. The report is looked for there; when the command does not mention it, in the
/// folder of the project, where only reports written during the run count.
/// </summary>
public sealed class CustomAdapter : IAdapter
{
    public AdapterId Id => AdapterId.Custom;

    /// <summary>None: these projects come from the settings (see <see cref="Project.ForCommand"/>).</summary>
    public Project? Detect(string candidate, IFileReader files) => throw new NotImplementedException();

    /// <summary>No: a command is run whole.</summary>
    public bool IsTestFile(Project project, string path, IFileReader files) => throw new NotImplementedException();

    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
