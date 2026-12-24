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
        lock (_lock)
        {
            if (_isDisposed) return;
            isElsewhere = PlaceOf(roots) != PlaceOf(_roots);
            _roots = roots;
        }
        IReadOnlyList<NamedFolder> folders = roots is null ? [] : [.. roots.Folders.Select(folder => new NamedFolder(folder.Name, folder.Path))];
        _state.Update(state => state with { Folders = folders, Notices = isElsewhere ? [] : state.Notices });
        if (roots is null) _engine.Close();
        else _engine.Open(roots);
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
            Fail("Could not run coverage", error);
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
        CancellationTokenSource stop;
        lock (_lock)
        {
            if (_isDisposed) return;
            (stop, _stop) = (_stop, new CancellationTokenSource());
        }
        Cancel(stop);
    }

    public void Clear()
    {
        if (!IsDisposed) _engine.Clear();
    }

    public void Dismiss(Notice notice) => _state.Update(state => state with { Notices = state.Notices.Without(notice) });

    /// <summary>Tells the user that something could not be done, with the details in the output.</summary>
    /// <param name="what">Such as <c>Could not run coverage</c>.</param>
    public void Fail(string what, Exception error)
    {
        _log($"{what}: {error}");
        Tell(new Notice(NoticeSeverity.Error, $"{what}: {error.Message}", ShowOutput: true));
    }

    public void Tell(Notice notice)
    {
        if (!IsDisposed) _state.Update(state => state with { Notices = state.Notices.With(notice) });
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
        lock (_lock)
        {
            if (_isDisposed) return;
            _runs++;
            stopped = _stop.Token;
        }
        _state.Update(state => state with { IsRunning = true, Notices = [] });
        await TaskScheduler.Default;
        try
        {
            await PrepareAndRunAsync(run, stopped);
        }
        catch (Exception error)
        {
            Fail("Could not run coverage", error);
        }
        lock (_lock) _runs--;
        UpdateRunning();
        if (_state.Current.Notices.Count > 0) await RevealWindowAsync(stopped);
    }

    private async Task PrepareAndRunAsync(Func<IProgress<RunProgress>, CancellationToken, Task> run, CancellationToken stopped)
    {
        using var display = _host.ShowRun();
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(stopped, display.Cancelled);
        try
        {
            await _host.PrepareAsync(display, cancelled.Token);
            await run(display, cancelled.Token);
        }
        catch (OperationCanceledException) when (cancelled.IsCancellationRequested)
        {
            // By the user, or by the end of Visual Studio: nothing to tell.
        }
    }

    private async Task RevealWindowAsync(CancellationToken cancellationToken)
    {
        if (IsDisposed) return;
        try
        {
            await _host.RevealWindowAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            _log($"Could not show the coverage window: {error}");
        }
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

    private void OnNoticeRaised(object? sender, Notice notice) => Tell(notice);

    private void OnOutputWritten(object? sender, string line) => _log(line);

    private void UpdateRunning() => _state.Update(state =>
    {
        lock (_lock) return state with { IsRunning = _runs > 0 || (!_isDisposed && _engine.IsBusy) };
    });
}
