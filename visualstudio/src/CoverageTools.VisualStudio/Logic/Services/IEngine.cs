using CoverageTools.Core;
using CoverageTools.Core.Runner;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>What the service uses of the <see cref="CoverageEngine"/>, whose comments hold here too. Tests have their own.</summary>
internal interface IEngine : IDisposable
{
    DiscoveryStatus Discovery { get; }

    event EventHandler? DiscoveryChanged;

    CoverageSnapshot Coverage { get; }

    event EventHandler? CoverageChanged;

    bool IsBusy { get; }

    event EventHandler? BusyChanged;

    RunSettings RunSettings { get; }

    event EventHandler<Notice>? NoticeRaised;

    event EventHandler<string>? OutputWritten;

    void Open(WorkspaceRoots roots);

    void Close();

    void Configure(EngineSettings settings);

    Task WhenReadyAsync(CancellationToken cancellationToken);

    bool IsRunnable(string path);

    Task RunAllAsync(IProgress<RunProgress> progress, CancellationToken cancellationToken);

    Task RunProjectsAsync(IReadOnlyCollection<string> projectKeys, RunMode? mode, IProgress<RunProgress> progress, CancellationToken cancellationToken);

    Task RunPathsAsync(IReadOnlyCollection<string> paths, IProgress<RunProgress> progress, CancellationToken cancellationToken);

    void CancelRuns();

    void Clear();
}

internal sealed class EngineAdapter(CoverageEngine engine) : IEngine
{
    public DiscoveryStatus Discovery => engine.Discovery;

    public event EventHandler? DiscoveryChanged
    {
        add => engine.DiscoveryChanged += value;
        remove => engine.DiscoveryChanged -= value;
    }

    public CoverageSnapshot Coverage => engine.Coverage;

    public event EventHandler? CoverageChanged
    {
        add => engine.CoverageChanged += value;
        remove => engine.CoverageChanged -= value;
    }

    public bool IsBusy => engine.IsBusy;

    public event EventHandler? BusyChanged
    {
        add => engine.BusyChanged += value;
        remove => engine.BusyChanged -= value;
    }

    public RunSettings RunSettings => engine.RunSettings;

    public event EventHandler<Notice>? NoticeRaised
    {
        add => engine.NoticeRaised += value;
        remove => engine.NoticeRaised -= value;
    }

    public event EventHandler<string>? OutputWritten
    {
        add => engine.OutputWritten += value;
        remove => engine.OutputWritten -= value;
    }

    public void Open(WorkspaceRoots roots) => engine.Open(roots);

    public void Close() => engine.Close();

    public void Configure(EngineSettings settings) => engine.Configure(settings);

    public Task WhenReadyAsync(CancellationToken cancellationToken) => engine.WhenReadyAsync(cancellationToken);

    public bool IsRunnable(string path) => engine.IsRunnable(path);

    public Task RunAllAsync(IProgress<RunProgress> progress, CancellationToken cancellationToken) => engine.RunAllAsync(progress, cancellationToken);

    public Task RunProjectsAsync(
        IReadOnlyCollection<string> projectKeys, RunMode? mode, IProgress<RunProgress> progress, CancellationToken cancellationToken) =>
        engine.RunProjectsAsync(projectKeys, mode, progress, cancellationToken);

    public Task RunPathsAsync(IReadOnlyCollection<string> paths, IProgress<RunProgress> progress, CancellationToken cancellationToken) =>
        engine.RunPathsAsync(paths, progress, cancellationToken);

    public void CancelRuns() => engine.CancelRuns();

    public void Clear() => engine.Clear();

    public void Dispose() => engine.Dispose();
}
