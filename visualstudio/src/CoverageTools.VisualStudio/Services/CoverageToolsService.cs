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
    private volatile Started? _started;
    private volatile OutputPane? _output;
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

    /// <summary>For what the package starts and does not wait for.</summary>
    public LooseTasks Tasks { get; }

    /// <summary>The solution file, or the folder, that is open; null for nothing.</summary>
    public string? Place => _started?.Core.Place;

    /// <summary>
    /// Makes the engine and connects it to the solution, the options, the output pane and the task status center. Called once, by the package. What fails is
    /// told to the user, and leaves the service without what depends on it.
    /// </summary>
    /// <param name="picked">What was picked last time; the package keeps it in the state of the solution.</param>
    /// <exception cref="OperationCanceledException">Visual Studio is closing.</exception>
    public async Task StartAsync(AsyncPackage package, PickedProjects picked, CancellationToken cancellationToken)
    {
        await TaskScheduler.Default;
        _output = new OutputPane(package, _mainThread);
        try
        {
            var options = ReadOptions(package);
            var taskCenter = await package.GetServiceAsync(typeof(SVsTaskStatusCenterService)) as IVsTaskStatusCenterService;
            if (taskCenter is null) WriteLine("Visual Studio did not give IVsTaskStatusCenterService: the progress of the runs is not shown.");
            await _mainThread.SwitchToMainThreadAsync(cancellationToken);
            var preparation = new RunPreparation(package, _mainThread);
            await TaskScheduler.Default;

            var host = new ServiceHost(package, _mainThread, options, new Preparation(preparation, preparation, WriteLine), taskCenter, WriteLine);
            var engine = new EngineAdapter(new CoverageEngine(new EngineOptions { C8Bin = PackageFiles.C8Bin }));
            var core = new ServiceCore(_mainThread, _state, engine, host, _picker, picked, WriteLine);
            var roots = new SolutionRoots(package, _mainThread, core.Open, error => core.Fail("Could not look for tests in what is open", error), WriteLine);
            _started = new Started(package, core, host, options, roots);

            options.Applied += (_, _) => Apply(core, options);
            Apply(core, options);
            await roots.StartAsync(cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            WriteLine($"Could not start: {error}");
            var notice = new Notice(NoticeSeverity.Error, $"Could not start Coverage Tools: {error.Message}", ShowOutput: true);
            _state.Update(state => state with { Notices = state.Notices.With(notice) });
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

    public Task ShowWindowAsync() => TryAsync("Could not open the coverage window", started => started.Host.ShowWindowAsync(started.Package.DisposalToken));

    public Task ShowOutputAsync() => TryAsync("Could not open the output", started => _output!.ShowAsync(started.Package.DisposalToken));

    public Task OpenFileAsync(string path, int? line) =>
        TryAsync("Could not open the file", started => started.Host.OpenFileAsync(path, line, started.Package.DisposalToken));

    public void Dismiss(Notice notice) => _state.Update(state => state with { Notices = state.Notices.Without(notice) });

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

    /// <summary>Cancels the runs and lets go of everything, without waiting. By the package and by MEF.</summary>
    public void Dispose()
    {
        _isDisposed = true;
        _state.Close();
        Release();
    }

    private void Release()
    {
        _started?.Roots.Dispose();
        _started?.Core.Dispose();
    }

    /// <summary>Does what the user asked for; what prevents it is a notice.</summary>
    private async Task TryAsync(string failure, Func<Started, Task> action)
    {
        if (_started is not { } started) return;
        try
        {
            await action(started);
        }
        catch (OperationCanceledException)
        {
            // Visual Studio is closing.
        }
        catch (Exception error)
        {
            started.Core.Fail(failure, error);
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
            return new OptionsPage();
        }
    }

    private void Apply(ServiceCore core, OptionsPage options)
    {
        while (options.Problems.TryDequeue(out var problem)) WriteLine(problem);
        core.Configure(options.ToOptions());
    }

    private sealed record Started(AsyncPackage Package, ServiceCore Core, ServiceHost Host, OptionsPage Options, SolutionRoots Roots);
}
