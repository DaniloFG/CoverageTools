using System.Collections.Concurrent;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.Workspace;

namespace CoverageTools.Core.Tests.Logic.Workspace;

public sealed class RootsWatcherTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);
    private static readonly string Home = PathRules.Current.IsWindows ? @"C:\w" : "/w";

    private readonly ManualClock _clock = new();
    private readonly BlockingCollection<WorkspaceRoots?> _told = [];
    private readonly BlockingCollection<Exception> _failures = [];
    private readonly RootsWatcher _watcher;
    private Func<Task<SolutionReading>> _read = () => Task.FromResult(new SolutionReading());
    private int _readings;

    public RootsWatcherTests() => _watcher = new RootsWatcher(
        _clock,
        () =>
        {
            Interlocked.Increment(ref _readings);
            return _read();
        },
        _told.Add,
        _failures.Add);

    public void Dispose() => _watcher.Dispose();

    [Fact]
    public async Task Tells_at_the_start_what_is_open()
    {
        Open("A");

        await _watcher.StartAsync();

        Assert.Equal(Roots("A"), Assert.Single(_told));
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public async Task A_burst_is_one_change_when_it_has_been_quiet_for_a_while()
    {
        await _watcher.StartAsync();
        Assert.Empty(_told);

        for (var project = 0; project < 300; project++)
        {
            Open([.. Enumerable.Range(0, project + 1).Select(i => $"P{i}")]);
            _watcher.Signal();
            _clock.Advance(RootsWatcher.Quiet - TimeSpan.FromMilliseconds(1));
        }
        Assert.Equal(1, _readings);
        _clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(300, Told()!.DotnetProjects!.Count);
        Assert.Equal(2, _readings);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public async Task What_is_the_same_as_before_is_not_told_again()
    {
        Open("A");
        await _watcher.StartAsync();
        Assert.Equal(Roots("A"), Told());

        SignalAndWait();
        SignalAndWait();
        Open("A", "B");
        SignalAndWait();
        Assert.Equal(Roots("A", "B"), Told());

        _read = () => Task.FromResult(new SolutionReading());
        SignalAndWait();
        Assert.Null(Told());
        Assert.Equal(5, _readings);
    }

    [Fact]
    public async Task What_changes_during_a_reading_is_read_after_it()
    {
        var first = new TaskCompletionSource<SolutionReading>();
        _read = () => first.Task;
        var start = _watcher.StartAsync();

        _watcher.Signal();
        _watcher.Signal();
        _clock.Advance(RootsWatcher.Quiet);
        Assert.Equal(1, _readings);

        Open("B");
        first.SetResult(Reading("A"));
        await start.WaitAsync(Limit);
        Assert.Equal(Roots("A"), Told());

        _clock.Advance(RootsWatcher.Quiet);
        Assert.Equal(Roots("B"), Told());
        Assert.Equal(2, _readings);
    }

    [Fact]
    public async Task A_reading_that_fails_is_told_and_does_not_stop_the_next_one()
    {
        _read = () => throw new InvalidOperationException("no solution service");
        await _watcher.StartAsync();
        Assert.Equal("no solution service", Assert.Single(_failures).Message);

        Open("A");
        SignalAndWait();
        Assert.Equal(Roots("A"), Told());
    }

    [Fact]
    public async Task Nothing_is_told_or_waited_for_once_it_is_disposed()
    {
        var reading = new TaskCompletionSource<SolutionReading>();
        _read = () => reading.Task;
        var start = _watcher.StartAsync();
        _watcher.Signal();

        _watcher.Dispose();
        reading.SetResult(Reading("A"));
        await start.WaitAsync(Limit);
        _watcher.Signal();

        Assert.Empty(_told);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public async Task A_change_that_waits_is_dropped_when_it_is_disposed()
    {
        await _watcher.StartAsync();
        _watcher.Signal();

        _watcher.Dispose();

        Assert.Equal(0, _clock.Waiting);
    }

    private void Open(params string[] projects) => _read = () => Task.FromResult(Reading(projects));

    private void SignalAndWait()
    {
        var before = Volatile.Read(ref _readings);
        _watcher.Signal();
        // A signal that comes before the last reading has ended starts to count when it does.
        Assert.True(SpinWait.SpinUntil(
            () =>
            {
                _clock.Advance(RootsWatcher.Quiet);
                return Volatile.Read(ref _readings) > before;
            },
            Limit));
    }

    private WorkspaceRoots? Told()
    {
        Assert.True(_told.TryTake(out var roots, Limit), "Nothing was told.");
        return roots;
    }

    private static SolutionReading Reading(params string[] projects) => new()
    {
        IsOpen = true, IsLoaded = true, Directory = Home, File = Path.Combine(Home, "App.sln"),
        Projects = [.. Files(projects).Select(file => new ProjectReading(ProjectState.Loaded, file))],
    };

    private static WorkspaceRoots Roots(params string[] projects) => WorkspaceRoots.ForSolution(Path.Combine(Home, "App.sln"), Files(projects));

    private static IEnumerable<string> Files(string[] projects) => projects.Select(project => Path.Combine(Home, project, project + ".csproj"));
}
