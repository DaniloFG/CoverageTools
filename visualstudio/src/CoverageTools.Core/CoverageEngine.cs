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
    private const string NoProjects = "No test projects found in this workspace.";
    private const string NoTests = "No tests to run here.";
    private const string WaitingForOthers = "Waiting for the run in progress…";

    private readonly EngineOptions _options;
    private readonly EngineServices _services;

    /// <summary>What is told, in the order it happened.</summary>
    private readonly SerialQueue _events = new();

    private readonly RunQueue _queue;

    private readonly object _lock = new();
    private EngineSettings _user = EngineSettings.Default;
    private CoverageEngineSession? _session;

    /// <summary>Cancels the runs asked for since the last time that was done.</summary>
    private CancellationTokenSource _runs = new();

    /// <summary>How many calls have runs about which not all was told yet.</summary>
    private int _busy;

    private volatile bool _isDisposed;

    public CoverageEngine(EngineOptions options)
        : this(options, new EngineServices())
    {
    }

    internal CoverageEngine(EngineOptions options, EngineServices services)
    {
        _options = options;
        _services = services;
        _queue = new RunQueue(new ParallelGovernor(() => RunSettings, services.Machine, Log));
    }

    /// <summary>What is open; null when nothing is.</summary>
    public WorkspaceRoots? Roots => Session?.Roots;

    /// <summary>How far the search for test projects is, and what it found.</summary>
    public DiscoveryStatus Discovery => Session?.Discovery ?? DiscoveryStatus.None;

    public event EventHandler? DiscoveryChanged;

    /// <summary>The accumulated coverage.</summary>
    public CoverageSnapshot Coverage => Session?.Coverage ?? CoverageSnapshot.Empty;

    /// <summary>
    /// The coverage is another one. A burst of changes is told once, when it has been quiet for 150 ms; the changes of a run, before its task ends.
    /// </summary>
    public event EventHandler? CoverageChanged;

    /// <summary>Whether any run waits or is under way, or there is still something to tell about it.</summary>
    public bool IsBusy
    {
        get
        {
            lock (_lock) return _busy > 0;
        }
    }

    /// <summary>Raised before anything else about the runs, and once all about the last of them was told, before its task ends.</summary>
    public event EventHandler? BusyChanged;

    /// <summary>
    /// How runs are scheduled now: as asked for last (see <see cref="RunProjectsAsync"/>), as the repository says, or as the user's options do.
    /// </summary>
    public RunSettings RunSettings
    {
        get
        {
            lock (_lock) return _session?.RunSettings ?? _user.Run;
        }
    }

    private CoverageEngineSession? Session
    {
        get
        {
            lock (_lock) return _session;
        }
    }

    /// <summary>Something to tell the user, outside any dialog.</summary>
    public event EventHandler<Notice>? NoticeRaised;

    /// <summary>One line for the output pane, without its end.</summary>
    public event EventHandler<string>? OutputWritten;

    /// <summary>
    /// Works in these roots from now on: searches them for test projects and watches their files. The same roots again do nothing. Other roots, while some
    /// are open (a project was added to the solution), keep the coverage and the runs; the projects known so far stay until the new search ends.
    /// </summary>
    public void Open(WorkspaceRoots roots)
    {
        lock (_lock)
        {
            if (_isDisposed) return;
            if (_session is not null)
            {
                _session.Open(roots);
                return;
            }
            var events = new CoverageEngineSessionEvents(Log, TellDiscoveryChanged, TellCoverageChanged);
            _session = new CoverageEngineSession(_options, _services, roots, _user, events);
            // Under the lock, so that things are told in the order they happen: to tell is only to add to a queue.
            TellDiscoveryChanged();
            _session.Start();
        }
    }

    /// <summary>Nothing is open any more: cancels the runs and forgets the projects and the coverage.</summary>
    public void Close()
    {
        lock (_lock)
        {
            if (_session is not { } session) return;
            var hadCoverage = session.Coverage.Version > 0;
            _session = null;
            session.Close();
            CancelRuns();
            TellDiscoveryChanged();
            if (hadCoverage) TellCoverageChanged();
        }
    }

    /// <summary>
    /// The user's options, now and each time they change. Each folder has its own over them, from its <see cref="WorkspaceSettings.RelativePath"/>, which
    /// is read again when it is written. A <see cref="RootFolder.DotnetOnly"/> folder without that file has the settings of the solution's folder.
    /// </summary>
    public void Configure(EngineSettings settings)
    {
        lock (_lock)
        {
            _user = settings;
            _session?.Configure(settings);
        }
    }

    /// <summary>Ends when the test projects of what is open are known; at once when they are, or when nothing is open.</summary>
    /// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
    public async Task WhenReadyAsync(CancellationToken cancellationToken = default)
    {
        // Another one may have been opened meanwhile.
        while (Session is { Ready: { IsCompleted: false } ready }) await WaitAsync(ready, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Searches for the test projects again.</summary>
    public void Rediscover() => Session?.Rediscover();

    /// <summary>
    /// Whether "Run Coverage" is offered on a file, a folder, a project or the solution. One look in a set in memory: false until the first search ends.
    /// </summary>
    public bool IsRunnable(string path) => Discovery.RunnablePaths.Contains(path);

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
        RunAsync(session => session.Discovery.Projects.Select(InFull), NoProjects, progress, cancellationToken);

    /// <summary>Runs the projects with these keys; one that is no longer there is left out. See <see cref="RunAllAsync"/>.</summary>
    /// <param name="mode">
    /// How to schedule the runs from now on, over the options and the repository, until either changes its own; null to leave it as it is.
    /// </param>
    public Task<IReadOnlyList<RunResult>> RunProjectsAsync(
        IReadOnlyCollection<string> projectKeys, RunMode? mode = null, IProgress<RunProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (mode is { } asked) Session?.Ask(asked);
        if (projectKeys.Count == 0) return Task.FromResult<IReadOnlyList<RunResult>>([]);
        var keys = new HashSet<string>(projectKeys, StringComparer.Ordinal);
        return RunAsync(
            session => session.Discovery.Projects.Where(project => keys.Contains(project.Key)).Select(InFull), NoTests, progress, cancellationToken);
    }

    /// <summary>
    /// Runs what is at these paths of the Solution Explorer: the solution, projects, folders and files. Each project runs once, in whole when any of the
    /// paths asks for that. A path that is not absolute is left out. See <see cref="RunAllAsync"/>.
    /// </summary>
    public Task<IReadOnlyList<RunResult>> RunPathsAsync(
        IReadOnlyCollection<string> paths, IProgress<RunProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var places = paths.ToArray();
        return RunAsync(session => session.ItemsAt(places), NoTests, progress, cancellationToken);
    }

    /// <summary>Cancels every run, whoever asked for it: kills those under way and drops those that wait.</summary>
    public void CancelRuns()
    {
        CancellationTokenSource runs;
        lock (_lock) (runs, _runs) = (_runs, new CancellationTokenSource());
        // Not here, as it kills processes.
        _ = Task.Run(() => runs.Cancel());
    }

    /// <summary>Forgets the coverage of every project.</summary>
    public void Clear() => Session?.ClearCoverage();

    /// <summary>As <see cref="Close"/>, for good. No event is raised after it, but one that is being raised may still reach a handler.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _isDisposed = true;
            Close();
        }
    }

    private static RunItem InFull(Project project) => new(project, RunTarget.Full);

    /// <summary>Waits for something that never fails.</summary>
    private static async Task WaitAsync(Task task, CancellationToken cancellationToken)
    {
        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (cancellationToken.Register(() => cancelled.TrySetCanceled(cancellationToken)))
            await (await Task.WhenAny(task, cancelled.Task).ConfigureAwait(false)).ConfigureAwait(false);
    }

    /// <param name="nothing">What to tell when there is nothing to run.</param>
    private Task<IReadOnlyList<RunResult>> RunAsync(
        Func<CoverageEngineSession, IEnumerable<RunItem>> choose, string nothing, IProgress<RunProgress>? progress, CancellationToken cancellationToken)
    {
        CoverageEngineSession? session;
        CancellationToken all;
        lock (_lock) (session, all) = (_session, _runs.Token);
        return Task.Run(async () =>
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, all);
            var results = await RunAsync(session, choose, nothing, progress, cancellation.Token).ConfigureAwait(false);
            // What there is to tell about the runs is told before their task ends.
            await _events.FlushAsync().ConfigureAwait(false);
            return results;
        });
    }

    private async Task<IReadOnlyList<RunResult>> RunAsync(
        CoverageEngineSession? session, Func<CoverageEngineSession, IEnumerable<RunItem>> choose, string nothing, IProgress<RunProgress>? progress,
        CancellationToken cancellationToken)
    {
        RunItem[] asked = [];
        if (session is not null)
        {
            try
            {
                await WaitAsync(session.Ready, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return [];
            }
            if (session.IsClosed) return [];
            asked = choose(session).ToArray();
        }
        if (session is null || asked.Length == 0)
        {
            Tell(new Notice(NoticeSeverity.Information, nothing));
            return [];
        }
        var items = session.InFlight.Claim(asked);
        if (items.Count == 0) return []; // All of it waits or runs already.

        lock (_lock)
        {
            if (_busy++ == 0) _events.Post(() => Raise(BusyChanged));
        }
        try
        {
            var results = await RunAsync(session, items, progress, cancellationToken).ConfigureAwait(false);
            session.PublishCoverage();
            if (session.IsClosed) return results;
            foreach (var result in results)
                if (Batch.FailureDetails(result.Item.Project.Name, result.Outcome) is { } details) Log(details);
            foreach (var notice in Batch.Notices(results)) Tell(notice);
            return results;
        }
        finally
        {
            // When its turn comes: whoever is told of the coverage or of a failure still finds the engine busy.
            _events.Post(() =>
            {
                bool isOver;
                lock (_lock) isOver = --_busy == 0;
                if (isOver) Raise(BusyChanged);
            });
        }
    }

    private Task<IReadOnlyList<RunResult>> RunAsync(
        CoverageEngineSession session, IReadOnlyList<RunItem> items, IProgress<RunProgress>? progress, CancellationToken cancellationToken)
    {
        var text = new ProgressText(items.Count);
        var finished = 0;
        if (_queue.IsBusy) Report(WaitingForOthers);
        return Batch.RunAsync(items, _queue, (item, token) => RunAsync(session, item, token), new BatchCallbacks
        {
            Started = item => Report(text.Start(item.Project.Name)),
            Ended = item =>
            {
                finished++;
                Report(text.End(item.Project.Name));
            },
            Settled = session.InFlight.Release,
        }, cancellationToken);

        void Report(string? message)
        {
            if (message is null) return;
            try
            {
                progress?.Report(new RunProgress(message, finished, items.Count));
            }
            catch (Exception error)
            {
                Log($"Could not show how far the runs are: {error}");
            }
        }
    }

    /// <summary>With the settings and the roots of when it starts.</summary>
    private Task<RunOutcome> RunAsync(CoverageEngineSession session, RunItem item, CancellationToken cancellationToken)
    {
        var settings = session.SettingsOf(item.Project.WorkspaceFolder ?? item.Project.Directory);
        var roots = session.Roots.Folders.Select(folder => folder.Path).ToArray();
        return Batch.LoggedRunAsync(
            item, Log, output => session.Runner.RunAsync(item, new RunContext(settings, roots, output), cancellationToken),
            tagged: session.RunSettings.Mode == RunMode.Parallel, cancellationToken);
    }

    private void TellDiscoveryChanged() => _events.Post(() => Raise(DiscoveryChanged));

    private void TellCoverageChanged() => _events.Post(() => Raise(CoverageChanged));

    private void Tell(Notice notice) => _events.Post(() => Raise(NoticeRaised, handler => ((EventHandler<Notice>)handler)(this, notice)));

    private void Log(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            var written = line.TrimEnd('\r');
            _events.Post(() => Raise(OutputWritten, handler => ((EventHandler<string>)handler)(this, written)));
        }
    }

    private void Raise(EventHandler? handlers) => Raise(handlers, handler => ((EventHandler)handler)(this, EventArgs.Empty));

    private void Raise(Delegate? handlers, Action<Delegate> call)
    {
        foreach (var handler in handlers?.GetInvocationList() ?? [])
        {
            if (_isDisposed) return;
            try
            {
                call(handler);
            }
            catch (Exception error)
            {
                // The output cannot tell why it fails itself.
                if (handler is not EventHandler<string>) Log($"An event handler failed: {error}");
            }
        }
    }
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
