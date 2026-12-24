using System.Collections.Concurrent;
using System.Diagnostics;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Watcher;
using Xunit.Abstractions;

namespace CoverageTools.Core.Tests.Watcher;

/// <summary>What file events may cost. By themselves, as the other tests would be measured too.</summary>
[Collection(Name)]
public sealed class WatcherBudgetTests : IDisposable
{
    public const string Name = "Budgets of the watcher";

    private readonly ITestOutputHelper _output;
    private readonly TemporaryFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly ConcurrentQueue<string> _asked = new();
    private readonly ConcurrentQueue<string> _log = new();
    private readonly FakeDiscovery _finder = new();
    private readonly FileEvents _events;
    private readonly ProjectDiscovery _discovery;
    private readonly ReportWatcher _reports;
    private HandMadeWatcher? _watcher;
    private int _readers;

    public WatcherBudgetTests(ITestOutputHelper output)
    {
        _output = output;
        var root = new RootFolder(_folder.Path, "w");
        var settings = new Dictionary<string, Settings> { [root.Path] = Settings.Default };
        _finder.Projects =
        [
            WatcherProject.At(_folder.At("web")) with { Adapter = AdapterId.Jest }, WatcherProject.At(_folder.At("T")) with { Adapter = AdapterId.DotnetVstest },
        ];
        _events = new FileEvents(_log.Enqueue, KindOf, path => _watcher = new HandMadeWatcher(path));
        _discovery = new ProjectDiscovery(new ProjectDiscoveryServices
        {
            Discovery = _finder,
            Events = _events,
            MakeReader = MakeReader,
            Request = () => new DiscoveryRequest { Folders = [root], Settings = settings, Adapters = [] },
            Changed = _ => { },
            Log = _log.Enqueue,
            Clock = _clock,
        });
        _reports = new ReportWatcher(new ReportWatcherServices
        {
            Events = _events,
            Reports = new NoReports(),
            Coverage = new CoverageStore(),
            MakeReader = MakeReader,
            Projects = () => _discovery.Current?.Projects ?? [],
            IsSuppressed = _ => false,
            Log = _log.Enqueue,
            Clock = _clock,
        });
        _reports.Watch([root], settings);
        _events.Watch([root], new Dictionary<string, IReadOnlyList<string>> { [root.Path] = Settings.Default.Exclude });
    }

    public void Dispose()
    {
        _reports.Dispose();
        _discovery.Dispose();
        _events.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task Fifty_thousand_events_that_matter_to_nobody_take_less_than_100_ms_and_neither_the_disk_nor_a_timer()
    {
        await StartAsync();
        Func<int, string>[] shapes =
        [
            i => $"src/feature{i % 50}/a{i}.ts",
            i => $"src/b{i}.py",
            i => $"node_modules/pkg{i % 300}/lib/index{i}.js",
            i => $"node_modules/.bin/tool{i}",
            i => $"bin/Debug/net8.0/App{i}.dll",
            i => $"obj/Debug/net8.0/App{i}.AssemblyInfo.cs",
            i => $".git/objects/{i % 256:x2}/{i:x38}",
            i => $".git/refs/heads/branch{i}",
            i => $"docs/page{i}.md",
        ];
        var told = 0;
        using var isLast = new ManualResetEventSlim();
        _events.Raised += e =>
        {
            told++;
            if (e.Name == "last.md") isLast.Set();
        };
        FileEventKind[] kinds = [FileEventKind.Changed, FileEventKind.Created, FileEventKind.Deleted];
        var times = new List<double>();
        for (var round = 0; round < 10; round++)
        {
            var events = Enumerable.Range(0, 50_000).Select(i => _watcher!.Args(kinds[round % 3], shapes[i % shapes.Length](i))).ToArray();
            var last = _watcher!.Args(FileEventKind.Changed, "last.md");
            isLast.Reset();
            var worked = ProcessorTime();
            var watch = Stopwatch.StartNew();
            foreach (var e in events) _watcher.Tell(e);
            _watcher.Tell(last);
            Assert.True(isLast.Wait(Limits.Long));
            // On a machine that is busy with something else, the time of the processor says more than that of the clock.
            if (round > 0) times.Add(Math.Min(watch.Elapsed.TotalMilliseconds, (ProcessorTime() - worked).TotalMilliseconds));
        }
        times.Sort();
        _output.WriteLine($"50,000 events: {string.Join(", ", times.Select(time => time.ToString("F1")))} ms");

        Assert.Equal(10 * (3 * 50_000 / 9 + 1), told, 30.0);
        Assert.Equal(0, _clock.Waiting);
        Assert.False(_discovery.IsBusy);
        Assert.Empty(_asked);
        Assert.Equal(0, _readers);
        Assert.Single(_finder.Requests);
        Assert.InRange(times[0], 0, 100);
    }

    [Fact]
    public async Task Of_a_burst_each_new_path_is_looked_up_once_and_what_is_left_out_never()
    {
        await StartAsync();
        // Half of the new paths are folders, half are files.
        for (var i = 0; i < 100; i++) _folder.Write($"dir{i}/x.txt", "");
        for (var i = 100; i < 200; i++) _folder.Write($"dir{i}", "");
        string[] left = ["node_modules/pkg", "bin/Debug", "obj/Debug", ".venv/lib", "sub/node_modules/x"];
        var excluded = Enumerable.Range(0, 2000).Select(i => $"{left[i % left.Length]}/f{i}{(i % 2 == 0 ? ".js" : "")}").ToArray();
        _finder.OnRefresh = (state, path, files) =>
        {
            _ = files.KindOf(path);
            return new DiscoveryRefresh(state, false);
        };
        foreach (var path in excluded) _watcher!.Tell(FileEventKind.Created, path);
        for (var i = 0; i < 200; i++) _watcher!.Tell(FileEventKind.Created, $"dir{i}");
        foreach (var path in excluded) _watcher!.Tell(FileEventKind.Created, path);
        for (var i = 0; i < 4; i++)
        {
            await SettleAsync();
            _clock.Advance(TimeSpan.FromMilliseconds(750));
        }
        await SettleAsync();

        var created = Enumerable.Range(0, 200).Select(i => _folder.At($"dir{i}")).ToHashSet();
        Assert.Equal(_asked.Distinct().Count(), _asked.Count);
        Assert.All(_asked, path => Assert.Contains(path, created));
        Assert.InRange(_finder.Requests.Count, 1, 2);
        Assert.Equal(0, _clock.Waiting);
    }

    private static TimeSpan ProcessorTime()
    {
        using var process = Process.GetCurrentProcess();
        return process.TotalProcessorTime;
    }

    private PathKind KindOf(string path)
    {
        _asked.Enqueue(path);
        return File.Exists(path) ? PathKind.File : Directory.Exists(path) ? PathKind.Directory : PathKind.Missing;
    }

    private IFileReader MakeReader()
    {
        Interlocked.Increment(ref _readers);
        return new MemoryReader(root: _folder.Path);
    }

    private async Task StartAsync()
    {
        await _discovery.DiscoverAsync().WaitAsync(Limits.Long);
        await Eventually.TrueAsync(() => !_discovery.IsBusy);
        _watcher!.EnableRaisingEvents = false; // Only what the test tells counts.
        _readers = 0;
    }

    private async Task SettleAsync()
    {
        var isTold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _events.Raised += e =>
        {
            if (e.Name == "settled.md") isTold.TrySetResult();
        };
        _watcher!.Tell(FileEventKind.Changed, "settled.md");
        await isTold.Task.WaitAsync(Limits.Long);
        await Eventually.TrueAsync(() => !_discovery.IsBusy);
    }

    private sealed class NoReports : IReportLoader
    {
        public ParsedReport Load(string reportPath, IReadOnlyList<string> roots, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException(reportPath);
    }

    [CollectionDefinition(Name, DisableParallelization = true)]
    public class ByThemselves;
}
