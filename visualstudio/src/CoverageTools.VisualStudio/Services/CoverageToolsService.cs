using System.ComponentModel.Composition;
using CoverageTools.Core;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Logic.Workspace;
using CoverageTools.VisualStudio.Options;
using CoverageTools.VisualStudio.Output;
using CoverageTools.VisualStudio.Workspace;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.TaskStatusCenter;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Services;

/// <summary>
/// The <see cref="ICoverageToolsService"/>: a <see cref="CoverageEngine"/> and what of Visual Studio surrounds it. MEF makes it, which does nothing; the
/// package starts it.
/// </summary>
[Export(typeof(ICoverageToolsService))]
[Export]
internal sealed class CoverageToolsService : ICoverageToolsService, IDisposable
{
    private readonly JoinableTaskFactory _mainThread;
    private readonly Lazy<IProjectPicker> _picker;
    private readonly StateStore _state;
    private volatile OutputPane? _output;
    private volatile PackageWindows? _windows;
    private volatile Started? _started;
    private volatile bool _isDisposed;

    [ImportingConstructor]
    public CoverageToolsService(JoinableTaskContext joinableTaskContext, Lazy<IProjectPicker> picker)
    {
        // Not the factory of the package, which waits for its tasks when Visual Studio closes: a run is left behind.
        _mainThread = joinableTaskContext.Factory;
        _picker = picker;
        _state = new StateStore(_mainThread, this, WriteLine);
        Tasks = new LooseTasks(_mainThread, WriteLine);
    }

    public CoverageSnapshot Coverage => _state.Current.Coverage;

    public DiscoveryStatus Discovery => _state.Current.Discovery;

    public IReadOnlyList<NamedFolder> Folders => _state.Current.Folders;

    public bool IsRunning => _state.Current.IsRunning;

    public IReadOnlyList<Notice> Notices => _state.Current.Notices;

    public bool AreMarksShown => _state.Current.AreMarksShown;

    public bool AreBackgroundsShown => _state.Current.AreBackgroundsShown;

    public event EventHandler<StateChangedEventArgs>? Changed
    {
        add => _state.Changed += value;
        remove => _state.Changed -= value;
    }

    /// <summary>What the package keeps in the state of the solution, which it may have read before there was a service. Set before the start.</summary>
    public PickedProjects Picked { get; set; } = new();

    /// <summary>For what the package starts and does not wait for.</summary>
    public LooseTasks Tasks { get; }

    /// <summary>The solution file, or the folder, that is open; null for nothing.</summary>
    public string? Place => _started?.Core.Place;

    /// <summary>
    /// Makes the engine and connects it to the solution, the options, the output pane and the task status center. Called once, by the package. What fails is
    /// told to the user, and leaves the service without what depends on it.
    /// </summary>
    /// <exception cref="OperationCanceledException">Visual Studio is closing.</exception>
    public async Task StartAsync(AsyncPackage package, CancellationToken cancellationToken)
    {
        await TaskScheduler.Default;
        var output = new OutputPane(package, _mainThread);
        _output = output;
        var windows = new PackageWindows(package, _mainThread, output);
        _windows = windows;
        try
        {
            await ConnectAsync(package, windows, cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Fail("Could not start Coverage Tools", error);
        }
        finally
        {
            // Visual Studio may have closed in the middle of it.
            if (_isDisposed) Release();
        }
    }

    public bool IsRunnable(string path) => _started?.Core.IsRunnable(path) ?? false;

    public Task RunAllAsync() => _started is { Core: var core } ? core.RunAllAsync() : Task.CompletedTask;

    public Task ChooseProjectsAsync() => _started is { Core: var core } ? core.ChooseProjectsAsync() : Task.CompletedTask;

    public Task RunPathsAsync(IReadOnlyCollection<string> paths) => _started is { Core: var core } ? core.RunPathsAsync(paths) : Task.CompletedTask;

    public void Stop() => _started?.Core.Stop();

    public void Clear() => _started?.Core.Clear();

    public Task ShowWindowAsync() => ShowAsync("Could not open the coverage window", windows => windows.ShowCoverageAsync());

    public Task ShowOutputAsync() => ShowAsync("Could not open the output", windows => windows.ShowOutputAsync());

    public void Log(string line) => WriteLine(line);

    public Task OpenFileAsync(string path, int? line) => ShowAsync("Could not open the file", windows => windows.OpenFileAsync(path, line));

    public void Dismiss(Notice notice) => _state.Dismiss(notice);

    public void ToggleMarks()
    {
        if (_started is not { Options: var options }) return;
        Tasks.Start("Could not keep in the options whether coverage is shown", async () =>
        {
            await _mainThread.SwitchToMainThreadAsync();
            options.ShowMarks = !options.ShowMarks;
            options.SaveSettingsToStorage();
        });
    }

    /// <summary>For the output pane; before there is one, for the log of Visual Studio. Any thread.</summary>
    public void WriteLine(string line)
    {
        if (_output is { } output) output.WriteLine(line);
        else OutputPane.LogWithoutPane(line);
    }

    /// <summary>Tells the user that something could not be done, with the details in the output.</summary>
    /// <param name="what">Such as <c>Could not open the file</c>.</param>
    public void Fail(string what, Exception error) => _state.Fail(what, error);

    /// <summary>Cancels the runs and lets go of everything, without waiting. By the package and by MEF.</summary>
    public void Dispose()
    {
        _isDisposed = true;
        _state.Close();
        Release();
    }

    private async Task ConnectAsync(AsyncPackage package, PackageWindows windows, CancellationToken cancellationToken)
    {
        var options = ReadOptions(package);
        var taskCenter = await package.GetServiceAsync(typeof(SVsTaskStatusCenterService)) as IVsTaskStatusCenterService;
        if (taskCenter is null) WriteLine("Visual Studio did not give IVsTaskStatusCenterService: the progress of the runs is not shown.");
        await _mainThread.SwitchToMainThreadAsync(cancellationToken);
        var preparation = new RunPreparation(package, _mainThread);
        await TaskScheduler.Default;

        var host = new ServiceHost(windows, options, new Preparation(preparation, preparation, WriteLine), taskCenter, WriteLine);
        var engine = new EngineAdapter(new CoverageEngine(new EngineOptions { C8Bin = PackageFiles.C8Bin }));
        var core = new ServiceCore(_mainThread, _state, engine, host, _picker, Picked, WriteLine);
        var roots = new SolutionRoots(package, _mainThread, core.Open, error => Fail("Could not look for tests in what is open", error), WriteLine);
        _started = new Started(core, options, roots);

        options.Applied += (_, _) => Apply(core, options);
        Apply(core, options);
        await roots.StartAsync(cancellationToken);
    }

    private void Release()
    {
        _started?.Roots.Dispose();
        _started?.Core.Dispose();
    }

    /// <summary>Takes the user somewhere; what prevents it is a notice.</summary>
    private async Task ShowAsync(string failure, Func<PackageWindows, Task> show)
    {
        if (_windows is not { } windows) return;
        try
        {
            await show(windows);
        }
        catch (OperationCanceledException) when (windows.Closing.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            Fail(failure, error);
        }
    }

    private OptionsPage ReadOptions(AsyncPackage package)
    {
        try
        {
            return (OptionsPage)package.GetDialogPage(typeof(OptionsPage));
        }
        catch (Exception error)
        {
            WriteLine($"Could not read the options, so they are the default ones: {error}");
            return new OptionsPage(_mainThread.Context, settings: null);
        }
    }

    private void Apply(ServiceCore core, OptionsPage options)
    {
        while (options.Problems.TryDequeue(out var problem)) WriteLine(problem);
        core.Configure(options.ToOptions());
    }

    /// <summary>What there is once the engine is made.</summary>
    private sealed record Started(ServiceCore Core, OptionsPage Options, SolutionRoots Roots);
}
