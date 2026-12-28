using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.Core.Tests.Support;

/// <summary>The service the window and the editor use, without an engine: tests set its state, and see what was asked of it.</summary>
public sealed class FakeCoverageToolsService : ICoverageToolsService
{
    private readonly List<string> _calls = [];

    public event EventHandler<StateChangedEventArgs>? Changed;

    public CoverageSnapshot Coverage { get; set; } = CoverageSnapshot.Empty;

    public DiscoveryStatus Discovery { get; set; } = DiscoveryStatus.None;

    public IReadOnlyList<NamedFolder> Folders { get; set; } = [];

    public bool IsRunning { get; set; }

    public IReadOnlyList<Notice> Notices { get; set; } = [];

    public bool AreMarksShown { get; set; } = true;

    public bool AreBackgroundsShown { get; set; }

    /// <summary>What was asked for, in order: the name of the member and its arguments, such as <c>OpenFile /w/a.cs 12</c>.</summary>
    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_calls) return _calls.ToArray();
        }
    }

    /// <summary>Tells the listeners, on this thread, that these parts of the state are other ones.</summary>
    public void Raise(StateParts parts) => Changed?.Invoke(this, new StateChangedEventArgs(parts));

    public bool IsRunnable(string path) => Discovery.RunnablePaths.Contains(path);

    public Task RunAllAsync() => AskedAsync("RunAll");

    public Task ChooseProjectsAsync() => AskedAsync("ChooseProjects");

    public Task RunPathsAsync(IReadOnlyCollection<string> paths) => AskedAsync($"RunPaths {string.Join(" ", paths)}");

    public void Stop() => Asked("Stop");

    public void Clear() => Asked("Clear");

    public Task ShowWindowAsync() => AskedAsync("ShowWindow");

    public Task ShowOutputAsync() => AskedAsync("ShowOutput");

    public void Log(string line) => Asked($"Log {line}");

    public Task OpenFileAsync(string path, int? line) => AskedAsync($"OpenFile {path} {line}".TrimEnd());

    public void Dismiss(Notice notice) => Asked($"Dismiss {notice.Text}");

    public void ToggleMarks() => Asked("ToggleMarks");

    private void Asked(string call)
    {
        lock (_calls) _calls.Add(call);
    }

    private Task AskedAsync(string call)
    {
        Asked(call);
        return Task.CompletedTask;
    }
}
