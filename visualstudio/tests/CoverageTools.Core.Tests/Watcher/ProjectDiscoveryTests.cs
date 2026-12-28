using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

public sealed class ProjectDiscoveryTests : IDisposable
{
    private static readonly RootFolder Root = new("/w", "w");
    private static readonly Project Web = WatcherProject.At("/w/web") with { Name = "web", Adapter = AdapterId.Jest };
    private static readonly Project Tests = WatcherProject.At("/w/T") with { Name = "T", Adapter = AdapterId.DotnetVstest };

    private readonly ManualClock _clock = new();
    private readonly MemoryReader _files = new(PathRules.Posix, "/w");
    private readonly ConcurrentQueue<string> _asked = new();
    private readonly ConcurrentQueue<string> _log = new();
    private readonly ConcurrentQueue<DiscoveryState> _states = new();
    private readonly FakeDiscovery _finder = new() { Projects = [Tests, Web] };
    private readonly FakeFileEvents _events;
    private readonly ProjectDiscovery _discovery;
    private Action? _onAsked;
    private bool _isOpen = true;
    private int _readers;

    public ProjectDiscoveryTests()
    {
        _events = new FakeFileEvents(PathRules.Posix, path =>
        {
            _asked.Enqueue(path);
            _onAsked?.Invoke();
            return _files.KindOf(path);
        });
        _events.Watch([Root], new Dictionary<string, IReadOnlyList<string>> { [Root.Path] = Settings.Default.Exclude });
        _discovery = new ProjectDiscovery(Services());
        _readers = 0;
    }

    private int Discoveries => _log.Count(line => line.StartsWith("Discovery finished", StringComparison.Ordinal));

    public void Dispose() => _discovery.Dispose();

    [Fact]
    public async Task Nothing_is_known_before_the_first_search_which_waits_to_be_asked_for()
    {
        Assert.Null(_discovery.Current);
        await IdleAsync();
        Assert.Empty(_finder.Requests);

        await _discovery.DiscoverAsync();
        Assert.Equal([Tests, Web], _discovery.Current!.Projects);
        Assert.Equal([_discovery.Current], _states);
        Assert.Equal(["Discovery finished: 2 project(s)."], _log);
        Assert.Equal(1, _readers);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public async Task Events_in_a_directory_that_is_left_out_cost_nothing()
    {
        await StartAsync();
        string[] nothing = ["web/node_modules/x/a.test.js", ".git/refs/heads/main", "T/bin/Debug/a.cs", "T/obj/x.cs", "web/node_modules/package.json"];
        foreach (var path in nothing) Raise(FileEventKind.Created, path);
        foreach (var path in nothing) Raise(FileEventKind.Changed, path);
        await AssertNothingHappensAsync();
    }

    [Fact]
    public async Task A_save_outside_every_project_or_of_a_file_that_is_no_test_of_the_project_there_costs_nothing()
    {
        await StartAsync();
        foreach (var path in new[] { "scripts/build.js", "web/src/util.js", "web/tools/gen.py", "T/wwwroot/site.js", "README.md", "a.cs" })
            Raise(FileEventKind.Changed, path);
        await AssertNothingHappensAsync();
    }

    [Fact]
    public async Task A_test_file_that_is_saved_in_a_project_is_looked_at_again_without_a_search()
    {
        await StartAsync();
        Raise(FileEventKind.Created, "web/b.test.js");
        Raise(FileEventKind.Changed, "T/Helper.cs");
        await IdleAsync();
        Assert.Equal(["/w/web/b.test.js", "/w/T/Helper.cs"], _finder.Refreshed);
        Assert.Equal(2, _readers);
        Assert.Equal(1, Discoveries);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public async Task Files_that_make_projects_give_one_search_750_ms_after_the_last_of_them()
    {
        await StartAsync();
        Raise(FileEventKind.Changed, "web/package.json");
        Raise(FileEventKind.Changed, "T/T.csproj");
        await AdvanceAsync(700);
        Raise(FileEventKind.Created, "Directory.Build.props");
        await AdvanceAsync(700);
        Assert.Equal(1, Discoveries);
        await AdvanceAsync(50);
        Assert.Equal(2, Discoveries);
        await AdvanceAsync(5000);
        Assert.Equal(2, Discoveries);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public async Task A_search_that_is_asked_for_while_one_runs_gives_exactly_one_more()
    {
        await StartAsync();
        using var gate = new DiscoveryGate(_finder);
        for (var i = 0; i < 3; i++)
        {
            Raise(FileEventKind.Changed, "web/package.json");
            _clock.Advance(TimeSpan.FromMilliseconds(750));
            await gate.ReachedAsync();
        }
        gate.Open();
        await IdleAsync();
        await AdvanceAsync(5000);
        Assert.Equal(3, Discoveries);
    }

    [Fact]
    public async Task A_burst_of_more_files_than_are_looked_at_one_by_one_gives_one_search()
    {
        await StartAsync();
        using var isFirst = new ManualResetEventSlim();
        _finder.OnRefresh = (state, _, _) =>
        {
            isFirst.Wait(Limits.Long);
            return new DiscoveryRefresh(state, false);
        };
        for (var i = 0; i < 1000; i++) Raise(FileEventKind.Changed, $"T/F{i}.cs");
        isFirst.Set();
        await IdleAsync();
        await AdvanceAsync(5000);
        Assert.Equal(2, Discoveries);
        Assert.InRange(_readers, 1, 2);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public async Task Two_hundred_files_are_still_looked_at_one_by_one()
    {
        await StartAsync();
        using var isFirst = new ManualResetEventSlim();
        _finder.OnRefresh = (state, _, _) =>
        {
            isFirst.Wait(Limits.Long);
            return new DiscoveryRefresh(state, false);
        };
        Raise(FileEventKind.Changed, "T/First.cs");
        await Eventually.TrueAsync(() => _finder.Refreshed.Count == 1);
        for (var i = 0; i < 200; i++) Raise(FileEventKind.Changed, $"T/F{i}.cs");
        // The same ones again: they are looked at once.
        for (var i = 0; i < 200; i++) Raise(FileEventKind.Changed, $"T/F{i}.cs");
        isFirst.Set();
        await IdleAsync();
        Assert.Equal(["/w/T/First.cs", .. Enumerable.Range(0, 200).Select(i => $"/w/T/F{i}.cs")], _finder.Refreshed);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public async Task A_burst_before_the_first_search_ends_gives_no_second_one()
    {
        using var gate = new DiscoveryGate(_finder);
        var first = _discovery.DiscoverAsync();
        await gate.ReachedAsync();
        for (var i = 0; i < 1000; i++) Raise(FileEventKind.Changed, $"T/F{i}.cs");
        gate.Open();
        await first;
        await IdleAsync();
        await AdvanceAsync(5000);
        Assert.Equal(1, Discoveries);
    }

    [Fact]
    public async Task What_happens_during_the_first_search_is_looked_at_with_what_it_found()
    {
        using var gate = new DiscoveryGate(_finder);
        var first = _discovery.DiscoverAsync();
        await gate.ReachedAsync();
        // Which of them is a test is not known yet.
        Raise(FileEventKind.Changed, "T/A.cs");
        Raise(FileEventKind.Created, "web/a.js");
        Raise(FileEventKind.Created, "web/readme.md");
        _finder.OnRefresh = (state, _, _) =>
        {
            Assert.Same(_discovery.Current, state);
            return new DiscoveryRefresh(state, false);
        };
        Assert.Empty(_finder.Refreshed);
        gate.Open();
        await first;
        await IdleAsync();
        Assert.Equal(["/w/T/A.cs", "/w/web/a.js"], _finder.Refreshed);
        Assert.Equal(["Discovery finished: 2 project(s)."], _log);
    }

    [Fact]
    public async Task What_happened_before_a_search_starts_is_left_to_it()
    {
        await StartAsync();
        using var isFirst = new ManualResetEventSlim();
        _finder.OnRefresh = (state, _, _) =>
        {
            isFirst.Wait(Limits.Long);
            return new DiscoveryRefresh(state, false);
        };
        Raise(FileEventKind.Changed, "T/First.cs");
        await Eventually.TrueAsync(() => _finder.Refreshed.Count == 1);
        Raise(FileEventKind.Changed, "T/A.cs");
        var next = _discovery.DiscoverAsync();
        isFirst.Set();
        await next;
        // A search is due: this waits for it, too.
        Raise(FileEventKind.Changed, "T/T.csproj");
        Raise(FileEventKind.Changed, "T/B.cs");
        await IdleAsync();
        await AdvanceAsync(750);
        Assert.Equal(["/w/T/First.cs"], _finder.Refreshed);
        Assert.Equal(3, Discoveries);
    }

    [Theory]
    [InlineData(FileEventKind.Created, "moved", true)]
    [InlineData(FileEventKind.Deleted, "web/moved", true)]
    [InlineData(FileEventKind.Changed, "moved", false)] // A folder in which something changed.
    [InlineData(FileEventKind.Created, "src/Api.Tests", true)]
    [InlineData(FileEventKind.Created, "web/photo.webp", false)]
    [InlineData(FileEventKind.Created, "LICENSE", false)]
    [InlineData(FileEventKind.Created, "gone", false)] // No longer there when the disk is asked.
    [InlineData(FileEventKind.Deleted, "src/Api.Tests", true)]
    [InlineData(FileEventKind.Deleted, "src/Acme.Json", true)]
    [InlineData(FileEventKind.Deleted, "src/other", false)]
    [InlineData(FileEventKind.Created, ".", false)]
    [InlineData(FileEventKind.Deleted, ".", false)]
    [InlineData(FileEventKind.Created, "Page.razor", false)]
    [InlineData(FileEventKind.Deleted, "photo.PNG", false)]
    [InlineData(FileEventKind.Changed, "anywhere/test_a.py", true)]
    [InlineData(FileEventKind.Created, "anywhere/a_test.py", true)]
    [InlineData(FileEventKind.Deleted, "anywhere/a_test.py", false)]
    [InlineData(FileEventKind.Changed, "anywhere/Test_a.py", false)]
    [InlineData(FileEventKind.Changed, "anywhere/conftest.py", false)]
    [InlineData(FileEventKind.Changed, "T/sub/A.CS", true)]
    [InlineData(FileEventKind.Changed, "T/a.test.js", false)]
    [InlineData(FileEventKind.Deleted, "web/a.test.TSX", true)]
    [InlineData(FileEventKind.Deleted, "web/other.test.tsx", false)]
    [InlineData(FileEventKind.Deleted, "web/a.test.json", false)]
    [InlineData(FileEventKind.Changed, "web/A.cs", false)]
    [InlineData(FileEventKind.Changed, "whole/A.cs", false)]
    public async Task What_is_looked_at_again(FileEventKind kind, string path, bool isLookedAt)
    {
        foreach (var file in new[] { "moved/a.txt", "src/Api.Tests/a.txt", "web/photo.webp", "LICENSE" }) _files.Write(file, "");
        _finder.Projects = [Tests, Web, WatcherProject.At("/w/whole") with { Adapter = AdapterId.DotnetVstest, SupportsPartial = false }];
        _finder.OnDiscover = (request, _, _) => FakeDiscovery.StateOf(request, _finder.Projects) with
        {
            RunnablePaths = new PathSet(new[] { ".", "web/moved", "src/Api.Tests", "src/Acme.Json", "web/a.test.TSX" }.Select(_files.At)),
        };
        await StartAsync();
        Raise(kind, path);
        await IdleAsync();
        Assert.Equal(isLookedAt ? [_files.At(path)] : [], _finder.Refreshed);
        Assert.Empty(_files.Read);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public async Task What_the_path_is_comes_from_the_event_and_the_rest_from_the_disk()
    {
        _files.Write("moved/a.txt", "text");
        await StartAsync();
        _finder.OnRefresh = (state, path, files) =>
        {
            Assert.Same(PathRules.Posix, files.Rules);
            Assert.Equal(PathKind.Directory, files.KindOf(path));
            Assert.Equal(PathKind.Directory, files.KindOf(path));
            Assert.Equal(PathKind.File, files.KindOf(path + "/a.txt"));
            Assert.Equal("text", files.ReadText(path + "/a.txt"));
            Assert.Equal([path + "/a.txt"], files.Find(path, ["**/*"], []));
            Assert.Equal(DateTime.UnixEpoch, files.LastWriteTimeUtc(path + "/a.txt"));
            return new DiscoveryRefresh(state, false);
        };
        Raise(FileEventKind.Created, "moved");
        await IdleAsync();
        Assert.Equal(["/w/moved"], _asked);
        Assert.Equal(["Discovery finished: 2 project(s)."], _log);
    }

    [Fact]
    public async Task Only_a_look_that_changes_something_is_told()
    {
        await StartAsync();
        var changed = _discovery.Current! with { TestFiles = new Dictionary<string, IReadOnlyList<string>> { [Web.Key] = ["/w/web/b.test.js"] } };
        Raise(FileEventKind.Created, "web/a.test.js");
        await IdleAsync();
        Assert.Single(_states);

        _finder.OnRefresh = (_, _, _) => new DiscoveryRefresh(changed, false);
        Raise(FileEventKind.Created, "web/b.test.js");
        await IdleAsync();
        Assert.Same(changed, _discovery.Current);
        Assert.Same(changed, _states.Last());
        Assert.Equal(2, _states.Count);
        Assert.Equal(1, Discoveries);
    }

    [Fact]
    public async Task A_look_that_finds_that_the_projects_may_be_others_gives_a_search_once_things_are_quiet()
    {
        _files.Write("moved/a.txt", "");
        await StartAsync();
        _finder.OnRefresh = (state, _, _) => new DiscoveryRefresh(state, true);
        Raise(FileEventKind.Created, "moved");
        await IdleAsync();
        Assert.Equal(1, _clock.Waiting);
        Assert.Equal(1, Discoveries);
        await AdvanceAsync(750);
        Assert.Equal(2, Discoveries);
    }

    [Fact]
    public async Task When_events_were_lost_everything_is_searched_once_things_are_quiet()
    {
        await StartAsync();
        _events.Lose(Root);
        await AdvanceAsync(749);
        Assert.Equal(1, Discoveries);
        await AdvanceAsync(1);
        Assert.Equal(2, Discoveries);
    }

    [Fact]
    public async Task A_search_that_fails_is_logged_and_what_was_known_stays()
    {
        _finder.OnDiscover = (_, _, _) => throw new InvalidOperationException("no luck");
        await _discovery.DiscoverAsync();
        Assert.Null(_discovery.Current);
        Assert.Equal(["Project discovery failed: no luck"], _log);

        _finder.OnDiscover = null;
        await _discovery.DiscoverAsync();
        var known = _discovery.Current;
        _finder.OnDiscover = (_, _, _) => throw new InvalidOperationException("no luck again");
        await _discovery.DiscoverAsync();
        Assert.Same(known, _discovery.Current);
        Assert.Equal(["Project discovery failed: no luck", "Discovery finished: 2 project(s).", "Project discovery failed: no luck again"], _log);
        Assert.Single(_states);
    }

    [Fact]
    public async Task A_look_that_fails_is_logged_and_the_next_one_is_taken()
    {
        await StartAsync();
        _finder.OnRefresh = (state, path, _) =>
            path.EndsWith("A.cs", StringComparison.Ordinal) ? throw new InvalidOperationException("no luck") : new DiscoveryRefresh(state, false);
        Raise(FileEventKind.Changed, "T/A.cs");
        Raise(FileEventKind.Changed, "T/B.cs");
        await IdleAsync();
        Assert.Equal(["/w/T/A.cs", "/w/T/B.cs"], _finder.Refreshed);
        Assert.Equal(["Discovery finished: 2 project(s).", "Could not re-evaluate /w/T/A.cs: no luck"], _log);
    }

    [Fact]
    public async Task Nothing_is_known_while_nothing_is_open()
    {
        await StartAsync();
        _isOpen = false;
        await _discovery.DiscoverAsync();
        Assert.Null(_discovery.Current);
        Assert.Single(_states);
        Assert.Equal(1, Discoveries);
    }

    [Fact]
    public async Task Who_asks_while_a_search_runs_gets_the_one_after_it()
    {
        using var gate = new DiscoveryGate(_finder);
        var first = _discovery.DiscoverAsync();
        await gate.ReachedAsync();
        var second = _discovery.DiscoverAsync();
        var third = _discovery.DiscoverAsync();
        _finder.Projects = [Web];
        gate.Open();
        await first;
        await Task.WhenAll(second, third);
        Assert.Equal([Web], _discovery.Current!.Projects);
        Assert.Equal(2, Discoveries);
    }

    [Fact]
    public async Task The_end_leaves_no_timer_no_listener_and_nobody_waiting()
    {
        await StartAsync();
        Raise(FileEventKind.Changed, "web/package.json");
        Assert.Equal(1, _clock.Waiting);
        _discovery.Dispose();
        Assert.Equal(0, _clock.Waiting);
        Assert.Equal(0, _events.Listeners);
        await _discovery.DiscoverAsync().WaitAsync(Limits.Long);
        _discovery.Schedule();
        Assert.Equal(0, _clock.Waiting);
        Assert.Equal(1, Discoveries);
        _discovery.Dispose();
    }

    [Fact]
    public async Task The_end_cancels_the_search_that_runs_and_tells_nobody()
    {
        var token = new TaskCompletionSource<CancellationToken>();
        _finder.OnDiscover = (_, _, cancellationToken) =>
        {
            token.SetResult(cancellationToken);
            cancellationToken.WaitHandle.WaitOne(Limits.Long);
            throw new OperationCanceledException(cancellationToken);
        };
        var first = _discovery.DiscoverAsync();
        var cancellation = await token.Task.WaitAsync(Limits.Long);
        var second = _discovery.DiscoverAsync();
        _discovery.Dispose();
        await Task.WhenAll(first, second).WaitAsync(Limits.Long);
        Assert.True(cancellation.IsCancellationRequested);
        await IdleAsync();
        Assert.Single(_finder.Requests);
        Assert.Empty(_states);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task What_a_search_finds_after_the_end_is_not_told()
    {
        using var gate = new DiscoveryGate(_finder);
        var first = _discovery.DiscoverAsync();
        await gate.ReachedAsync();
        _discovery.Dispose();
        gate.Open();
        await first.WaitAsync(Limits.Long);
        await IdleAsync();
        Assert.Null(_discovery.Current);
        Assert.Empty(_states);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task The_others_are_called_on_a_pool_thread_with_no_lock_held()
    {
        var called = new ConcurrentDictionary<string, bool>();
        ProjectDiscovery? discovery = null;
        T Free<T>(string call, T result)
        {
            if (discovery is null) return result;
            called[call] = Thread.CurrentThread.IsThreadPoolThread;
            Elsewhere.Run(discovery.Schedule);
            return result;
        }

        var services = Services();
        _finder.OnDiscover = (request, _, _) => Free("Discover", FakeDiscovery.StateOf(request, _finder.Projects));
        _finder.OnRefresh = (state, _, _) => Free("Refresh", new DiscoveryRefresh(state with { }, false));
        _onAsked = () => Free("KindOnDisk", 0);
        using (discovery = new ProjectDiscovery(services with
        {
            MakeReader = () => Free("MakeReader", _files),
            Request = () => Free("Request", services.Request()),
            Changed = _ => Free("Changed", 0),
            Log = _ => Free("Log", 0),
        }))
        {
            await discovery.DiscoverAsync().WaitAsync(Limits.Long);
            foreach (var (kind, path) in new[] { (FileEventKind.Changed, "T/A.cs"), (FileEventKind.Created, "moved") })
            {
                await Eventually.TrueAsync(() => !discovery.IsBusy);
                // Each call has scheduled another search, until which nothing is looked at.
                var last = discovery;
                discovery = null;
                _clock.Advance(TimeSpan.FromMilliseconds(750));
                await Eventually.TrueAsync(() => !last.IsBusy);
                discovery = last;
                Raise(kind, path);
                await Eventually.TrueAsync(() => !last.IsBusy);
            }
        }
        Assert.Equal(["Changed", "Discover", "KindOnDisk", "Log", "MakeReader", "Refresh", "Request"], called.Keys.Order());
        Assert.All(called.Values, Assert.True);
    }

    [Fact]
    public async Task Events_and_searches_at_the_same_time_end_with_the_last_state_and_at_rest()
    {
        await StartAsync();
        var working = 0;
        var overlaps = 0;
        T Alone<T>(Func<T> work)
        {
            if (Interlocked.Increment(ref working) != 1) Interlocked.Increment(ref overlaps);
            var result = work();
            Interlocked.Decrement(ref working);
            return result;
        }

        _finder.OnDiscover = (request, _, _) => Alone(() => FakeDiscovery.StateOf(request, _finder.Projects));
        _finder.OnRefresh = (state, path, _) => Alone(() => new DiscoveryRefresh(state with { }, path.EndsWith("7.cs", StringComparison.Ordinal)));
        var threads = Enumerable.Range(0, 4).Select(thread => Task.Run(async () =>
        {
            for (var i = 0; i < 500; i++)
            {
                Raise(FileEventKind.Changed, $"T/F{thread}{i % 50}.cs");
                if (i % 40 == 0) Raise(FileEventKind.Changed, "T/T.csproj");
                if (i % 100 == thread) await _discovery.DiscoverAsync();
            }
        }));
        var all = Task.WhenAll(threads);
        while (!all.IsCompleted) _clock.Advance(TimeSpan.FromMilliseconds(100));
        await all.WaitAsync(Limits.Long);

        _finder.Projects = [Web];
        await _discovery.DiscoverAsync();
        await AdvanceAsync(750);
        Assert.Equal([Web], _discovery.Current!.Projects);
        Assert.Same(_discovery.Current, _states.Last());
        Assert.Equal(0, overlaps);
        Assert.Equal(0, _clock.Waiting);
    }

    private ProjectDiscoveryServices Services() => new()
    {
        Discovery = _finder,
        Events = _events,
        MakeReader = () =>
        {
            Interlocked.Increment(ref _readers);
            return _files;
        },
        Request = () => _isOpen
            ? new DiscoveryRequest
            {
                Folders = [Root],
                Settings = new Dictionary<string, Settings> { [Root.Path] = Settings.Default },
                Adapters = [new ByName(AdapterId.Jest), new ByName(AdapterId.DotnetVstest)],
            }
            : null,
        Changed = _states.Enqueue,
        Log = _log.Enqueue,
        Clock = _clock,
    };

    private void Raise(FileEventKind kind, string path) => _events.Raise(kind, _files.At(path));

    private Task IdleAsync() => Eventually.TrueAsync(() => !_discovery.IsBusy);

    private async Task StartAsync()
    {
        await _discovery.DiscoverAsync().WaitAsync(Limits.Long);
        _readers = 0;
    }

    private async Task AdvanceAsync(double milliseconds)
    {
        _clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
        await IdleAsync();
    }

    private async Task AssertNothingHappensAsync()
    {
        Assert.False(_discovery.IsBusy);
        Assert.Equal(0, _clock.Waiting);
        await AdvanceAsync(5000);
        Assert.Equal(0, _readers);
        Assert.Empty(_asked);
        Assert.Empty(_files.Read);
        Assert.Empty(_finder.Refreshed);
        Assert.Equal(1, Discoveries);
    }

    /// <summary>Knows a test by its name, but looks at the disk too: whoever asks must see to it that this costs nothing.</summary>
    private sealed class ByName(AdapterId id) : IAdapter
    {
        public AdapterId Id => id;

        public Project? Detect(string candidate, IFileReader files) => null;

        public bool IsTestFile(Project project, string path, IFileReader files)
        {
            Assert.Null(files.ReadText(path));
            Assert.Equal(PathKind.Missing, files.KindOf(path));
            Assert.Null(files.LastWriteTimeUtc(path));
            Assert.Empty(files.Find(project.Directory, ["**/*"], []));
            Assert.NotNull(files.Rules);
            return path.Contains(".test.");
        }

        public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
