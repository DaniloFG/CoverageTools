using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.Core.Tests.Logic.Services;

/// <summary>What the fakes of one test were asked, in one order.</summary>
internal sealed class Journal
{
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_lines) return _lines.ToArray();
        }
    }

    public void Add(string line)
    {
        lock (_lines) _lines.Add(line);
    }
}

/// <summary>An engine that does what the test says, and raises its events on the thread the test calls it from.</summary>
internal sealed class FakeEngine(Journal journal) : IEngine
{
    public event EventHandler? DiscoveryChanged;

    public event EventHandler? CoverageChanged;

    public event EventHandler? BusyChanged;

    public event EventHandler<Notice>? NoticeRaised;

    public event EventHandler<string>? OutputWritten;

    public DiscoveryStatus Discovery { get; set; } = DiscoveryStatus.None;

    public CoverageSnapshot Coverage { get; private set; } = CoverageSnapshot.Empty;

    public bool IsBusy { get; private set; }

    public RunSettings RunSettings { get; set; } = RunSettings.Default;

    /// <summary>What <see cref="WhenReadyAsync"/> waits for.</summary>
    public Task Ready { get; set; } = Task.CompletedTask;

    /// <summary>What a run does.</summary>
    public Func<IProgress<RunProgress>, CancellationToken, Task> Run { get; set; } = (_, _) => Task.CompletedTask;

    public bool HasListeners =>
        DiscoveryChanged is not null || CoverageChanged is not null || BusyChanged is not null || NoticeRaised is not null || OutputWritten is not null;

    public void Find(params string[] projects)
    {
        Discovery = new DiscoveryStatus(DiscoveryPhase.Ready, projects.Select(Project).ToArray(), new PathSet(projects.Select(name => $"/w/{name}")));
        DiscoveryChanged?.Invoke(this, EventArgs.Empty);
    }

    public static Project Project(string name) =>
        new() { Key = $"project:/w/{name}", Name = name, Adapter = AdapterId.Vitest, Directory = $"/w/{name}", WorkspaceFolder = "/w" };

    public void Cover(CoverageSnapshot coverage)
    {
        Coverage = coverage;
        CoverageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Without telling it yet: the event may come later.</summary>
    public void SetBusy(bool isBusy) => IsBusy = isBusy;

    public void TellBusy() => BusyChanged?.Invoke(this, EventArgs.Empty);

    public void Raise(Notice notice) => NoticeRaised?.Invoke(this, notice);

    public void Write(string line) => OutputWritten?.Invoke(this, line);

    public void Open(WorkspaceRoots roots) => journal.Add($"Open {roots.SolutionPath ?? roots.Folders[0].Path}");

    public void Close() => journal.Add("Close");

    public void Configure(EngineSettings settings) => journal.Add($"Configure {settings.Run.Mode} {settings.Run.MaxParallel}");

    public Task WhenReadyAsync(CancellationToken cancellationToken) => Ready.WithCancellation(cancellationToken);

    public bool IsRunnable(string path) => Discovery.RunnablePaths.Contains(path);

    public Task RunAllAsync(IProgress<RunProgress> progress, CancellationToken cancellationToken) => Start("RunAll", progress, cancellationToken);

    public Task RunProjectsAsync(
        IReadOnlyCollection<string> projectKeys, RunMode? mode, IProgress<RunProgress> progress, CancellationToken cancellationToken) =>
        Start($"RunProjects {string.Join(" ", projectKeys)} {mode?.ToString() ?? "as it is"}", progress, cancellationToken);

    public Task RunPathsAsync(IReadOnlyCollection<string> paths, IProgress<RunProgress> progress, CancellationToken cancellationToken) =>
        Start($"RunPaths {string.Join(" ", paths)}", progress, cancellationToken);

    public void CancelRuns() => journal.Add("CancelRuns");

    public void Clear() => journal.Add("Clear");

    public void Dispose() => journal.Add("Dispose engine");

    private Task Start(string what, IProgress<RunProgress> progress, CancellationToken cancellationToken)
    {
        journal.Add(what);
        return Run(progress, cancellationToken);
    }
}

internal sealed class FakeHost(Journal journal) : IHost
{
    /// <summary>What comes before a run.</summary>
    public Func<IProgress<RunProgress>, CancellationToken, Task> Prepare { get; set; } = (_, _) => Task.CompletedTask;

    public Action<RunMode> SaveMode { get; set; } = _ => { };

    /// <summary>What brings the window in sight.</summary>
    public Func<Task> Reveal { get; set; } = () => Task.CompletedTask;

    public List<FakeRunDisplay> Displays { get; } = [];

    public int Builds { get; set; }

    public IRunDisplay ShowRun()
    {
        journal.Add("ShowRun");
        var display = new FakeRunDisplay(journal);
        lock (Displays) Displays.Add(display);
        return display;
    }

    public Task PrepareAsync(IProgress<RunProgress> progress, CancellationToken cancellationToken)
    {
        journal.Add("Prepare");
        return Prepare(progress, cancellationToken);
    }

    public void SaveRunMode(RunMode mode)
    {
        journal.Add($"SaveRunMode {mode}");
        SaveMode(mode);
    }

    public Task RevealWindowAsync()
    {
        journal.Add("RevealWindow");
        return Reveal();
    }
}

internal sealed class FakeRunDisplay(Journal journal) : IRunDisplay
{
    private readonly CancellationTokenSource _cancelled = new();

    public CancellationToken Cancelled => _cancelled.Token;

    /// <summary>The user cancels it where it is shown.</summary>
    public void Cancel() => _cancelled.Cancel();

    public void Report(RunProgress value) => journal.Add($"Progress {value.Text}");

    public void Dispose() => journal.Add("End of display");
}

/// <summary>A user in front of the picker.</summary>
internal sealed class FakePicker(Func<ProjectPickerRequest, ProjectChoice?> answer) : IProjectPicker
{
    public List<ProjectPickerRequest> Requests { get; } = [];

    public ProjectChoice? Choose(ProjectPickerRequest request)
    {
        Requests.Add(request);
        return answer(request);
    }
}
