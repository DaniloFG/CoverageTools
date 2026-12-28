using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Tests.Watcher;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Engine;

/// <summary>The three ways to run, and what is told about it. The runs do what each test says; the queue and the batch are the real ones.</summary>
public sealed class CoverageEngineRunTests : IDisposable
{
    private readonly EngineBench _bench = new();

    private CoverageEngine Engine => _bench.Engine;

    private FakeRuns Runs => _bench.Runs;

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task All_the_projects_run_one_after_the_other_and_all_is_told_before_the_task_ends()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        var told = _bench.Told.Length;
        var progress = new RecordedProgress();
        var results = await Engine.RunAllAsync(progress).WaitAsync(Limits.Long);

        Assert.Equal([EngineBench.Api, EngineBench.Web], results.Select(result => result.Item.Project));
        Assert.All(results, result => Assert.True(result is { Item.Target.IsFull: true, Outcome.Status: RunStatus.Ok }));
        Assert.Equal(
            ["Running coverage: api (1/2) 0/2", "Running coverage: web (2/2) 1/2"], progress.Reports);
        Assert.Equal(["/w/api/a.js", "/w/web/a.js"], Engine.Coverage.Files.Select(file => file.Path));
        Assert.Equal(
        [
            "busy",
            "output Running coverage for api (all tests).",
            "output Finished coverage for api: ok.",
            "output Running coverage for web (all tests).",
            "output Finished coverage for web: ok.",
            "coverage /w/api/a.js /w/web/a.js",
            "idle",
        ], _bench.Told.Skip(told));
    }

    [Fact]
    public async Task It_is_busy_until_all_there_is_to_tell_about_the_last_of_the_runs_was_told()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        var states = new ConcurrentQueue<(string Told, bool IsBusy)>();
        Engine.BusyChanged += (_, _) => states.Enqueue(("busy", Engine.IsBusy));
        Engine.CoverageChanged += (_, _) => states.Enqueue(("coverage", Engine.IsBusy));
        Engine.NoticeRaised += (_, _) => states.Enqueue(("notice", Engine.IsBusy));
        var open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Runs.OnRun = async run =>
        {
            await open.Task;
            run.Cover();
            return new RunOutcome(RunStatus.TestsFailed);
        };
        var first = Engine.RunProjectsAsync(["api"]);
        await Eventually.TrueAsync(() => Runs.Names.Contains("api"));
        var progress = new RecordedProgress();
        var second = Engine.RunProjectsAsync(["web"], progress: progress);
        await Eventually.TrueAsync(() => progress.Reports.Length > 0);
        open.SetResult();
        await Task.WhenAll(first, second).WaitAsync(Limits.Long);

        var told = states.ToArray();
        Assert.Equal(("busy", true), told.First());
        Assert.Equal(("busy", false), told.Last());
        Assert.All(told.Skip(1).SkipLast(1), state => Assert.True(state is { Told: "coverage" or "notice", IsBusy: true }, $"{state}"));
        Assert.Equal(2, told.Count(state => state.Told == "notice"));
        Assert.False(Engine.IsBusy);
    }

    [Fact]
    public async Task What_went_wrong_is_told_in_the_output_and_in_notices_before_the_task_ends()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        Runs.OnRun = run => Task.FromResult(run.Item.Project == EngineBench.Api
            ? new RunOutcome(RunStatus.TestsFailed)
            : new RunOutcome(RunStatus.NoReport, Hint: "Install it."));
        await Engine.RunAllAsync().WaitAsync(Limits.Long);
        Assert.Equal(
        [
            "Warning: Tests failed in api; coverage was still loaded.",
            "Error: Coverage failed for 1 project(s): web. See the output for details.",
        ], _bench.Notices);
        Assert.Equal(
            ["Tests failed in api (tests-failed)", "Coverage failed for web (no-report): Install it."],
            _bench.Output.Skip(_bench.Output.Length - 2));

        await Engine.RunProjectsAsync(["web"]).WaitAsync(Limits.Long);
        Assert.Equal("Error: Coverage failed for web: Install it.", _bench.Notices.Last());
        Runs.OnRun = _ => throw new InvalidOperationException("no luck");
        await Engine.RunProjectsAsync(["web"]).WaitAsync(Limits.Long);
        Assert.Equal("Error: Coverage failed for web: Unexpected error: no luck", _bench.Notices.Last());
    }

    [Fact]
    public async Task Chosen_projects_run_in_the_order_they_are_shown_without_those_that_are_gone()
    {
        _bench.Discovery.Projects = [EngineBench.Api, EngineBench.Web, EngineBench.Tool];
        await _bench.OpenAsync(EngineBench.Folder);
        var results = await Engine.RunProjectsAsync(["tool", "gone", "api"]).WaitAsync(Limits.Long);
        Assert.Equal([EngineBench.Api, EngineBench.Tool], results.Select(result => result.Item.Project));
        Assert.Empty(_bench.Notices);
    }

    [Fact]
    public async Task Paths_run_what_is_there_each_project_once()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        _bench.Write("/w/web/src/a.test.js");
        _bench.Write("/w/web/src/b.test.js");
        _bench.Write("/w/api/api.csproj");
        var asked = new ConcurrentQueue<(string, bool)>();
        _bench.Discovery.OnResolveTarget = (state, path, isDirectory) =>
        {
            asked.Enqueue((path, isDirectory));
            var project = state.Projects.Single(project => path.StartsWith(project.Directory, StringComparison.Ordinal));
            return [new RunItem(project, path == project.Directory ? RunTarget.Full : RunTarget.Partial([path]))];
        };
        string[] paths = ["/w/web/src/b.test.js", "/w/api/", "/w/web/x/../src/a.test.js", "/w/web/gone.test.js"];
        var results = await Engine.RunPathsAsync(paths).WaitAsync(Limits.Long);

        Assert.Equal([("/w/web/src/b.test.js", false), ("/w/api", true), ("/w/web/src/a.test.js", false)], asked);
        Assert.Equal([EngineBench.Web, EngineBench.Api], results.Select(result => result.Item.Project));
        Assert.Equal(["/w/web/src/b.test.js", "/w/web/src/a.test.js"], results[0].Item.Target.Paths);
        Assert.True(results[1].Item.Target.IsFull);

        results = await Engine.RunPathsAsync(["/w/web/src/b.test.js", "/w/web"]).WaitAsync(Limits.Long);
        Assert.True(Assert.Single(results).Item.Target.IsFull);
    }

    [Theory]
    [InlineData("web")]
    [InlineData("")]
    [InlineData("../w/web")]
    public async Task A_path_that_is_not_absolute_is_left_out_and_the_others_run(string path)
    {
        await _bench.OpenAsync(EngineBench.Folder);
        _bench.Write("/w/web/package.json");
        _bench.Discovery.OnResolveTarget = (state, _, _) => [new RunItem(state.Projects[1], RunTarget.Full)];
        var results = await Engine.RunPathsAsync([path, "/w/web"]).WaitAsync(Limits.Long);
        Assert.Equal(EngineBench.Web, Assert.Single(results).Item.Project);

        Assert.Empty(await Engine.RunPathsAsync([path]).WaitAsync(Limits.Long));
        Assert.Equal(["web"], Runs.Names);
    }

    [Fact]
    public async Task What_was_given_may_change_after_the_call()
    {
        using var gate = new DiscoveryGate(_bench.Discovery);
        _bench.Write("/w/web/package.json");
        _bench.Discovery.OnResolveTarget = (state, _, _) => [new RunItem(state.Projects[1], RunTarget.Full)];
        Engine.Open(EngineBench.Folder);
        var keys = new List<string> { "api" };
        var paths = new List<string> { "/w/web" };
        var runs = new[] { Engine.RunProjectsAsync(keys), Engine.RunPathsAsync(paths) };
        keys.Clear();
        paths.Clear();
        gate.Open();
        await Task.WhenAll(runs).WaitAsync(Limits.Long);
        Assert.Equal(["api", "web"], Runs.Names.Order());
    }

    [Fact]
    public async Task What_waits_or_runs_already_is_not_queued_again()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        using var hold = new RunGate(Runs);
        var first = Engine.RunAllAsync();
        await hold.ReachedAsync("api");
        Assert.Empty(await Engine.RunAllAsync().WaitAsync(Limits.Long));
        Assert.Empty(await Engine.RunProjectsAsync(["web"]).WaitAsync(Limits.Long));
        Assert.Empty(_bench.Notices);
        hold.Open();
        await first.WaitAsync(Limits.Long);
        Assert.Equal(["api", "web"], Runs.Names);

        Assert.Equal(2, (await Engine.RunAllAsync().WaitAsync(Limits.Long)).Count);
    }

    [Fact]
    public async Task A_run_that_waits_for_others_says_so_first()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        using var hold = new RunGate(Runs);
        var first = Engine.RunProjectsAsync(["api"]);
        await hold.ReachedAsync("api");
        Assert.True(Engine.IsBusy);
        var progress = new RecordedProgress();
        var second = Engine.RunProjectsAsync(["web"], progress: progress);
        await Eventually.TrueAsync(() => progress.Reports.Length == 1);
        Assert.Equal(["Waiting for the run in progress… 0/1"], progress.Reports);
        hold.Open();
        await Task.WhenAll(first, second).WaitAsync(Limits.Long);
        Assert.Equal(["Waiting for the run in progress… 0/1", "Running coverage: web (1/1) 0/1"], progress.Reports);
    }

    [Fact]
    public async Task Runs_wait_for_the_first_search()
    {
        using var gate = new DiscoveryGate(_bench.Discovery);
        Engine.Open(EngineBench.Folder);
        await gate.ReachedAsync();
        var run = Engine.RunAllAsync();
        Assert.Empty(Runs.Started);
        gate.Open();
        Assert.Equal(2, (await run.WaitAsync(Limits.Long)).Count);
    }

    [Fact]
    public async Task In_parallel_the_projects_run_at_the_same_time_and_each_line_says_whose_it_is()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        using var hold = new RunGate(Runs);
        var progress = new RecordedProgress();
        Runs.Output = "one\ntwo";
        var run = Engine.RunProjectsAsync(["api", "web"], RunMode.Parallel, progress);
        await hold.ReachedAsync("api");
        await hold.ReachedAsync("web");
        hold.Open();
        await run.WaitAsync(Limits.Long);
        // Which of them is the first to start, and to end, is left to the pool.
        Assert.Collection(
            progress.Reports,
            report => Assert.Matches("^Running coverage: (api|web) \\(1/2\\) 0/2$", report),
            report => Assert.Matches("^Running coverage: (api, web|web, api) \\(2/2\\) 0/2$", report),
            report => Assert.Matches("^Running coverage: (api|web) \\(2/2\\) 1/2$", report));
        Assert.Contains("Parallel runs: up to 4 at a time on this machine (16 cores, 64.0 GB of memory free).", _bench.Output);
        Assert.Equal(["[api] one", "[api] two", "[web] one", "[web] two"], _bench.Output.Where(line => line[0] == '[').Order(StringComparer.Ordinal));

        await Engine.RunProjectsAsync(["api"], RunMode.Sequential).WaitAsync(Limits.Long);
        Assert.Equal(["one", "two"], _bench.Output.Where(line => line is "one" or "two"));
    }

    [Fact]
    public async Task A_run_has_the_settings_and_the_roots_of_when_it_starts()
    {
        _bench.Discovery.Projects = [EngineBench.Api, EngineBench.ProjectIn("/x/lib", "web", "dotnet")];
        _bench.Write("/x/lib/.vscode/settings.json", """{ "coverageTools.dotnet.extraArgs": ["--lib"] }""");
        await _bench.OpenAsync(EngineBench.Solution("/w/api", "/x/lib"));
        using var hold = new RunGate(Runs);
        var run = Engine.RunAllAsync();
        await hold.ReachedAsync("api");
        var other = Settings.Default with { DotnetExtraArgs = ["--user"], NodeExtraArgs = ["--user"] };
        Engine.Configure(EngineSettings.Default with { Settings = other });
        Engine.Open(EngineBench.Solution("/w/api", "/x/lib", "/y/z"));
        hold.Open();
        await run.WaitAsync(Limits.Long);

        var started = Runs.Started.ToArray();
        Assert.Equal(Settings.Default, started[0].Context.Settings);
        Assert.Equal(["/w", "/x/lib"], started[0].Context.Roots);
        Assert.Equal(other with { DotnetExtraArgs = ["--lib"] }, started[1].Context.Settings);
        Assert.Equal(["/w", "/x/lib", "/y/z"], started[1].Context.Roots);
    }

    [Fact]
    public async Task Cancelling_a_call_stops_what_it_queued_and_nothing_of_others()
    {
        _bench.Discovery.Projects = [EngineBench.Api, EngineBench.Web, EngineBench.Tool];
        await _bench.OpenAsync(EngineBench.Folder);
        using var hold = new RunGate(Runs);
        using var cancellation = new CancellationTokenSource();
        var own = Engine.RunProjectsAsync(["api", "web"], cancellationToken: cancellation.Token);
        await hold.ReachedAsync("api");
        var others = Engine.RunProjectsAsync(["tool"]);
        cancellation.Cancel();
        var results = await own.WaitAsync(Limits.Long);
        Assert.Equal([RunStatus.Cancelled, RunStatus.Cancelled], results.Select(result => result.Outcome.Status));
        await hold.ReachedAsync("tool");
        hold.Open();
        Assert.Equal(RunStatus.Ok, Assert.Single(await others.WaitAsync(Limits.Long)).Outcome.Status);
        Assert.Empty(_bench.Notices);
        // What was cancelled can be asked for again.
        Assert.Equal(2, (await Engine.RunProjectsAsync(["api", "web"]).WaitAsync(Limits.Long)).Count);
    }

    [Fact]
    public async Task Cancelling_the_runs_stops_those_of_everyone_and_none_that_comes_later()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        using var hold = new RunGate(Runs);
        var first = Engine.RunProjectsAsync(["api"]);
        await hold.ReachedAsync("api");
        var second = Engine.RunProjectsAsync(["web"]);
        await Eventually.TrueAsync(() => _bench.Told.Contains("busy"));
        Engine.CancelRuns();
        var results = await Task.WhenAll(first, second).WaitAsync(Limits.Long);
        // The second may not have been queued yet: then it ends without a result.
        Assert.All(results.SelectMany(result => result), result => Assert.Equal(RunStatus.Cancelled, result.Outcome.Status));
        Assert.Single(results[0]);
        Assert.Equal("idle", _bench.Told.Last());

        hold.Open();
        Assert.Equal(2, (await Engine.RunAllAsync().WaitAsync(Limits.Long)).Count(result => result.Outcome.Status == RunStatus.Ok));
        Assert.Empty(_bench.Notices);
    }

    [Fact]
    public async Task Closing_stops_the_runs_and_what_they_still_give_is_not_told()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        var ended = new TaskCompletionSource();
        Runs.OnRun = async run =>
        {
            if (Runs.Started.Count > 1) return new RunOutcome(RunStatus.Ok);
            await Task.Delay(Timeout.Infinite, run.Cancellation).ContinueWith(_ => { }, TaskScheduler.Default);
            await ended.Task;
            run.Cover();
            return new RunOutcome(RunStatus.TestsFailed);
        };
        var run = Engine.RunProjectsAsync(["api"]);
        await Eventually.TrueAsync(() => Runs.Started.Count == 1);
        Engine.Close();
        await _bench.OpenAsync(EngineBench.Folder);
        // Another run of the project waits for the one that is still ending.
        var again = Engine.RunProjectsAsync(["api"]);
        ended.SetResult();
        await run.WaitAsync(Limits.Long);
        Assert.Equal(RunStatus.Ok, Assert.Single(await again.WaitAsync(Limits.Long)).Outcome.Status);
        _bench.Advance(5000);
        Assert.Empty(_bench.Notices);
        Assert.Empty(_bench.Coverages);
        Assert.Same(CoverageSnapshot.Empty, Engine.Coverage);
        Assert.Equal("idle", _bench.Told.Last());
    }

    [Fact]
    public async Task Progress_that_fails_is_written_to_the_output_and_stops_no_run()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        var results = await Engine.RunAllAsync(new FailingProgress()).WaitAsync(Limits.Long);
        Assert.Equal([RunStatus.Ok, RunStatus.Ok], results.Select(result => result.Outcome.Status));
        Assert.Equal(2, _bench.Output.Count(line =>
            line == "Could not show how far the runs are: System.InvalidOperationException: no luck"));
    }

    [Fact]
    public async Task Progress_is_told_on_the_pool_one_call_at_a_time()
    {
        _bench.Discovery.Projects = Enumerable.Range(0, 20).Select(i => EngineBench.ProjectIn("/w", $"p{i:00}", "node")).ToArray();
        await _bench.OpenAsync(EngineBench.Folder);
        var progress = new RecordedProgress();
        await Engine.RunProjectsAsync(_bench.Discovery.Projects.Select(project => project.Key).ToArray(), RunMode.Parallel, progress).WaitAsync(Limits.Long);
        Assert.Empty(progress.Problems);
        var finished = progress.Finished;
        Assert.Equal(finished.Order(), finished);
        Assert.Equal(19, finished.Last());
    }

    [Fact]
    public async Task The_reports_of_a_project_that_runs_are_left_to_the_run_and_those_of_others_are_taken_in()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        using var hold = new RunGate(Runs);
        var run = Engine.RunProjectsAsync(["web"]);
        await hold.ReachedAsync("web");
        _bench.WriteNow("/w/web/coverage/coverage-final.json");
        _bench.WriteNow("/w/tool/coverage.xml");
        _bench.Advance(750);
        await _bench.ToldAsync("output Loaded /w/tool/coverage.xml (1 file(s)).");
        hold.Open();
        await run.WaitAsync(Limits.Long);
        Assert.Equal(["/w/tool/coverage.xml.js", "/w/web/a.js"], Engine.Coverage.Files.Select(file => file.Path));

        // Its tool may still be writing for a moment.
        _bench.WriteNow("/w/web/coverage/lcov.info");
        _bench.Advance(1999);
        await _bench.SearchAgainAsync();
        Assert.DoesNotContain(_bench.Output, line => line.Contains("lcov"));
        _bench.Advance(1);
        _bench.WriteNow("/w/web/coverage/lcov.info");
        _bench.Advance(750);
        await _bench.ToldAsync("output Loaded /w/web/coverage/lcov.info (1 file(s)).");
        _bench.Advance(150);
        await Eventually.TrueAsync(() => Engine.Coverage.Files.Any(file => file.Path == "/w/web/coverage/lcov.info.js"));
        Assert.Equal(0, _bench.Clock.Waiting);
    }

    /// <summary>Holds runs up until it is opened, or they are cancelled.</summary>
    private sealed class RunGate : IDisposable
    {
        private readonly FakeRuns _runs;
        private readonly TaskCompletionSource _open = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public RunGate(FakeRuns runs)
        {
            _runs = runs;
            runs.OnRun = async run =>
            {
                await _open.Task.WaitAsync(run.Cancellation);
                run.Cover();
                return new RunOutcome(RunStatus.Ok);
            };
        }

        public Task ReachedAsync(string project) => Eventually.TrueAsync(() => _runs.Names.Contains(project));

        public void Open() => _open.TrySetResult();

        public void Dispose() => Open();
    }

    private sealed class RecordedProgress : IProgress<RunProgress>
    {
        private readonly ConcurrentQueue<RunProgress> _reports = new();
        private int _inside;

        public string[] Reports => _reports.Select(report => $"{report.Text} {report.Finished}/{report.Total}").ToArray();

        public int[] Finished => _reports.Select(report => report.Finished).ToArray();

        public ConcurrentQueue<string> Problems { get; } = new();

        public void Report(RunProgress value)
        {
            if (Interlocked.Increment(ref _inside) != 1) Problems.Enqueue($"during another one: {value}");
            if (!Thread.CurrentThread.IsThreadPoolThread) Problems.Enqueue($"on another thread: {value}");
            _reports.Enqueue(value);
            Interlocked.Decrement(ref _inside);
        }
    }

    private sealed class FailingProgress : IProgress<RunProgress>
    {
        public void Report(RunProgress value) => throw new InvalidOperationException("no luck");
    }
}
