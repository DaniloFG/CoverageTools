using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Runner;

public class BatchTests
{
    private static readonly RunOutcome Ok = new(RunStatus.Ok);

    [Fact]
    public async Task Runs_every_item_one_at_a_time_in_order()
    {
        var queue = new RunQueue();
        var runner = new HeldRuns();
        var log = new ConcurrentQueue<string>();
        var progress = new ProgressText(3);
        var done = Batch.RunAsync([Items.Full("a"), Items.Full("b"), Items.Full("c")], queue, runner.RunAsync, new BatchCallbacks
        {
            Started = item => log.Enqueue(progress.Start(item.Project.Name)),
            Ended = item => log.Enqueue(progress.End(item.Project.Name) ?? "-"),
        }, default);
        await runner.Started("a");
        await Waits.AWhile();
        Assert.Equal(["a"], runner.Names);
        runner.End("a", Ok);
        await runner.Started("b");
        runner.End("b", new RunOutcome(RunStatus.TestsFailed, "A step exited with code 1"));
        await runner.Started("c");
        runner.End("c", new RunOutcome(RunStatus.NoReport, Hint: "Install it."));

        var results = await done.Soon();
        Assert.Equal(["a", "b", "c"], results.Select(result => result.Item.Project.Name));
        Assert.Equal([RunStatus.Ok, RunStatus.TestsFailed, RunStatus.NoReport], results.Select(result => result.Outcome.Status));
        Assert.Equal(
            ["Running coverage: a (1/3)", "-", "Running coverage: b (2/3)", "-", "Running coverage: c (3/3)", "-"], log);
        Assert.False(queue.IsBusy);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancelling_stops_the_item_that_runs_and_never_starts_the_others(bool wholeQueue)
    {
        var queue = new RunQueue();
        var runner = new HeldRuns();
        var log = new ConcurrentQueue<string>();
        using var call = new CancellationTokenSource();
        var done = Batch.RunAsync([Items.Full("a"), Items.Full("b"), Items.Full("c")], queue, runner.RunAsync, new BatchCallbacks
        {
            Started = item => log.Enqueue($"start {item.Project.Name}"),
            Ended = item => log.Enqueue($"end {item.Project.Name}"),
            Settled = item => log.Enqueue($"settled {item.Project.Name}"),
        }, call.Token);
        await runner.Started("a");
        runner.End("a", Ok);
        await runner.Started("b");
        if (wholeQueue) queue.CancelAll();
        else call.Cancel();

        var results = await done.Soon();
        Assert.Equal([RunStatus.Ok, RunStatus.Cancelled, RunStatus.Cancelled], results.Select(result => result.Outcome.Status));
        Assert.Equal(["a", "b"], runner.Names);
        Assert.Equal(["end a", "end b", "settled a", "settled b", "settled c", "start a", "start b"], log.Order(StringComparer.Ordinal));
        Assert.Equal(["start a", "settled a", "end a", "start b"], log.Take(4));
        Assert.False(queue.IsBusy);
    }

    [Fact]
    public async Task Cancelling_one_call_leaves_alone_what_another_one_asked_for()
    {
        var queue = new RunQueue();
        var runner = new HeldRuns();
        using var call = new CancellationTokenSource();
        var first = Batch.RunAsync([Items.Full("a"), Items.Full("b")], queue, runner.RunAsync, new BatchCallbacks(), call.Token);
        var second = Batch.RunAsync([Items.Full("c"), Items.Full("d")], queue, runner.RunAsync, new BatchCallbacks(), default);
        await runner.Started("a");
        call.Cancel();
        Assert.All(await first.Soon(), result => Assert.Equal(RunStatus.Cancelled, result.Outcome.Status));
        await runner.Started("c");
        runner.End("c", Ok);
        await runner.Started("d");
        runner.End("d", Ok);
        Assert.All(await second.Soon(), result => Assert.Equal(Ok, result.Outcome));
        Assert.Equal(["a", "c", "d"], runner.Names);
    }

    [Fact]
    public async Task Two_batches_share_the_queue_and_the_second_waits_behind_all_of_the_first()
    {
        var queue = new RunQueue();
        var running = 0;
        var most = 0;
        var order = new ConcurrentQueue<string>();
        async Task<RunOutcome> RunAsync(RunItem item, CancellationToken token)
        {
            most = Math.Max(most, Interlocked.Increment(ref running));
            order.Enqueue(item.Project.Name);
            await Task.Delay(5, token);
            Interlocked.Decrement(ref running);
            return Ok;
        }
        var first = Batch.RunAsync([Items.Full("a"), Items.Full("b")], queue, RunAsync, new BatchCallbacks(), default);
        var second = Batch.RunAsync([Items.Full("a"), Items.Full("b")], queue, RunAsync, new BatchCallbacks(), default);
        await Task.WhenAll(first, second).Soon();
        Assert.Equal(1, most);
        Assert.Equal(["a", "b", "a", "b"], order);
    }

    [Fact]
    public async Task A_run_that_fails_is_a_spawn_error_of_its_item_only()
    {
        var results = await Batch.RunAsync(
            [Items.Full("a"), Items.Full("b"), Items.Full("c")], new RunQueue(),
            (item, _) => item.Project.Name switch
            {
                "a" => throw new InvalidOperationException("boom"),
                "b" => Task.FromException<RunOutcome>(new OperationCanceledException("nobody asked for it")),
                _ => Task.FromResult(Ok),
            },
            new BatchCallbacks(), default).Soon();
        Assert.Equal(
            [new RunOutcome(RunStatus.SpawnError, "boom"), new RunOutcome(RunStatus.SpawnError, "nobody asked for it"), Ok],
            results.Select(result => result.Outcome));
    }

    [Fact]
    public async Task A_run_that_answers_a_cancellation_with_an_exception_is_cancelled()
    {
        var queue = new RunQueue();
        var started = new TaskCompletionSource();
        var done = Batch.RunAsync(
            [Items.Full("a")], queue,
            async (_, token) =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, token);
                return Ok;
            },
            new BatchCallbacks(), default);
        await started.Task.Soon();
        queue.CancelAll();
        Assert.Equal(new RunOutcome(RunStatus.Cancelled), (await done.Soon())[0].Outcome);
    }

    [Fact]
    public async Task A_callback_that_fails_costs_no_item_its_end()
    {
        var settled = new ConcurrentQueue<string>();
        var ran = new ConcurrentQueue<string>();
        Task<RunOutcome> RunAsync(RunItem item, CancellationToken token)
        {
            ran.Enqueue(item.Project.Name);
            return Task.FromResult(Ok);
        }
        var results = await Batch.RunAsync([Items.Full("a"), Items.Full("b")], new RunQueue(), RunAsync, new BatchCallbacks
        {
            Started = item =>
            {
                if (item.Project.Name == "a") throw new InvalidOperationException("the progress is gone");
            },
            Ended = _ => throw new InvalidOperationException("still gone"),
            Settled = item =>
            {
                settled.Enqueue(item.Project.Name);
                throw new InvalidOperationException("gone too");
            },
        }, default).Soon();
        Assert.Equal([new RunOutcome(RunStatus.SpawnError, "the progress is gone"), Ok], results.Select(result => result.Outcome));
        Assert.Equal(["a", "b"], settled);
        Assert.Equal(["b"], ran);
    }

    [Fact]
    public async Task Calls_back_one_call_at_a_time_on_pool_threads()
    {
        var calling = 0;
        var calls = 0;
        var overlaps = 0;
        void OnCall(RunItem item)
        {
            if (Interlocked.Increment(ref calling) != 1 || !Thread.CurrentThread.IsThreadPoolThread) Interlocked.Increment(ref overlaps);
            Thread.Sleep(2);
            Interlocked.Decrement(ref calling);
            Interlocked.Increment(ref calls);
        }
        var items = Enumerable.Range(0, 20).Select(i => Items.Full($"p{i}")).ToArray();
        var queue = new RunQueue(new Everything());
        var callbacks = new BatchCallbacks { Started = OnCall, Ended = OnCall, Settled = OnCall };
        await Batch.RunAsync(items, queue, (_, _) => Task.FromResult(Ok), callbacks, default).Soon();
        Assert.Equal(0, overlaps);
        Assert.Equal(60, calls);
    }

    [Fact]
    public async Task Runs_items_together_but_never_two_dotnet_projects_nor_two_in_one_directory()
    {
        var runner = new HeldRuns();
        var web = Items.Node("web");
        var done = Batch.RunAsync(
            [Items.Full(Items.Dotnet("Api.Tests")), Items.Full(Items.Dotnet("Core.Tests", AdapterId.DotnetMtp)), Items.Full(web),
                Items.Partial(web, "/w/web/a.test.js"), Items.Full("jobs")],
            new RunQueue(new Everything()), runner.RunAsync, new BatchCallbacks(), default);
        await runner.Started("Api.Tests", "web", "jobs");
        await Waits.AWhile();
        Assert.Equal(3, runner.Names.Count);
        runner.End("Api.Tests", Ok);
        runner.End("web", Ok);
        await runner.Started("Core.Tests");
        await Waits.Until(() => runner.Names.Count == 5);
        Assert.Equal(["Core.Tests", "web"], runner.Names.Skip(3).Order(StringComparer.Ordinal));
        runner.End("Core.Tests", Ok);
        runner.End("web", Ok);
        runner.End("jobs", Ok);
        // In the order asked for, whatever order they ended in.
        Assert.Equal(["Api.Tests", "Core.Tests", "web", "web", "jobs"], (await done.Soon()).Select(result => result.Item.Project.Name));
    }

    [Fact]
    public async Task An_empty_batch_ends_at_once() =>
        Assert.Empty(await Batch.RunAsync([], new RunQueue(), (_, _) => Task.FromResult(Ok), new BatchCallbacks(), default).Soon());

    [Theory]
    [InlineData(RunMode.Parallel, 4, 12, 2)]
    [InlineData(RunMode.Parallel, 8, 12, 4)]
    [InlineData(RunMode.Sequential, 8, 12, 1)]
    [InlineData(RunMode.Parallel, 2, 12, 1)]
    [InlineData(RunMode.Parallel, 8, 2, 1)]
    public async Task Starts_as_many_as_the_mode_and_the_machine_allow(RunMode mode, int cores, int freeGib, int expected)
    {
        var machine = new Machine(cores, 16L << 30, (long)freeGib << 30);
        var queue = new RunQueue(new ParallelGovernor(() => new RunSettings(mode, 0), () => machine, _ => { }));
        var runner = new HeldRuns();
        var items = new[] { "a", "b", "c", "d" }.Select(Items.Full).ToArray();
        var done = Batch.RunAsync(items, queue, runner.RunAsync, new BatchCallbacks(), default);
        await Waits.Until(() => runner.Names.Count >= expected);
        await Waits.AWhile();
        var started = runner.Names;
        queue.CancelAll();
        await done.Soon();
        Assert.Equal(new[] { "a", "b", "c", "d" }.Take(expected), started.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Dotnet_projects_exclude_each_other_and_the_others_their_directory()
    {
        Assert.Equal("dotnet", Batch.ExclusiveKey(Items.Dotnet("Api.Tests")));
        Assert.Equal("dotnet", Batch.ExclusiveKey(Items.Dotnet("Web.Tests", AdapterId.DotnetMtp)));
        Assert.Equal("/w/web", Batch.ExclusiveKey(Items.Node("web")));
        Assert.Equal("/w/jobs", Batch.ExclusiveKey(Items.Node("jobs") with { Adapter = AdapterId.Python }));
    }

    [Fact]
    public void Merges_the_items_of_a_project_into_one()
    {
        var a = Items.Node("a");
        var b = Items.Node("b");
        string[] Merged(params RunItem[] items) => Items.Describe(Batch.MergeItems(items, PathRules.Posix));

        Assert.Equal(
            ["a: /w/a/t/x.test.js /w/a/t/z.test.js", "b: /w/b/y.test.js"],
            Merged(Items.Partial(a, "/w/a/t/x.test.js"), Items.Partial(b, "/w/b/y.test.js"), Items.Partial(a, "/w/a/t/z.test.js")));
        Assert.Equal(["a: /w/a/t"], Merged(Items.Partial(a, "/w/a/t/x.test.js"), Items.Partial(a, "/w/a/t"), Items.Partial(a, "/w/a/t")));
        Assert.Equal(
            ["a: /w/a/t /w/a/tt/x.test.js"], Merged(Items.Partial(a, "/w/a/t"), Items.Partial(a, "/w/a/tt/x.test.js")));
        Assert.Equal(["a: /w/a"], Merged(Items.Partial(a, "/w/a"), Items.Partial(a, "/w/a/..t/x.test.js")));
        Assert.Equal(["a: /"], Merged(Items.Partial(a, "/w/a/x.test.js", "/")));
        // A full run covers the partial ones.
        Assert.Equal(
            ["a: all", "b: /w/b/y.test.js"],
            Merged(Items.Partial(a, "/w/a/t/x.test.js"), Items.Full(a), Items.Partial(b, "/w/b/y.test.js")));
        Assert.Empty(Merged());
    }

    [Theory]
    [InlineData(@"C:\w\t\A.Test.js", @"C:\w\t\A.Test.js", @"c:\w\T\a.test.js")]
    [InlineData(@"C:\w\t", @"C:\w\t", @"C:\w\t\")]
    [InlineData(@"C:\w\t\", @"C:\w\t\", @"C:\w\t")]
    [InlineData(@"C:\w\T", @"c:\w\t\a.test.js", @"C:\w\T")]
    [InlineData(@"C:\w\T\", @"c:\w\t\a.test.js", @"C:\w\T\")]
    [InlineData(@"C:\w\t D:\w\t\a.test.js", @"C:\w\t", @"D:\w\t\a.test.js")]
    [InlineData(@"C:\", @"C:\w\t", @"C:\")]
    public void Two_spellings_of_a_path_on_Windows_are_one(string expected, params string[] paths) =>
        Assert.Equal("a: " + expected, Items.Describe(Batch.MergeItems([Items.Partial(Items.Node("a"), paths)], PathRules.Windows)[0]));

    [Fact]
    public void Merges_thousands_of_paths_in_no_time()
    {
        var a = Items.Node("a");
        var items = Enumerable.Range(0, 60_000).Select(i => Items.Partial(a, $"/w/a/dir{i % 100}/sub/t{i}.test.js"));
        var started = DateTime.UtcNow;
        var merged = Batch.MergeItems(items.Append(Items.Partial(a, "/w/a/dir7")), PathRules.Posix);
        Assert.Equal(60_000 - 600 + 1, Assert.Single(merged).Target.Paths.Count);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Claims_a_run_until_it_is_released()
    {
        var inFlight = new InFlight();
        var b = Items.Node("b");
        Assert.Equal(["a: all", "b: all"], Items.Describe(inFlight.Claim([Items.Full("a"), Items.Full("b"), Items.Full("a")])));
        Assert.Empty(inFlight.Claim([Items.Full("b")]));
        // Another target of a project is another run.
        Assert.Equal(["b: /w/b/x.js"], Items.Describe(inFlight.Claim([Items.Partial(b, "/w/b/x.js"), Items.Partial(b, "/w/b/x.js")])));
        Assert.Equal(["b: /w/b/y.js"], Items.Describe(inFlight.Claim([Items.Partial(b, "/w/b/y.js")])));
        Assert.Equal(["b: /w/b/x.js /w/b/y.js"], Items.Describe(inFlight.Claim([Items.Partial(b, "/w/b/x.js", "/w/b/y.js")])));

        inFlight.Release(Items.Full("b"));
        Assert.Equal(["b: all"], Items.Describe(inFlight.Claim([Items.Full("a"), Items.Full("b")])));
        Assert.Empty(inFlight.Claim([Items.Partial(b, "/w/b/x.js")]));
        inFlight.Release(Items.Partial(b, "/w/b/x.js"));
        Assert.Single(inFlight.Claim([Items.Partial(b, "/w/b/x.js")]));
    }

    [Fact]
    public async Task Gives_a_run_to_one_of_the_threads_that_claim_it()
    {
        var inFlight = new InFlight();
        var items = Enumerable.Range(0, 200).Select(i => Items.Full($"p{i}")).ToArray();
        var claimed = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => inFlight.Claim(items)))).Soon();
        Assert.Equal(200, claimed.Sum(list => list.Count));
        await Task.WhenAll(claimed.SelectMany(list => list).Select(item => Task.Run(() => inFlight.Release(item)))).Soon();
        Assert.Equal(200, inFlight.Claim(items).Count);
    }

    /// <summary>The same request while the first one is under way runs nothing twice, as the engine makes it.</summary>
    [Fact]
    public async Task Asking_twice_runs_each_project_once()
    {
        var queue = new RunQueue();
        var inFlight = new InFlight();
        var runner = new HeldRuns();
        Task<IReadOnlyList<RunResult>> Request(params RunItem[] items) =>
            Batch.RunAsync(inFlight.Claim(items), queue, runner.RunAsync, new BatchCallbacks { Settled = inFlight.Release }, default);

        var first = Request(Items.Full("a"), Items.Full("b"));
        Assert.Empty(await Request(Items.Full("a"), Items.Full("b")).Soon());
        await runner.Started("a");
        runner.End("a", Ok);
        await runner.Started("b");
        runner.End("b", Ok);
        await first.Soon();
        // Both have ended, so the same request runs them again.
        var again = Request(Items.Full("a"), Items.Full("b"));
        await Waits.Until(() => runner.Names.Count == 3);
        queue.CancelAll();
        await again.Soon();
        Assert.Equal(["a", "b", "a"], runner.Names);
        Assert.Equal(2, inFlight.Claim([Items.Full("a"), Items.Full("b")]).Count);
    }

    private sealed class Everything : IAdmission
    {
        public void Begin()
        {
        }

        public bool More(int running) => true;
    }

    /// <summary>Runs that go on until the test ends them; one that is cancelled ends at once.</summary>
    private sealed class HeldRuns
    {
        private readonly object _lock = new();
        private readonly List<(string Name, TaskCompletionSource<RunOutcome> End)> _runs = [];

        public IReadOnlyList<string> Names
        {
            get
            {
                lock (_lock) return _runs.Select(run => run.Name).ToArray();
            }
        }

        public async Task<RunOutcome> RunAsync(RunItem item, CancellationToken token)
        {
            if (token.IsCancellationRequested) return new RunOutcome(RunStatus.Cancelled);
            var end = new TaskCompletionSource<RunOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_lock) _runs.Add((item.Project.Name, end));
            using var registration = token.Register(() => end.TrySetResult(new RunOutcome(RunStatus.Cancelled)));
            return await end.Task;
        }

        public Task Started(params string[] names) => Waits.Until(() => names.All(Names.Contains));

        /// <summary>Ends the runs of this name that go on.</summary>
        public void End(string name, RunOutcome outcome)
        {
            TaskCompletionSource<RunOutcome>[] ends;
            lock (_lock) ends = _runs.Where(run => run.Name == name).Select(run => run.End).ToArray();
            foreach (var end in ends) end.TrySetResult(outcome);
        }
    }
}
