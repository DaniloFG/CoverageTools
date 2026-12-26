using CoverageTools.Core;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.Options;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>
/// What <see cref="ICoverageToolsService"/> does once the package is loaded: tells the engine what is open and how it is set, turns its news into the state,
/// and takes the runs from the click to the notices about them.
/// </summary>
/// <remarks>Any thread. The tasks never fail, and after <see cref="Dispose"/> nothing does anything.</remarks>
internal sealed class ServiceCore : IDisposable
{
    /// <summary>A build can also replace a file that was made ready to be measured: the tests pass, and none of what they ran is covered.</summary>
    private static readonly Notice BuildMeanwhile = new(
        NoticeSeverity.Warning,
        "A build began during this run, and both can write to the same files. If the run failed or its numbers look wrong, run coverage again.");

    private readonly JoinableTaskFactory _mainThread;
    private readonly StateStore _state;
    private readonly IEngine _engine;
    private readonly IHost _host;
    private readonly Lazy<IProjectPicker> _picker;
    private readonly PickedProjects _picked;
    private readonly Action<string> _log;

    private readonly object _lock = new();
    private CancellationTokenSource _stop = new();
    private WorkspaceRoots? _roots;
    private EngineSettings? _settings;

    /// <summary>The runs that were asked for and have not ended, those that the engine does not know yet included.</summary>
    private int _runs;
    private bool _isChoosing;
    private bool _isDisposed;

    /// <param name="log">Gets the lines for the output pane.</param>
    public ServiceCore(
        JoinableTaskFactory mainThread, StateStore state, IEngine engine, IHost host, Lazy<IProjectPicker> picker, PickedProjects picked, Action<string> log)
    {
        (_mainThread, _state, _engine, _host, _picker, _picked, _log) = (mainThread, state, engine, host, picker, picked, log);
        engine.DiscoveryChanged += OnDiscoveryChanged;
        engine.CoverageChanged += OnCoverageChanged;
        engine.BusyChanged += OnBusyChanged;
        engine.NoticeRaised += OnNoticeRaised;
        engine.OutputWritten += OnOutputWritten;
    }

    /// <summary>The solution file, or the folder, that is open; null for nothing.</summary>
    public string? Place
    {
        get
        {
            lock (_lock) return PlaceOf(_roots);
        }
    }

    /// <summary>What is open from now on; null for nothing.</summary>
    public void Open(WorkspaceRoots? roots)
    {
        bool isElsewhere;
        bool wasOpen;
        lock (_lock)
        {
            if (_isDisposed) return;
            isElsewhere = PlaceOf(roots) != PlaceOf(_roots);
            wasOpen = _roots is not null;
            _roots = roots;
        }
        if (isElsewhere && wasOpen)
        {
            // Visual Studio goes from one solution to the next in one step. The engine would take that for a solution with other projects, and keep the
            // coverage and the runs.
            _engine.Close();
            CancelRequests();
        }
        IReadOnlyList<NamedFolder> folders = roots is null ? [] : [.. roots.Folders.Select(folder => new NamedFolder(folder.Name, folder.Path))];
        _state.Update(state => state with { Folders = folders, Notices = isElsewhere ? [] : state.Notices });
        if (roots is not null) _engine.Open(roots);
    }

    /// <summary>The user's options, now and each time they change.</summary>
    public void Configure(ExtensionOptions options)
    {
        bool areOthers;
        lock (_lock)
        {
            if (_isDisposed) return;
            areOthers = options.Engine != _settings;
            _settings = options.Engine;
        }
        if (areOthers) _engine.Configure(options.Engine);
        _state.Update(state => state with { AreMarksShown = options.ShowMarks, AreBackgroundsShown = options.ShowMarks && options.ShowBackgrounds });
    }

    public bool IsRunnable(string path) => !IsDisposed && _engine.IsRunnable(path);

    public Task RunAllAsync() => RunAsync(_engine.RunAllAsync);

    public Task RunPathsAsync(IReadOnlyCollection<string> paths) =>
        RunAsync((progress, cancellationToken) => _engine.RunPathsAsync(paths, progress, cancellationToken));

    public async Task ChooseProjectsAsync()
    {
        CancellationToken stopped;
        lock (_lock)
        {
            // The picker lets messages through while it is open, and with them this command.
            if (_isDisposed || _isChoosing) return;
            _isChoosing = true;
            stopped = _stop.Token;
        }
        Func<IProgress<RunProgress>, CancellationToken, Task>? run;
        try
        {
            run = await ChooseAsync(stopped);
        }
        catch (OperationCanceledException) when (stopped.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error)
        {
            _state.Fail("Could not run coverage", error);
            return;
        }
        finally
        {
            lock (_lock) _isChoosing = false;
        }
        if (run is not null) await RunAsync(run);
    }

    public void Stop()
    {
        if (IsDisposed) return;
        // Before the others: after them, it would take along a run that was asked for meanwhile.
        _engine.CancelRuns();
        CancelRequests();
    }

    public void Clear()
    {
        if (!IsDisposed) _engine.Clear();
    }

    /// <summary>Cancels the runs and lets go of the engine, without waiting for either.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed) return;
            _isDisposed = true;
        }
        _engine.DiscoveryChanged -= OnDiscoveryChanged;
        _engine.CoverageChanged -= OnCoverageChanged;
        _engine.BusyChanged -= OnBusyChanged;
        _engine.NoticeRaised -= OnNoticeRaised;
        _engine.OutputWritten -= OnOutputWritten;
        Cancel(_stop);
        _engine.Dispose();
    }

    private bool IsDisposed
    {
        get
        {
            lock (_lock) return _isDisposed;
        }
    }

    /// <summary>What tells one solution or folder from another.</summary>
    private static string? PlaceOf(WorkspaceRoots? roots) => roots?.SolutionPath ?? roots?.Folders[0].Path;

    private async Task<Func<IProgress<RunProgress>, CancellationToken, Task>?> ChooseAsync(CancellationToken cancellationToken)
    {
        await _engine.WhenReadyAsync(cancellationToken);
        await _mainThread.SwitchToMainThreadAsync(cancellationToken);
        var projects = _engine.Discovery.Projects;
        if (projects.Count < 2) return _engine.RunAllAsync;

        var place = Place;
        var mode = _engine.RunSettings.Mode;
        var remembered = place is null ? [] : _picked.Of(place);
        if (_picker.Value.Choose(new ProjectPickerRequest(projects, _state.Current.Folders, remembered, mode)) is not { } choice) return null;

        if (place is not null && choice.ProjectKeys.Count < projects.Count) _picked.Remember(place, choice.ProjectKeys);
        // The mode in effect may be the repository's: only one that was changed is the user's own.
        RunMode? changed = choice.Mode == mode ? null : choice.Mode;
        if (changed is { } other) SaveRunMode(other);
        return (progress, token) => _engine.RunProjectsAsync(choice.ProjectKeys, changed, progress, token);
    }

    private void SaveRunMode(RunMode mode)
    {
        try
        {
            _host.SaveRunMode(mode);
        }
        catch (Exception error)
        {
            _log($"Could not keep the run mode in the options: {error}");
        }
    }

    private async Task RunAsync(Func<IProgress<RunProgress>, CancellationToken, Task> run)
    {
        CancellationToken stopped;
        string? place;
        lock (_lock)
        {
            if (_isDisposed) return;
            _runs++;
            (stopped, place) = (_stop.Token, PlaceOf(_roots));
        }
        _state.Update(state => state with { IsRunning = true, Notices = [] });
        await TaskScheduler.Default;
        try
        {
            await PrepareAndRunAsync(run, stopped);
        }
        catch (Exception error)
        {
            _state.Fail("Could not run coverage", error);
        }
        lock (_lock) _runs--;
        UpdateRunning();
        // Also when it was stopped. Where another solution is open by now, the notices are on their way out.
        if (_state.Current.Notices.Count > 0 && Place == place) await RevealWindowAsync();
    }

    private async Task PrepareAndRunAsync(Func<IProgress<RunProgress>, CancellationToken, Task> run, CancellationToken stopped)
    {
        using var display = _host.ShowRun();
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(stopped, display.Cancelled);
        try
        {
            await _host.PrepareAsync(display, cancelled.Token);
            var builds = _host.Builds;
            await run(display, cancelled.Token);
            // One that was stopped has no numbers, only what failed before.
            if (_host.Builds != builds && (!cancelled.IsCancellationRequested || _state.Current.Notices.Count > 0)) _state.Tell(BuildMeanwhile);
        }
        catch (OperationCanceledException) when (cancelled.IsCancellationRequested)
        {
            // By the user, or by the end of Visual Studio: nothing to tell.
        }
    }

    private async Task RevealWindowAsync()
    {
        if (IsDisposed) return;
        try
        {
            await _host.RevealWindowAsync();
        }
        catch (OperationCanceledException) when (IsDisposed)
        {
        }
        catch (Exception error)
        {
            _log($"Could not show the coverage window: {error}");
        }
    }

    /// <summary>Cancels what was asked for here so far, the runs that the engine does not know yet included.</summary>
    private void CancelRequests()
    {
        CancellationTokenSource stop;
        lock (_lock)
        {
            if (_isDisposed) return;
            (stop, _stop) = (_stop, new CancellationTokenSource());
        }
        Cancel(stop);
    }

    private void Cancel(CancellationTokenSource source)
    {
        try
        {
            source.Cancel();
        }
        catch (AggregateException error)
        {
            _log($"Cancelling the runs failed: {error}");
        }
    }

    private void OnDiscoveryChanged(object? sender, EventArgs e) => _state.Update(state => state with { Discovery = _engine.Discovery });

    private void OnCoverageChanged(object? sender, EventArgs e) => _state.Update(state => state with { Coverage = _engine.Coverage });

    private void OnBusyChanged(object? sender, EventArgs e) => UpdateRunning();

    private void OnNoticeRaised(object? sender, Notice notice) => _state.Tell(notice);

    private void OnOutputWritten(object? sender, string line) => _log(line);

    private void UpdateRunning() => _state.Update(state =>
    {
        lock (_lock) return state with { IsRunning = _runs > 0 || (!_isDisposed && _engine.IsBusy) };
    });
}
