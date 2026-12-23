using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core;

/// <summary>
/// Everything Coverage Tools does, without the editor: finds the test projects of what is open, runs them with coverage, takes in the reports that
/// others write, and adds it all up per project, so that running one does not erase another.
/// </summary>
/// <remarks>
/// <para>
/// Every member may be called on any thread, the UI thread included: none waits for the disk, for a process or for another caller. What a property
/// gives is immutable.
/// </para>
/// <para>
/// Events are raised on pool threads, one at a time, in the order things happened and under no lock, after the property they are about has
/// its new value; several changes may be told by one event. A handler that throws is written to the output and does not keep the others from the event.
/// </para>
/// </remarks>
public sealed class CoverageEngine : IDisposable
{
    public CoverageEngine(EngineOptions options)
        : this(options, new EngineServices())
    {
    }

    internal CoverageEngine(EngineOptions options, EngineServices services)
    {
    }

    /// <summary>What is open; null when nothing is.</summary>
    public WorkspaceRoots? Roots => throw new NotImplementedException();

    /// <summary>How far the search for test projects is, and what it found.</summary>
    public DiscoveryStatus Discovery => throw new NotImplementedException();

    public event EventHandler? DiscoveryChanged
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <summary>The accumulated coverage.</summary>
    public CoverageSnapshot Coverage => throw new NotImplementedException();

    /// <summary>
    /// The coverage is another one. A burst of changes is told once, when it has been quiet for 150 ms; the changes of a run, before its task ends.
    /// </summary>
    public event EventHandler? CoverageChanged
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <summary>Whether any run waits or is under way.</summary>
    public bool IsBusy => throw new NotImplementedException();

    public event EventHandler? BusyChanged
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <summary>
    /// How runs are scheduled now: as asked for last (see <see cref="RunProjectsAsync"/>), as the repository says, or as the user's options do.
    /// </summary>
    public RunSettings RunSettings => throw new NotImplementedException();

    /// <summary>Something to tell the user, outside any dialog.</summary>
    public event EventHandler<Notice>? NoticeRaised
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <summary>One line for the output pane, without its end.</summary>
    public event EventHandler<string>? OutputWritten
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <summary>
    /// Works in these roots from now on: searches them for test projects and watches their files. The same roots again do nothing. Other roots, while some
    /// are open (a project was added to the solution), keep the coverage and the runs; the projects known so far stay until the new search ends.
    /// </summary>
    public void Open(WorkspaceRoots roots) => throw new NotImplementedException();

    /// <summary>Nothing is open any more: cancels the runs and forgets the projects and the coverage.</summary>
    public void Close() => throw new NotImplementedException();

    /// <summary>
    /// The user's options, now and each time they change. Each folder has its own over them, from its <see cref="WorkspaceSettings.RelativePath"/>, which
    /// is read again when it is written. A <see cref="RootFolder.DotnetOnly"/> folder without that file has the settings of the solution's folder.
    /// </summary>
    public void Configure(EngineSettings settings) => throw new NotImplementedException();

    /// <summary>Ends when the test projects of what is open are known; at once when they are, or when nothing is open.</summary>
    /// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
    public Task WhenReadyAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

    /// <summary>Searches for the test projects again.</summary>
    public void Rediscover() => throw new NotImplementedException();

    /// <summary>
    /// Whether "Run Coverage" is offered on a file, a folder, a project or the solution. One look in a set in memory: false until the first search ends.
    /// </summary>
    public bool IsRunnable(string path) => throw new NotImplementedException();

    /// <summary>Runs every test project.</summary>
    /// <remarks>
    /// This and the other two ways to run have in common: they wait for the first search to end; what is already waiting or under way is not queued
    /// again; the notices about how it went are raised before the task ends; the task never fails for a run that does, or that is cancelled.
    /// </remarks>
    /// <param name="progress">Called on pool threads, one at a time.</param>
    /// <param name="cancellationToken">
    /// Stops what this call queued, killing the processes, and nothing that others did (see <see cref="CancelRuns"/>).
    /// </param>
    /// <returns>How each project ended; empty when there was nothing to run.</returns>
    public Task<IReadOnlyList<RunResult>> RunAllAsync(
        IProgress<RunProgress>? progress = null, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <summary>Runs the projects with these keys; one that is no longer there is left out. See <see cref="RunAllAsync"/>.</summary>
    /// <param name="mode">
    /// How to schedule the runs from now on, over the options and the repository, until either changes its own; null to leave it as it is.
    /// </param>
    public Task<IReadOnlyList<RunResult>> RunProjectsAsync(
        IReadOnlyCollection<string> projectKeys, RunMode? mode = null, IProgress<RunProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <summary>
    /// Runs what is at these paths of the Solution Explorer: the solution, projects, folders and files. Each project runs once, in whole when any of the
    /// paths asks for that. See <see cref="RunAllAsync"/>.
    /// </summary>
    public Task<IReadOnlyList<RunResult>> RunPathsAsync(
        IReadOnlyCollection<string> paths, IProgress<RunProgress>? progress = null, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <summary>Cancels every run, whoever asked for it: kills those under way and drops those that wait.</summary>
    public void CancelRuns() => throw new NotImplementedException();

    /// <summary>Forgets the coverage of every project.</summary>
    public void Clear() => throw new NotImplementedException();

    /// <summary>As <see cref="Close"/>, for good. No event is raised after it.</summary>
    public void Dispose() => throw new NotImplementedException();
}

/// <summary>What the engine is made of. Tests replace parts of it.</summary>
internal sealed record EngineServices
{
    public IClock Clock { get; init; } = SystemClock.Instance;

    public Func<IFileReader> MakeReader { get; init; } = () => new DiskReader();

    public IDiscovery Discovery { get; init; } = new Discovery();

    public IReadOnlyList<IAdapter> Adapters { get; init; } = AdapterRegistry.ForDiscovery;

    public IReportLoader Reports { get; init; } = new ReportLoader();

    public Func<Machine> Machine { get; init; } = Runner.Machine.Read;

    public Func<Action<string>, IFileEvents> MakeFileEvents { get; init; } = log => new FileEvents(log);

    public Func<ProjectRunnerServices, IProjectRunner> MakeProjectRunner { get; init; } = services => new ProjectRunner(services);

    public Func<IProcessRunner> MakeProcessRunner { get; init; } = () => new ProcessRunner();
}
