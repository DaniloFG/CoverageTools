using System.Collections.Concurrent;
using System.ComponentModel;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

public sealed class FileEventsTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly ConcurrentQueue<HandMadeWatcher> _made = new();
    private readonly ConcurrentQueue<FileEvent> _seen = new();
    private readonly ConcurrentQueue<RootFolder> _lost = new();
    private readonly ConcurrentQueue<string> _log = new();
    private readonly ConcurrentQueue<string> _asked = new();
    private readonly FileEvents _events;
    private Func<string, FileSystemWatcher>? _makeWatcher;

    /// <summary>Whether the watchers tell what happens to real files, too, and not only what the test makes them tell.</summary>
    private bool _hearsDisk;

    public FileEventsTests()
    {
        Directory.CreateDirectory(_folder.At("w/src"));
        Directory.CreateDirectory(_folder.At("w/inner/lib"));
        _events = Make();
    }

    private RootFolder Outer => Folder("w");

    private RootFolder Inner => Folder("w/inner");

    private IEnumerable<string> Seen => _seen.Select(e => $"{e.Kind} {e.Folder.Name}: {e.RelativePath}");

    public void Dispose()
    {
        _events.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void Each_folder_has_one_watcher_from_the_moment_it_is_to_be_watched_and_a_folder_that_stays_keeps_its_own()
    {
        Assert.Empty(_made);
        Watch(Outer, Inner);
        Assert.Equal([Outer.Path, Inner.Path], _made.Select(watcher => watcher.Path));
        Assert.All(_made, watcher =>
        {
            Assert.True(watcher.EnableRaisingEvents);
            Assert.True(watcher.IncludeSubdirectories);
            Assert.Equal(NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite, watcher.NotifyFilter);
            Assert.Equal(64 * 1024, watcher.InternalBufferSize);
        });

        Watch(Inner, Folder("w/src"));
        Assert.Equal([Outer.Path, Inner.Path, Folder("w/src").Path], _made.Select(watcher => watcher.Path));
        Assert.Equal([true, false, false], _made.Select(watcher => watcher.IsDisposed));

        Watch();
        Assert.All(_made, watcher => Assert.True(watcher.IsDisposed));
    }

    [Fact]
    public async Task An_event_has_the_innermost_folder_the_path_in_it_and_the_name_and_is_one_object_for_every_listener()
    {
        var second = new ConcurrentQueue<FileEvent>();
        _events.Raised += second.Enqueue;
        Watch(Outer, Inner);
        var (outer, inner) = (_made.First(), _made.Last());
        outer.Tell(FileEventKind.Changed, "src/a.ts");
        // Both watchers see what happens in the inner folder.
        outer.Tell(FileEventKind.Created, "inner/lib/b.py");
        inner.Tell(FileEventKind.Created, "lib/b.py");
        outer.Tell(FileEventKind.Deleted, "inner");
        await SettleAsync();

        Assert.Equal(["Changed w: src/a.ts", "Created inner: lib/b.py", "Deleted inner: "], Seen);
        Assert.Equal(["a.ts", "b.py", ""], _seen.Select(e => e.Name));
        Assert.Equal([_folder.At("w/src/a.ts"), _folder.At("w/inner/lib/b.py"), Inner.Path], _seen.Select(e => e.Path));
        Assert.Equal(_seen, second.SkipLast(1), ReferenceEqualityComparer.Instance);
    }

    [Fact]
    public async Task What_a_path_is_on_the_disk_is_looked_up_when_someone_asks_and_once_for_all()
    {
        _folder.Write("w/src/a.ts", "");
        Watch(Outer);
        _made.Single().Tell(FileEventKind.Created, "src/a.ts");
        _made.Single().Tell(FileEventKind.Created, "src");
        _made.Single().Tell(FileEventKind.Created, "gone");
        await SettleAsync();

        Assert.Empty(_asked);
        Assert.Equal([PathKind.File, PathKind.Directory, PathKind.Missing], _seen.Select(e => e.KindOnDisk));
        Assert.Equal([PathKind.File, PathKind.Directory, PathKind.Missing], _seen.Select(e => e.KindOnDisk));
        Assert.Equal([_folder.At("w/src/a.ts"), _folder.At("w/src"), _folder.At("w/gone")], _asked);
    }

    [Fact]
    public async Task Paths_in_a_git_directory_and_excluded_ones_reach_nobody()
    {
        Watch(Outer);
        string[] nothing =
        [
            ".git", ".git/index", ".git/refs/heads/x", "sub/.git/FETCH_HEAD", "node_modules", "node_modules/p/i.js", "bin/Debug/x.dll", "a/obj/y.json",
        ];
        foreach (var path in nothing) _made.Single().Tell(FileEventKind.Created, path);
        _made.Single().Tell(FileEventKind.Created, ".github/workflows/ci.yml");
        await SettleAsync();
        Assert.Equal(["Created w: .github/workflows/ci.yml"], Seen);
    }

    [Fact]
    public async Task The_settings_of_a_folder_are_told_whatever_its_excludes_say()
    {
        Watch([Outer, Inner], "**/.*/**", "**/*.json");
        string[] others = [".vscode/launch.json", ".vscode/coverage/lcov.info", "src/.vscode", "src/.vscode/settings.json", "settings.json"];
        foreach (var path in (string[])[".vscode", ".vscode/settings.json", .. others]) _made.First().Tell(FileEventKind.Created, path);
        _made.Last().Tell(FileEventKind.Changed, ".vscode/settings.json");
        await SettleAsync();
        Assert.Equal(["Created w: .vscode", "Created w: .vscode/settings.json", "Changed inner: .vscode/settings.json"], Seen);
    }

    [Fact]
    public async Task The_excludes_follow_the_settings_without_another_watcher()
    {
        Watch(Outer);
        Watch([Outer], "**/gen/**");
        _made.Single().Tell(FileEventKind.Changed, "node_modules/p/i.js");
        _made.Single().Tell(FileEventKind.Changed, "gen/x.ts");
        await SettleAsync();
        Assert.Equal(["Changed w: node_modules/p/i.js"], Seen);
    }

    [Fact]
    public async Task A_listener_that_throws_keeps_nobody_from_the_event_and_is_logged_once()
    {
        var after = new ConcurrentQueue<FileEvent>();
        _events.Raised += _ => throw new InvalidOperationException("boom");
        _events.Raised += after.Enqueue;
        Watch(Outer);
        _made.Single().Tell(FileEventKind.Changed, "src/a.ts");
        _made.Single().Tell(FileEventKind.Changed, "src/b.ts");
        await SettleAsync();
        await Eventually.TrueAsync(() => after.Count == 3);
        Assert.Equal(["Changed w: src/a.ts", "Changed w: src/b.ts"], Seen);
        Assert.StartsWith("A file event listener failed: System.InvalidOperationException: boom", Assert.Single(_log));
    }

    [Fact]
    public async Task What_is_renamed_is_gone_under_the_old_name_and_new_under_the_other()
    {
        Watch(Outer);
        _made.Single().TellRenamed("src/a.ts", "src/b.ts");
        // Windows leaves one of them out when the two do not come together.
        _made.Single().TellRenamed("src/old.ts", null);
        _made.Single().TellRenamed(null, "src/new.ts");
        await SettleAsync();
        Assert.Equal(["Deleted w: src/a.ts", "Created w: src/b.ts", "Deleted w: src/old.ts", "Created w: src/new.ts"], Seen);
    }

    [Fact]
    public async Task The_path_of_an_old_name_is_that_in_the_folder_that_is_watched_and_is_not_asked_of_the_event()
    {
        Watch(Outer);
        // On .NET Framework the event looks at its path when it is asked for it, and that throws for one that is too long.
        _made.Single().Tell(new RenamedEventArgs(WatcherChangeTypes.Renamed, _folder.At("elsewhere"), null, Path.Combine("src", "a.ts")));
        await SettleAsync();
        Assert.Equal(["Deleted w: src/a.ts"], Seen);
    }

    [Fact]
    public async Task A_failure_that_nobody_expects_is_logged_and_the_other_folders_go_on_being_watched()
    {
        Watch(Outer, Inner);
        _makeWatcher = _ => throw new InvalidOperationException("no luck");
        _made.Last().Fail(new Win32Exception(59));
        await Eventually.TrueAsync(() => !_log.IsEmpty);
        Assert.StartsWith("Unexpected error: System.InvalidOperationException: no luck", Assert.Single(_log));

        _made.First().Tell(FileEventKind.Changed, "src/a.ts");
        await SettleAsync();
        Assert.Equal(["Changed w: src/a.ts"], Seen);
    }

    [Fact]
    public async Task What_happens_to_real_files_is_told()
    {
        _hearsDisk = true;
        _folder.Write("w/src/there.ts", "");
        Watch(Outer);
        var file = _folder.Write("w/src/a.ts", "");
        await SeenAsync("Created w: src/a.ts");
        File.AppendAllText(_folder.At("w/src/there.ts"), "more");
        await SeenAsync("Changed w: src/there.ts");
        File.Move(file, _folder.At("w/src/b.ts"));
        await SeenAsync("Deleted w: src/a.ts");
        await SeenAsync("Created w: src/b.ts");
        File.Delete(_folder.At("w/src/b.ts"));
        await SeenAsync("Deleted w: src/b.ts");
    }

    [Fact]
    public async Task A_folder_that_is_moved_in_or_renamed_is_told_by_its_own_path()
    {
        _hearsDisk = true;
        _folder.Write("elsewhere/coverage/lcov.info", "");
        Watch(Outer);
        Directory.Move(_folder.At("elsewhere"), _folder.At("w/moved.in"));
        await SeenAsync("Created w: moved.in");
        Directory.Move(_folder.At("w/moved.in"), _folder.At("w/Renamed.Tests"));
        await SeenAsync("Deleted w: moved.in");
        await SeenAsync("Created w: Renamed.Tests");
        Assert.Equal(PathKind.Directory, _seen.Last(e => e.Name == "Renamed.Tests").KindOnDisk);
    }

    [Fact]
    public async Task What_waits_to_be_told_when_its_folder_is_closed_or_excluded_is_not_told()
    {
        using var isTold = new ManualResetEventSlim();
        using var mayGoOn = new ManualResetEventSlim();
        _events.Raised += e =>
        {
            if (e.Name != "first.ts") return;
            isTold.Set();
            mayGoOn.Wait(Limits.Long);
        };
        Watch(Outer, Folder("w/src"));
        var (outer, src) = (_made.First(), _made.Last());
        outer.Tell(FileEventKind.Changed, "first.ts");
        Assert.True(isTold.Wait(Limits.Long));
        src.Tell(FileEventKind.Changed, "a.ts");
        outer.Tell(FileEventKind.Changed, "gen/a.ts");
        src.Fail(new InternalBufferOverflowException());
        Watch([Outer], "**/gen/**");
        mayGoOn.Set();
        await SettleAsync();

        Assert.Equal(["Changed w: first.ts"], Seen);
        Assert.Empty(_lost);
    }

    [Fact]
    public async Task When_there_were_more_events_than_fit_the_folder_is_told_and_goes_on_being_watched()
    {
        _hearsDisk = true;
        Watch(Outer, Inner);
        _made.Last().Fail(new InternalBufferOverflowException());
        await SettleAsync();
        Assert.Equal([Inner], _lost);
        Assert.Equal(2, _made.Count);
        _folder.Write("w/inner/lib/a.py", "");
        await SeenAsync("Created inner: lib/a.py");
        Assert.Empty(_log);
    }

    [Fact]
    public async Task A_watcher_that_breaks_gives_way_to_another_and_the_folder_is_told()
    {
        _hearsDisk = true;
        Watch(Outer);
        var broken = _made.Single();
        broken.Fail(new Win32Exception(59));
        await Eventually.TrueAsync(() => _lost.Count == 1);
        Assert.True(broken.IsDisposed);
        Assert.Equal([Outer.Path, Outer.Path], _made.Select(watcher => watcher.Path));
        _folder.Write("w/src/a.ts", "");
        await SeenAsync("Created w: src/a.ts");
        Assert.Equal([Outer], _lost);
    }

    [Fact]
    public async Task A_folder_whose_watchers_break_again_and_again_is_given_up_and_that_is_logged()
    {
        _hearsDisk = true;
        Watch(Outer, Folder("w/src"));
        var made = 2;
        for (var i = 0; i < 6; i++)
        {
            // One that told something is no failure.
            _made.Last().Tell(FileEventKind.Changed, "a.ts");
            _made.Last().Fail(new Win32Exception(59, "the network is gone"));
            made++;
            await Eventually.TrueAsync(() => _made.Count == made && _lost.Count == made - 2);
        }
        for (var i = 0; i < 2; i++)
        {
            _made.Last().Fail(new Win32Exception(59, "the network is gone"));
            made++;
            await Eventually.TrueAsync(() => _made.Count == made && _lost.Count == made - 2);
        }
        Assert.Empty(_log);

        _made.Last().Fail(new Win32Exception(59, "the network is gone"));
        await Eventually.TrueAsync(() => !_log.IsEmpty);
        Assert.Equal([$"Could not watch {Folder("w/src").Path} for changes: the network is gone"], _log);
        Assert.Equal(made, _made.Count);
        Assert.True(_made.Last().IsDisposed);
        _folder.Write("w/b.ts", "");
        await SeenAsync("Created w: b.ts");
    }

    [Fact]
    public async Task A_folder_that_is_deleted_is_told_and_watched_again_once_it_is_back()
    {
        _hearsDisk = true;
        Watch(Outer, Folder("w/inner/lib"));
        var gone = Folder("w/inner/lib");
        Directory.Delete(gone.Path);
        // Only Windows tells that by itself.
        _made.Last().Fail(new Win32Exception(5));
        await Eventually.TrueAsync(() => _lost.Contains(gone) && _made.Last().Path == Inner.Path);
        var losses = _lost.Count;

        Directory.CreateDirectory(_folder.At("w/inner/another"));
        Directory.CreateDirectory(gone.Path);
        await Eventually.TrueAsync(() => _made.Last().Path == gone.Path && _lost.Count > losses);
        _folder.Write("w/inner/lib/b.py", "");
        await SeenAsync("Created lib: b.py");
        Assert.All(_lost, folder => Assert.Equal(gone, folder));
        Assert.Empty(_log);
    }

    [Theory]
    [InlineData("x", "x/y", "x/y/root")]
    [InlineData("x/y/root")]
    public async Task A_folder_that_is_not_there_yet_is_watched_as_soon_as_it_is(params string[] steps)
    {
        _hearsDisk = true;
        var folder = Folder("x/y/root");
        Watch(folder);
        Assert.Equal(_folder.Path, _made.Single().Path);
        Assert.False(_made.Single().IncludeSubdirectories);
        foreach (var step in steps)
        {
            Assert.Empty(_lost);
            Directory.CreateDirectory(_folder.At(step));
            await Eventually.TrueAsync(() => _made.Last().Path == _folder.At(step));
        }
        await Eventually.TrueAsync(() => _lost.Contains(folder));
        _folder.Write("x/y/root/a.ts", "");
        await SeenAsync("Created root: a.ts");
        Assert.All(_made.SkipLast(1), watcher => Assert.True(watcher.IsDisposed));
    }

    [Fact]
    public async Task A_folder_is_found_again_although_the_one_above_it_went_away_meanwhile()
    {
        _hearsDisk = true;
        Directory.CreateDirectory(_folder.At("x/y"));
        var folder = Folder("x/y/root");
        Watch(folder);
        var above = _made.Single();
        Assert.Equal(_folder.At("x/y"), above.Path);
        Directory.Delete(above.Path);
        // Windows tells that by itself, too, and may have done so by now.
        above.Fail(new Win32Exception(5));
        await Eventually.TrueAsync(() => _made.Last().Path == _folder.At("x"));
        Assert.Empty(_lost);

        Directory.CreateDirectory(folder.Path);
        await Eventually.TrueAsync(() => _lost.Contains(folder));
        _folder.Write("x/y/root/a.ts", "");
        await SeenAsync("Created root: a.ts");
    }

    [Fact]
    public void A_folder_that_is_away_is_no_longer_waited_for_once_it_is_not_to_be_watched()
    {
        Watch(Folder("x/y/root"));
        Watch();
        Assert.True(_made.Single().IsDisposed);
    }

    [Fact]
    public async Task A_folder_that_cannot_be_watched_is_logged_and_keeps_nobody_from_the_others()
    {
        _makeWatcher = path => path == Inner.Path ? throw new IOException("no more watches") : new HandMadeWatcher(path, hearsDisk: true);
        Watch(Inner, Outer);
        Assert.Equal([$"Could not watch {Inner.Path} for changes: no more watches"], _log);
        _folder.Write("w/src/a.ts", "");
        await SeenAsync("Created w: src/a.ts");
    }

    [Fact]
    public async Task Listeners_are_called_on_a_pool_thread_one_at_a_time_in_the_order_of_each_watcher_and_with_no_lock_held()
    {
        var order = new List<string>();
        var (calls, overlaps, onPool) = (0, 0, true);
        _events.Raised += e =>
        {
            if (Interlocked.Increment(ref calls) != 1) overlaps++;
            onPool &= Thread.CurrentThread.IsThreadPoolThread;
            order.Add(e.RelativePath);
            if (order.Count == 100) Elsewhere.Run(() => Watch([Outer, Inner], "**/gen/**"));
            Interlocked.Decrement(ref calls);
        };
        _events.Lost += _ => Elsewhere.Run(() => Watch([Outer, Inner], "**/gen/**"));
        Watch(Outer, Inner);
        var (outer, inner) = (_made.First(), _made.Last());
        await Task.WhenAll(
            Task.Run(() =>
            {
                for (var i = 0; i < 2000; i++) outer.Tell(FileEventKind.Changed, $"src/{i:D4}");
            }),
            Task.Run(() =>
            {
                for (var i = 0; i < 2000; i++) inner.Tell(FileEventKind.Changed, $"lib/{i:D4}");
                inner.Fail(new InternalBufferOverflowException());
            }));
        await Eventually.TrueAsync(() => _seen.Count == 4000 && _lost.Count == 1);

        Assert.True(onPool);
        Assert.Equal(0, overlaps);
        Assert.Equal(4000, order.Count);
        Assert.All(new[] { "src", "lib" }, folder =>
        {
            var own = order.Where(path => path.StartsWith(folder, StringComparison.Ordinal)).ToArray();
            Assert.Equal(own.Order(StringComparer.Ordinal), own);
        });
    }

    [Fact]
    public void Nothing_is_watched_or_told_after_the_end()
    {
        Watch(Outer, Folder("x/y/root"));
        _events.Dispose();
        Assert.All(_made, watcher => Assert.True(watcher.IsDisposed));
        _events.Dispose();
        Watch(Outer);
        Assert.Equal(2, _made.Count);
    }

    [Fact]
    public async Task The_watchers_of_the_product_are_those_of_the_system()
    {
        using var events = new FileEvents(_log.Enqueue);
        events.Raised += _seen.Enqueue;
        events.Watch([Outer], new Dictionary<string, IReadOnlyList<string>>());
        _folder.Write("w/src/a.ts", "");
        await SeenAsync("Created w: src/a.ts");
    }

    private RootFolder Folder(string relative) => new(_folder.At(relative), Path.GetFileName(relative));

    private void Watch(params RootFolder[] folders) => Watch(folders, [.. Settings.Default.Exclude]);

    private void Watch(RootFolder[] folders, params string[] exclude) =>
        _events.Watch(folders, folders.ToDictionary(folder => folder.Path, _ => (IReadOnlyList<string>)exclude));

    /// <summary>Waits until everything that was told by hand has been sorted out.</summary>
    private async Task SettleAsync()
    {
        _made.First(watcher => !watcher.IsDisposed).Tell(FileEventKind.Changed, "the.end");
        await Eventually.TrueAsync(() => _seen.Any(e => e.Name == "the.end"));
        var others = _seen.Where(e => e.Name != "the.end").ToArray();
        _seen.Clear();
        foreach (var e in others) _seen.Enqueue(e);
    }

    private Task SeenAsync(string what) => Eventually.TrueAsync(() => Seen.Contains(what));

    private FileEvents Make()
    {
        var events = new FileEvents(
            _log.Enqueue,
            path =>
            {
                _asked.Enqueue(path);
                return File.Exists(path) ? PathKind.File : Directory.Exists(path) ? PathKind.Directory : PathKind.Missing;
            },
            path =>
            {
                var watcher = _makeWatcher?.Invoke(path) ?? new HandMadeWatcher(path, _hearsDisk);
                _made.Enqueue((HandMadeWatcher)watcher);
                return watcher;
            });
        events.Raised += _seen.Enqueue;
        events.Lost += _lost.Enqueue;
        return events;
    }
}
