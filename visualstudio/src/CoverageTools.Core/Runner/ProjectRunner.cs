using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Runner;

/// <summary>What a <see cref="ProjectRunner"/> works with.</summary>
public sealed record ProjectRunnerServices
{
    /// <summary>By the id a project carries (see <see cref="AdapterRegistry.ForRuns"/>).</summary>
    public required IReadOnlyDictionary<AdapterId, IAdapter> Adapters { get; init; }

    public required IProcessRunner Processes { get; init; }

    public required IReportLoader Reports { get; init; }

    /// <summary>Where the coverage goes: replaced after a full run, added after a partial one.</summary>
    public required ICoverageSink Coverage { get; init; }

    /// <summary>A new reader for each run, as adapters remember what they read through one.</summary>
    public required Func<IFileReader> MakeReader { get; init; }

    /// <summary>Keeps the watcher from taking in the reports of a run (see <see cref="RunSuppressions.Suppress"/>).</summary>
    public required Func<string, IDisposable> Suppress { get; init; }

    public required EngineOptions Options { get; init; }
}

/// <summary>
/// Runs one project's tests with coverage and loads the report. Reports are written to a new directory outside the workspace, which is always
/// removed, and the watcher ignores the project meanwhile.
/// </summary>
public sealed class ProjectRunner : IProjectRunner
{
    public ProjectRunner(ProjectRunnerServices services)
    {
    }

    /// <inheritdoc />
    public Task<RunOutcome> RunAsync(RunItem item, RunContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
