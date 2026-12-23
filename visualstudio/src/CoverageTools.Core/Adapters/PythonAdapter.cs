namespace CoverageTools.Core.Adapters;

/// <summary>Python projects: pytest with pytest-cov, or coverage.py with pytest or unittest, whichever the interpreter has.</summary>
public sealed class PythonAdapter : IAdapter
{
    public AdapterId Id => AdapterId.Python;

    /// <summary>
    /// The interpreter of a project: the one of the settings, the project's own <c>.venv</c> or <c>venv</c>, or the usual one of the
    /// platform. When that one cannot be started, <see cref="PlanAsync"/> tries the other usual names.
    /// </summary>
    public static string InterpreterOf(string projectDirectory, Settings settings, IFileReader files) => throw new NotImplementedException();

    /// <summary>
    /// Whether the configuration file pytest would read turns coverage on by itself, so that <c>--cov</c> must not be given again.
    /// </summary>
    /// <param name="stopAt">The last folder that is searched, upwards.</param>
    public static bool ConfigurationHasCoverage(string projectDirectory, IFileReader files, string? stopAt = null) =>
        throw new NotImplementedException();

    public Project? Detect(string candidate, IFileReader files) => throw new NotImplementedException();

    public bool IsTestFile(Project project, string path, IFileReader files) => throw new NotImplementedException();

    /// <summary>Asks the interpreter which tools it has (<see cref="PlanContext.Probe"/>) before it plans.</summary>
    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
