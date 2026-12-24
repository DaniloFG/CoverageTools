using System.Collections.Concurrent;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Runner;

public class RunQueueTests
{
    [Fact]
    public async Task Runs_jobs_one_at_a_time_in_order()
    {
        var jobs = new Jobs(new RunQueue());
        var all = new[] { jobs.Add("a"), jobs.Add("b"), jobs.Add("c") };
        await jobs.Started("a");
        jobs.Finish("b");
        await Waits.AWhile();
        Assert.Equal(["start a"], jobs.Log);

        jobs.Finish("a");
        await jobs.Started("c");
        Assert.Equal(["start a", "end a", "start b", "end b", "start c"], jobs.Log);
        jobs.Finish("c");
        Assert.Equal(["a", "b", "c"], await Task.WhenAll(all).Soon());
    }

    [Fact]
    public async Task A_job_that_fails_fails_its_own_task_and_the_next_still_runs()
    {
        var queue = new RunQueue();
        var thrown = queue.EnqueueAsync<string>(_ => throw new InvalidOperationException("at once"), null, default);
        var failed = queue.EnqueueAsync<string>(
            async _ =>
            {
                await Task.Yield();
                throw new InvalidOperationException("later");
            },
            null, default);
        var stopped = queue.EnqueueAsync<string>(token => Task.FromCanceled<string>(new CancellationToken(true)), null, default);
        var next = queue.EnqueueAsync(_ => Task.FromResult("next"), null, default);

        Assert.Equal("at once", (await Assert.ThrowsAsync<InvalidOperationException>(() => thrown.Soon())).Message);
        Assert.Equal("later", (await Assert.ThrowsAsync<InvalidOperationException>(() => failed.Soon())).Message);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopped.Soon());
        Assert.Equal("next", await next.Soon());
        Assert.False(queue.IsBusy);
    }

    [Fact]
    public async Task Is_busy_while_a_job_runs_or_waits_and_says_when_that_changes()
    {
        var queue = new RunQueue();
        var changes = new ConcurrentQueue<bool>();
        void OnChanged(object? sender, EventArgs e) => changes.Enqueue(queue.IsBusy);
        queue.BusyChanged += OnChanged;
        Assert.False(queue.IsBusy);

        var jobs = new Jobs(queue);
        var a = jobs.Add("a");
        var b = jobs.Add("b");
        Assert.True(queue.IsBusy);
        await jobs.Started("a");
        // Told before the first job starts.
        Assert.Equal([true], changes);
        jobs.Finish("a");
        await a.Soon();
        Assert.True(queue.IsBusy);
        jobs.Finish("b");
        await b.Soon();
        Assert.False(queue.IsBusy);
        await Waits.Until(() => changes.Count == 2);
        Assert.Equal([true, false], changes);

        queue.BusyChanged -= OnChanged;
        await queue.EnqueueAsync(_ => Task.FromResult(0), null, default).Soon();
        await Waits.AWhile();
        Assert.Equal([true, false], changes);
    }

    [Fact]
    public async Task Tells_every_listener_on_a_pool_thread_even_when_one_throws()
    {
        var queue = new RunQueue();
        var told = new ConcurrentQueue<bool>();
        queue.BusyChanged += (_, _) => throw new InvalidOperationException();
        queue.BusyChanged += (sender, _) => told.Enqueue(sender == queue && Thread.CurrentThread.IsThreadPoolThread);

        Assert.Equal(1, await queue.EnqueueAsync(_ => Task.FromResult(1), null, default).Soon());
        await Waits.Until(() => told.Count == 2);
        Assert.Equal([true, true], told);
        Assert.Equal(2, await queue.EnqueueAsync(_ => Task.FromResult(2), null, default).Soon());
    }

    [Fact]
    public async Task CancelAll_cancels_the_job_that_runs_and_calls_those_that_wait_with_a_cancelled_token()
    {
        var queue = new RunQueue();
        var started = new ConcurrentQueue<int>();
        var all = Enumerable.Range(0, 3).Select(i => queue.EnqueueAsync(UntilCancelled(i, started), null, default)).ToArray();
        await Waits.Until(() => started.Count == 1);
        queue.CancelAll();
        Assert.Equal(["cancelled 0", "cancelled 1", "cancelled 2"], await Task.WhenAll(all).Soon());
        Assert.Equal([0], started);
        Assert.False(queue.IsBusy);

        // The queue keeps working, with a token that is not cancelled.
        Assert.False(await queue.EnqueueAsync(token => Task.FromResult(token.IsCancellationRequested), null, default).Soon());
    }

    [Fact]
    public async Task CancelAll_cancels_every_running_job()
    {
        var queue = new RunQueue(new Admission { Admits = running => running < 2 });
        var started = new ConcurrentQueue<int>();
        var all = Enumerable.Range(0, 3).Select(i => queue.EnqueueAsync(UntilCancelled(i, started), null, default)).ToArray();
        await Waits.Until(() => started.Count == 2);
        queue.CancelAll();
        Assert.Equal(["cancelled 0", "cancelled 1", "cancelled 2"], await Task.WhenAll(all).Soon());
        Assert.Equal([0, 1], started.Order());
        Assert.False(queue.IsBusy);
    }

    [Fact]
    public async Task CancelAll_cancels_the_others_when_a_job_fails_to_stop()
    {
        var queue = new RunQueue(new Admission());
        var started = new ConcurrentQueue<int>();
        var bad = queue.EnqueueAsync(
            async token =>
            {
                using var registration = token.Register(() => throw new InvalidOperationException());
                started.Enqueue(-1);
                await Waits.Until(() => token.IsCancellationRequested);
                return "stopped";
            },
            null, default);
        var good = queue.EnqueueAsync(UntilCancelled(0, started), null, default);
        await Waits.Until(() => started.Count == 2);
        queue.CancelAll();
        Assert.Equal(["stopped", "cancelled 0"], await Task.WhenAll(bad, good).Soon());
    }

    [Fact]
    public async Task The_token_of_a_call_cancels_the_job_of_that_call_only()
    {
        var jobs = new Jobs(new RunQueue());
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var a = jobs.Add("a", token: first.Token);
        var b = jobs.Add("b", token: second.Token);
        var c = jobs.Add("c");
        await jobs.Started("a");

        // One that waits is called at once, while another one still runs.
        second.Cancel();
        Assert.Equal("b cancelled", await b.Soon());
        await Waits.AWhile();
        Assert.Equal(["start a"], jobs.Log);
        Assert.False(a.IsCompleted);
        Assert.False(c.IsCompleted);

        first.Cancel();
        Assert.Equal("a cancelled", await a.Soon());
        await jobs.Started("c");
        jobs.Finish("c");
        Assert.Equal("c", await c.Soon());
    }

    [Fact]
    public async Task Jobs_of_one_call_never_start_once_it_is_cancelled()
    {
        var queue = new RunQueue();
        using var call = new CancellationTokenSource();
        var started = new ConcurrentQueue<int>();
        var all = Enumerable.Range(0, 5).Select(i => queue.EnqueueAsync(UntilCancelled(i, started), null, call.Token)).ToArray();
        await Waits.Until(() => !started.IsEmpty);
        call.Cancel();
        Assert.Equal(Enumerable.Range(0, 5).Select(i => $"cancelled {i}"), await Task.WhenAll(all).Soon());
        Assert.Equal([0], started);
    }

    [Fact]
    public async Task A_job_that_starts_while_its_call_is_being_cancelled_is_told_so_from_the_start()
    {
        var queue = new RunQueue();
        var jobs = new Jobs(queue);
        var before = jobs.Add("before");
        await jobs.Started("before");
        using var call = new CancellationTokenSource();
        using var started = new ManualResetEventSlim();
        var next = queue.EnqueueAsync(
            token =>
            {
                var isTold = token.IsCancellationRequested;
                started.Set();
                return Task.FromResult(isTold);
            },
            null, call.Token);
        // A token calls the last one that registered first, so the queue does not know yet.
        using var registration = call.Token.Register(() =>
        {
            jobs.Finish("before");
            Assert.True(started.Wait(TimeSpan.FromSeconds(30)));
        });
        call.Cancel();
        Assert.True(await next.Soon());
        Assert.Equal("before", await before.Soon());
    }

    [Fact]
    public async Task A_call_that_is_cancelled_already_does_not_wait_for_the_others()
    {
        var queue = new RunQueue();
        var changes = 0;
        queue.BusyChanged += (_, _) => Interlocked.Increment(ref changes);
        var cancelled = new CancellationToken(true);
        Assert.True(await queue.EnqueueAsync(token => Task.FromResult(token.IsCancellationRequested), null, cancelled).Soon());
        await Waits.AWhile();
        Assert.Equal(0, changes);

        var jobs = new Jobs(queue);
        var a = jobs.Add("a");
        await jobs.Started("a");
        Assert.Equal("b cancelled", await jobs.Add("b", token: cancelled).Soon());
        jobs.Finish("a");
        Assert.Equal("a", await a.Soon());
    }

    [Fact]
    public async Task Is_idle_again_when_all_that_wait_are_cancelled()
    {
        var admission = new Admission { OnBegin = () => Thread.Sleep(20) };
        var queue = new RunQueue(admission);
        using var call = new CancellationTokenSource();
        var changes = new ConcurrentQueue<bool>();
        queue.BusyChanged += (_, _) => changes.Enqueue(queue.IsBusy);
        var only = queue.EnqueueAsync(token => Task.FromResult(token.IsCancellationRequested), null, call.Token);
        call.Cancel();
        await only.Soon();
        Assert.False(queue.IsBusy);
        await Waits.Until(() => changes.Count == 0 || !changes.Last());
    }

    [Fact]
    public async Task Runs_as_many_as_the_admission_allows_and_the_next_when_one_ends()
    {
        var asked = new ConcurrentQueue<int>();
        var queue = new RunQueue(new Admission
        {
            Admits = running =>
            {
                asked.Enqueue(running);
                return running < 2;
            },
        });
        var jobs = new Jobs(queue);
        var all = new[] { "a", "b", "c", "d" }.Select(name => jobs.Add(name)).ToArray();
        await jobs.Started("a", "b");
        await Waits.AWhile();
        Assert.Equal(["start a", "start b"], jobs.Log.Order());

        jobs.Finish("a");
        await jobs.Started("c");
        await Waits.AWhile();
        Assert.DoesNotContain("start d", jobs.Log);
        jobs.Finish("b");
        jobs.Finish("c");
        await jobs.Started("d");
        Assert.True(queue.IsBusy);
        jobs.Finish("d");
        Assert.Equal(["a", "b", "c", "d"], await Task.WhenAll(all).Soon());
        Assert.False(queue.IsBusy);
        // Whether the first job may start is not a question: one always runs.
        Assert.DoesNotContain(0, asked);
    }

    [Fact]
    public async Task What_happens_while_the_admission_is_asked_is_not_missed()
    {
        using var call = new CancellationTokenSource();
        var changes = new ConcurrentQueue<bool>();
        Action emptyTheQueue = () => { };
        var queue = new RunQueue(new Admission
        {
            Admits = _ =>
            {
                emptyTheQueue();
                return false;
            },
        });
        queue.BusyChanged += (_, _) => changes.Enqueue(queue.IsBusy);
        var jobs = new Jobs(queue);
        emptyTheQueue = () =>
        {
            call.Cancel();
            jobs.Finish("a");
            SpinWait.SpinUntil(() => !queue.IsBusy, TimeSpan.FromSeconds(30));
        };
        var a = jobs.Add("a");
        await jobs.Started("a");
        Assert.Equal("b cancelled", await jobs.Add("b", token: call.Token).Soon());
        Assert.Equal("a", await a.Soon());
        await Waits.Until(() => changes.Count == 2);
        Assert.Equal([true, false], changes);
    }

    [Fact]
    public async Task Tells_the_admission_each_time_it_leaves_idle_before_the_first_job_starts()
    {
        var log = new ConcurrentQueue<string>();
        var queue = new RunQueue(new Admission { OnBegin = () => log.Enqueue("begin") });
        Task Add(string name) => queue.EnqueueAsync(
            _ =>
            {
                log.Enqueue(name);
                return Task.FromResult(name);
            },
            "one at a time", default);
        await Task.WhenAll(Add("a"), Add("b")).Soon();
        await Add("c").Soon();
        Assert.Equal(["begin", "a", "b", "begin", "c"], log);
    }

    [Fact]
    public async Task Never_runs_jobs_with_the_same_key_together_but_starts_a_later_one_with_another_key()
    {
        var jobs = new Jobs(new RunQueue(new Admission()));
        var all = new[] { jobs.Add("net1", "dotnet"), jobs.Add("net2", "dotnet"), jobs.Add("web", "/w/web"), jobs.Add("free") };
        await jobs.Started("net1", "web", "free");
        jobs.Finish("web");
        await all[2].Soon();
        await Waits.AWhile();
        Assert.DoesNotContain("start net2", jobs.Log);
        jobs.Finish("net1");
        await jobs.Started("net2");
        jobs.Finish("net2");
        jobs.Finish("free");
        await Task.WhenAll(all).Soon();
    }

    [Fact]
    public async Task An_admission_that_throws_means_one_job_at_a_time()
    {
        var queue = new RunQueue(new Admission
        {
            OnBegin = () => throw new InvalidOperationException("begin"),
            Admits = _ => throw new InvalidOperationException("more"),
        });
        var jobs = new Jobs(queue);
        var all = new[] { jobs.Add("a"), jobs.Add("b") };
        await jobs.Started("a");
        await Waits.AWhile();
        Assert.Equal(["start a"], jobs.Log);
        jobs.Finish("a");
        await jobs.Started("b");
        jobs.Finish("b");
        await Task.WhenAll(all).Soon();
    }

    [Fact]
    public async Task Runs_jobs_on_pool_threads_and_never_on_the_one_that_asks()
    {
        var queue = new RunQueue(new Admission());
        using var gate = new ManualResetEventSlim();
        var threads = new ConcurrentQueue<Thread>();
        Task<int> Blocking() => queue.EnqueueAsync(
            _ =>
            {
                threads.Enqueue(Thread.CurrentThread);
                gate.Wait(TimeSpan.FromSeconds(30));
                return Task.FromResult(0);
            },
            null, default);

        // Asked for on a thread of its own: neither the caller nor the queue waits for the part of a job before its first await.
        var asked = Task.Factory.StartNew(
            () => new[] { Blocking(), Blocking() }, default, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var all = await asked.Soon();
        await Waits.Until(() => threads.Count == 2);
        gate.Set();
        await Task.WhenAll(all).Soon();
        Assert.All(threads, thread => Assert.True(thread.IsThreadPoolThread));
    }

    [Fact]
    public async Task Calls_the_outside_under_no_lock()
    {
        RunQueue? queue = null;
        var answers = new ConcurrentQueue<bool>();
        // From another thread, as one that already has a lock may take it again.
        void Use() => answers.Enqueue(Task.Run(() => queue!.IsBusy).Wait(TimeSpan.FromSeconds(10)));
        queue = new RunQueue(new Admission
        {
            OnBegin = Use,
            Admits = _ =>
            {
                Use();
                return true;
            },
        });
        queue.BusyChanged += (_, _) => Use();
        var jobs = new Jobs(queue);
        var all = new[] { jobs.Add("a"), jobs.Add("b") };
        await jobs.Started("a", "b");
        jobs.Finish("a");
        jobs.Finish("b");
        await Task.WhenAll(all).Soon();
        await Waits.Until(() => answers.Count >= 4);
        Assert.DoesNotContain(false, answers);
    }

    [Fact]
    public async Task Keeps_its_promises_with_many_threads_at_once()
    {
        const int Limit = 3;
        var asking = 0;
        var overlaps = 0;
        var queue = new RunQueue(new Admission
        {
            Admits = running =>
            {
                if (Interlocked.Increment(ref asking) != 1) Interlocked.Increment(ref overlaps);
                Thread.SpinWait(50);
                Interlocked.Decrement(ref asking);
                return running < Limit;
            },
        });
        var running = 0;
        var byKey = new int[4];
        var tooMany = 0;
        async Task<int> CountAsync(int number, CancellationToken token)
        {
            if (token.IsCancellationRequested) return -1;
            if (Interlocked.Increment(ref running) > Limit) Interlocked.Increment(ref tooMany);
            if (Interlocked.Increment(ref byKey[number % 4]) > 1) Interlocked.Increment(ref tooMany);
            await Task.Yield();
            Interlocked.Decrement(ref byKey[number % 4]);
            Interlocked.Decrement(ref running);
            return number;
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(thread => Task.Run(async () =>
        {
            var random = new Random(thread);
            var tasks = new List<Task<(int Given, int Got)>>();
            for (var i = 0; i < 150; i++)
            {
                var number = thread * 1000 + i;
                using var call = new CancellationTokenSource();
                var task = queue.EnqueueAsync(token => CountAsync(number, token), $"key {number % 4}", call.Token);
                if (random.Next(4) == 0) call.Cancel();
                tasks.Add(Task.Run(async () => (number, await task)));
                if (random.Next(10) == 0) await Task.Yield();
            }
            return await Task.WhenAll(tasks);
        }))).Soon();

        Assert.All(results.SelectMany(all => all), pair => Assert.True(pair.Got == pair.Given || pair.Got == -1));
        Assert.Equal(0, tooMany);
        Assert.Equal(0, overlaps);
        Assert.False(queue.IsBusy);
    }

    /// <summary>A job that runs until it is cancelled, and does nothing when it already is.</summary>
    private static Func<CancellationToken, Task<string>> UntilCancelled(int number, ConcurrentQueue<int> started) => async token =>
    {
        if (token.IsCancellationRequested) return $"cancelled {number}";
        started.Enqueue(number);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = token.Register(cancelled.SetResult);
        await cancelled.Task;
        return $"cancelled {number}";
    };

    private sealed class Admission : IAdmission
    {
        public Action? OnBegin { get; init; }

        public Func<int, bool> Admits { get; init; } = _ => true;

        public void Begin() => OnBegin?.Invoke();

        public bool More(int running) => Admits(running);
    }

    /// <summary>Jobs that run until the test finishes them, and log when they start and end.</summary>
    private sealed class Jobs(RunQueue queue)
    {
        private readonly ConcurrentDictionary<string, TaskCompletionSource> _gates = new();
        private readonly ConcurrentQueue<string> _log = new();

        public IReadOnlyList<string> Log => _log.ToArray();

        public Task<string> Add(string name, string? exclusive = null, CancellationToken token = default) => queue.EnqueueAsync(
            async cancelled =>
            {
                if (cancelled.IsCancellationRequested) return $"{name} cancelled";
                _log.Enqueue($"start {name}");
                using var registration = cancelled.Register(() => Finish(name));
                await Gate(name).Task;
                _log.Enqueue($"end {name}");
                return cancelled.IsCancellationRequested ? $"{name} cancelled" : name;
            },
            exclusive, token);

        public void Finish(string name) => Gate(name).TrySetResult();

        public Task Started(params string[] names) => Waits.Until(() => names.All(name => _log.Contains($"start {name}")));

        private TaskCompletionSource Gate(string name) =>
            _gates.GetOrAdd(name, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
    }
}
