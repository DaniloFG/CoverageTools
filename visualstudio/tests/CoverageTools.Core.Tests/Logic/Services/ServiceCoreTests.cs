using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.Options;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.Core.Tests.Logic.Services;

public class ServiceCoreTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private static readonly Notice Failure = new(NoticeSeverity.Error, "Coverage failed for Api.Tests (no-report).", ShowOutput: true);
    private static readonly Notice BuildMeanwhile = new(
        NoticeSeverity.Warning,
        "A build began during this run, and both can write to the same files. If the run failed or its numbers look wrong, run coverage again.");
    private static readonly WorkspaceRoots Solution = WorkspaceRoots.ForSolution("/w/App.sln", ["/w/a/a.csproj", "/lib/b/b.csproj"], PathRules.Posix);

    private readonly Journal _journal = new();
    private readonly List<string> _log = [];
    private readonly List<StateParts> _told = [];
    private readonly PickedProjects _picked = new();
    private readonly FakeEngine _engine;
    private readonly FakeHost _host;
    private Func<ProjectPickerRequest, ProjectChoice?> _answer = _ => throw new InvalidOperationException("Nobody should be asked.");
    private FakePicker? _picker;
    private StateStore _state = null!;

    public ServiceCoreTests() => (_engine, _host) = (new FakeEngine(_journal), new FakeHost(_journal));

    [Fact]
    public void News_of_the_engine_become_the_state() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        var coverage = new CoverageSnapshot(1, [], []);

        // The main thread is held meanwhile, or it could tell the first of them before the last one is there.
        var news = Task.Run(() =>
        {
            _engine.Find("a");
            _engine.Cover(coverage);
            _engine.SetBusy(true);
            _engine.TellBusy();
            _engine.Raise(Failure);
            _engine.Write("Watching for coverage reports.");
        });
        Assert.True(news.Wait(Limit));
        await SettleAsync(factory);

        Assert.Same(_engine.Discovery, _state.Current.Discovery);
        Assert.Same(coverage, _state.Current.Coverage);
        Assert.True(_state.Current.IsRunning);
        Assert.Equal([Failure], _state.Current.Notices);
        Assert.Equal(["Watching for coverage reports."], _log);
        Assert.Equal([StateParts.Discovery | StateParts.Coverage | StateParts.Running | StateParts.Notices], _told);
        Assert.Empty(_journal.Lines);
    });

    [Fact]
    public void Opens_and_closes_what_Visual_Studio_does() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);

        core.Open(Solution);
        Assert.Equal([new NamedFolder("w", "/w"), new NamedFolder("b", "/lib/b")], _state.Current.Folders);
        Assert.Equal("/w/App.sln", core.Place);

        core.Open(null);
        Assert.Null(core.Place);
        Assert.Empty(_state.Current.Folders);
        Assert.Equal(["Open /w/App.sln", "Close"], _journal.Lines);
        await SettleAsync(factory);
    });

    [Fact]
    public void Another_solution_begins_without_the_coverage_and_the_runs_of_the_last_one() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        core.Open(Solution);
        core.Open(WorkspaceRoots.ForSolution("/w/App.sln", ["/w/a/a.csproj"], PathRules.Posix));
        Assert.Equal(["Open /w/App.sln", "Open /w/App.sln"], _journal.Lines);

        _host.Prepare = (_, cancellationToken) => Task.Delay(Timeout.Infinite, cancellationToken);
        var run = core.RunAllAsync();
        await UntilAsync(() => _journal.Lines.Contains("Prepare"));

        // Visual Studio closes one and opens the next in one go.
        core.Open(WorkspaceRoots.ForSolution("/w/Other.sln", ["/w/a/a.csproj"], PathRules.Posix));

        await run.WaitAsync(Limit);
        Assert.Equal(["Close", "Open /w/Other.sln"], _journal.Lines.Where(line => line.StartsWith("Close") || line.Contains("Other")));
        Assert.DoesNotContain("RunAll", _journal.Lines);
        Assert.Empty(_state.Current.Notices);
        Assert.False(_state.Current.IsRunning);
    });

    [Fact]
    public void Notices_go_away_with_the_solution_they_are_about() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        core.Open(Solution);
        _engine.Raise(Failure);
        core.Open(WorkspaceRoots.ForSolution("/w/App.sln", ["/w/a/a.csproj"], PathRules.Posix));
        Assert.Equal([Failure], _state.Current.Notices);

        core.Open(WorkspaceRoots.ForFolder("/other", PathRules.Posix));
        Assert.Empty(_state.Current.Notices);

        _engine.Raise(Failure);
        core.Open(null);
        Assert.Empty(_state.Current.Notices);
        await SettleAsync(factory);
    });

    [Fact]
    public void Options_reach_the_engine_when_they_are_others_and_the_marks_the_state() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        var options = ExtensionOptions.Default;

        core.Configure(options);
        core.Configure(options with { ShowMarks = false, ShowBackgrounds = true });
        Assert.False(_state.Current.AreMarksShown);
        Assert.False(_state.Current.AreBackgroundsShown);
        core.Configure(options with { ShowBackgrounds = true });
        Assert.True(_state.Current.AreMarksShown);
        Assert.True(_state.Current.AreBackgroundsShown);
        core.Configure(options with { Engine = new EngineSettings(new Settings(), new RunSettings(RunMode.Parallel, 3)) });

        Assert.Equal(["Configure Sequential 0", "Configure Parallel 3"], _journal.Lines);
        await SettleAsync(factory);
    });

    [Fact]
    public void A_run_is_prepared_shown_and_passed_on() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _engine.Raise(Failure);
        // Until it is seen here: with nothing to wait for, the run may end before this thread goes on.
        var seen = new TaskCompletionSource();
        _host.Prepare = async (progress, _) =>
        {
            await seen.Task;
            progress.Report(new RunProgress("Waiting for the build", 0, 0));
        };
        _engine.Run = (progress, _) =>
        {
            progress.Report(new RunProgress("Running coverage: a", 0, 1));
            return Task.CompletedTask;
        };

        var run = core.RunAllAsync();
        Assert.True(_state.Current.IsRunning);
        Assert.Empty(_state.Current.Notices);
        seen.SetResult();
        await run.WaitAsync(Limit);

        Assert.False(_state.Current.IsRunning);
        Assert.Equal(
            ["ShowRun", "Prepare", "Progress Waiting for the build", "RunAll", "Progress Running coverage: a", "End of display"], _journal.Lines);
        await SettleAsync(factory);
        Assert.Empty(_log);
    });

    [Fact]
    public void Runs_what_is_at_paths() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);

        await core.RunPathsAsync(["/w/a", "/w/b/x.test.js"]).WaitAsync(Limit);

        Assert.Contains("RunPaths /w/a /w/b/x.test.js", _journal.Lines);
    });

    [Fact]
    public void Nothing_of_a_run_happens_on_the_thread_that_asks_for_it() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        var here = Environment.CurrentManagedThreadId;
        var threads = new List<int>();
        _host.Prepare = (_, _) => Note();
        _engine.Run = (_, _) => Note();

        await core.RunAllAsync().WaitAsync(Limit);

        Assert.Equal(2, threads.Count);
        Assert.DoesNotContain(here, threads);

        Task Note()
        {
            threads.Add(Environment.CurrentManagedThreadId);
            return Task.CompletedTask;
        }
    });

    [Fact]
    public void Is_running_until_the_last_run_ends_however_the_engine_orders_its_news() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        var ends = new[] { new TaskCompletionSource(), new TaskCompletionSource() };
        var started = 0;
        _engine.Run = (_, _) => ends[Interlocked.Increment(ref started) - 1].Task;

        var first = core.RunAllAsync();
        var second = core.RunAllAsync();
        await UntilAsync(() => started == 2);
        _engine.SetBusy(true);
        _engine.TellBusy();
        // The engine is through before the tasks of the runs end.
        _engine.SetBusy(false);
        _engine.TellBusy();
        Assert.True(_state.Current.IsRunning);

        ends[0].SetResult();
        ends[1].SetResult();
        await Task.WhenAll(first, second).WaitAsync(Limit);
        Assert.False(_state.Current.IsRunning);

        // And here it is told only after they do.
        _engine.Run = (_, _) =>
        {
            _engine.SetBusy(true);
            _engine.TellBusy();
            return Task.CompletedTask;
        };
        await core.RunAllAsync().WaitAsync(Limit);
        Assert.True(_state.Current.IsRunning);
        _engine.SetBusy(false);
        _engine.TellBusy();
        Assert.False(_state.Current.IsRunning);
        await SettleAsync(factory);
    });

    [Fact]
    public void The_window_comes_in_sight_when_a_run_leaves_something_to_tell() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        await core.RunAllAsync().WaitAsync(Limit);
        Assert.DoesNotContain("RevealWindow", _journal.Lines);

        _engine.Run = (_, _) =>
        {
            _engine.Raise(Failure);
            return Task.CompletedTask;
        };
        await core.RunAllAsync().WaitAsync(Limit);

        Assert.Equal("RevealWindow", _journal.Lines[^1]);
        Assert.Equal([Failure], _state.Current.Notices);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_window_comes_in_sight_for_a_run_that_was_stopped_after_a_failure_too(bool isStoppedWhereItIsShown) => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        core.Open(Solution);
        _engine.Run = (_, token) => FailAndGoOnAsync(token);
        var run = core.RunAllAsync();
        await UntilAsync(() => _state.Current.Notices.Count > 0);

        if (isStoppedWhereItIsShown) _host.Displays[0].Cancel();
        else core.Stop();
        await run.WaitAsync(Limit);

        Assert.Equal("RevealWindow", _journal.Lines[^1]);
        Assert.Equal([Failure], _state.Current.Notices);
        Assert.Empty(_log);
    });

    [Theory]
    [InlineData(null)]
    [InlineData("/other")]
    public void No_window_comes_in_sight_for_a_run_whose_solution_was_closed(string? next) => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        core.Open(Solution);
        _engine.Run = (_, token) => FailAndGoOnAsync(token);
        var run = core.RunAllAsync();
        await UntilAsync(() => _state.Current.Notices.Count > 0);

        // On a pool thread, the run ends within the call: before its notices are taken away.
        await Task.Run(() => core.Open(next is null ? null : WorkspaceRoots.ForFolder(next, PathRules.Posix)));
        await run.WaitAsync(Limit);

        Assert.DoesNotContain("RevealWindow", _journal.Lines);
        Assert.Empty(_state.Current.Notices);
        Assert.Empty(_log);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tells_of_a_build_that_began_during_a_run_as_even_one_that_ends_well_may_have_wrong_numbers(bool endsWell) => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _engine.Run = (_, _) =>
        {
            if (!endsWell) _engine.Raise(Failure);
            _host.Builds++;
            return Task.CompletedTask;
        };

        await core.RunAllAsync().WaitAsync(Limit);

        Assert.Equal(endsWell ? [BuildMeanwhile] : [Failure, BuildMeanwhile], _state.Current.Notices);
        Assert.Equal("RevealWindow", _journal.Lines[^1]);
    });

    [Fact]
    public void A_build_that_a_run_waited_for_or_that_began_after_it_is_in_nobody_s_way() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _host.Prepare = (_, _) =>
        {
            _host.Builds++;
            return Task.CompletedTask;
        };

        await core.RunAllAsync().WaitAsync(Limit);
        _host.Builds++;
        await core.RunAllAsync().WaitAsync(Limit);

        Assert.Empty(_state.Current.Notices);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Of_a_run_that_was_stopped_a_build_explains_only_the_failures(bool hasFailed) => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        var isRunning = false;
        _engine.Run = (_, token) =>
        {
            if (hasFailed) _engine.Raise(Failure);
            _host.Builds++;
            isRunning = true;
            return UntilCancelledAsync(token);
        };
        var run = core.RunAllAsync();
        await UntilAsync(() => isRunning);

        core.Stop();
        await run.WaitAsync(Limit);

        Assert.Equal(hasFailed ? [Failure, BuildMeanwhile] : [], _state.Current.Notices);
    });

    [Fact]
    public void Cancelling_a_run_where_it_is_shown_leaves_the_others() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        var tokens = new List<CancellationToken>();
        _engine.Run = (_, token) =>
        {
            lock (tokens) tokens.Add(token);
            return UntilCancelledAsync(token);
        };

        var first = core.RunAllAsync();
        await UntilAsync(() => Count(tokens) == 1);
        var second = core.RunPathsAsync(["/w/b"]);
        await UntilAsync(() => Count(tokens) == 2);
        _host.Displays[0].Cancel();
        await first.WaitAsync(Limit);

        Assert.False(tokens[1].IsCancellationRequested);
        Assert.True(_state.Current.IsRunning);
        Assert.DoesNotContain("CancelRuns", _journal.Lines);

        core.Stop();
        await second.WaitAsync(Limit);
        Assert.Contains("CancelRuns", _journal.Lines);
        Assert.False(_state.Current.IsRunning);
        Assert.Empty(_state.Current.Notices);
        Assert.Empty(_log);
    });

    [Fact]
    public void Stop_ends_a_run_that_is_still_being_prepared_and_not_the_next_one() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        var isPreparing = false;
        _host.Prepare = (_, token) =>
        {
            isPreparing = true;
            return Task.Delay(Timeout.Infinite, token);
        };
        var stopped = core.RunAllAsync();
        await UntilAsync(() => isPreparing);

        core.Stop();
        await stopped.WaitAsync(Limit);
        Assert.DoesNotContain("RunAll", _journal.Lines);
        Assert.Empty(_state.Current.Notices);
        Assert.Equal("End of display", _journal.Lines[^1]);

        _host.Prepare = (_, token) =>
        {
            token.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        };
        await core.RunAllAsync().WaitAsync(Limit);
        Assert.Contains("RunAll", _journal.Lines);
    });

    [Fact]
    public void A_run_that_cannot_start_is_a_notice_with_the_details_in_the_output() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _host.Prepare = (_, _) => throw new InvalidOperationException("The service is gone.");

        await core.RunAllAsync().WaitAsync(Limit);

        Assert.Equal([new Notice(NoticeSeverity.Error, "Could not run coverage: The service is gone.", ShowOutput: true)], _state.Current.Notices);
        Assert.Contains(nameof(InvalidOperationException), Assert.Single(_log));
        Assert.False(_state.Current.IsRunning);
        Assert.Equal(["ShowRun", "Prepare", "End of display", "RevealWindow"], _journal.Lines);
    });

    [Fact]
    public void A_cancellation_nobody_asked_for_is_a_failure() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _host.Prepare = (_, _) => throw new OperationCanceledException("Something else was cancelled.");

        await core.RunAllAsync().WaitAsync(Limit);

        Assert.Equal("Could not run coverage: Something else was cancelled.", Assert.Single(_state.Current.Notices).Text);
    });

    [Theory]
    [InlineData]
    [InlineData("a")]
    public void With_nothing_to_choose_from_everything_runs(params string[] projects) => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _engine.Find(projects);

        await core.ChooseProjectsAsync().WaitAsync(Limit);

        Assert.Contains("RunAll", _journal.Lines);
    });

    [Fact]
    public void Asks_on_the_main_thread_and_runs_what_is_chosen() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        var here = Environment.CurrentManagedThreadId;
        core.Open(Solution);
        _engine.Find("a", "b", "c");
        _engine.RunSettings = new RunSettings(RunMode.Parallel, 0);
        _picked.Remember("/w/App.sln", ["project:/w/c"]);
        _answer = request =>
        {
            Assert.Equal(here, Environment.CurrentManagedThreadId);
            Assert.Equal(["a", "b", "c"], request.Projects.Select(project => project.Name));
            Assert.Equal(_state.Current.Folders, request.Folders);
            Assert.Equal(["project:/w/c"], request.Remembered);
            Assert.Equal(RunMode.Parallel, request.Mode);
            return new ProjectChoice(["project:/w/a", "project:/w/b"], request.Mode);
        };

        await Task.Run(core.ChooseProjectsAsync).WaitAsync(Limit);

        Assert.Empty(_log);
        Assert.Equal(
            ["Open /w/App.sln", "ShowRun", "Prepare", "RunProjects project:/w/a project:/w/b as it is", "End of display"], _journal.Lines);
        Assert.Equal(["project:/w/a", "project:/w/b"], _picked.Of("/w/App.sln"));
    });

    [Fact]
    public void Choosing_everything_is_not_remembered() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        core.Open(Solution);
        _engine.Find("a", "b");
        _picked.Remember("/w/App.sln", ["project:/w/b"]);
        _answer = request => new ProjectChoice(["project:/w/a", "project:/w/b"], request.Mode);

        await core.ChooseProjectsAsync().WaitAsync(Limit);

        Assert.Contains("RunProjects project:/w/a project:/w/b as it is", _journal.Lines);
        Assert.Equal(["project:/w/b"], _picked.Of("/w/App.sln"));
    });

    [Fact]
    public void A_mode_changed_in_the_picker_is_kept_and_then_run_with() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _engine.Find("a", "b");
        _answer = _ => new ProjectChoice(["project:/w/a"], RunMode.Parallel);

        await core.ChooseProjectsAsync().WaitAsync(Limit);

        Assert.Equal(["SaveRunMode Parallel", "ShowRun", "Prepare", "RunProjects project:/w/a Parallel", "End of display"], _journal.Lines);
    });

    [Fact]
    public void A_mode_that_cannot_be_kept_is_run_with_all_the_same() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _engine.Find("a", "b");
        _answer = _ => new ProjectChoice(["project:/w/a"], RunMode.Parallel);
        _host.SaveMode = _ => throw new IOException("The settings are locked.");

        await core.ChooseProjectsAsync().WaitAsync(Limit);

        Assert.Contains("RunProjects project:/w/a Parallel", _journal.Lines);
        Assert.Contains("The settings are locked.", Assert.Single(_log));
    });

    [Fact]
    public void Dismissing_the_picker_changes_nothing() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _engine.Find("a", "b");
        _engine.Raise(Failure);
        _answer = _ => null;

        await core.ChooseProjectsAsync().WaitAsync(Limit);

        Assert.Empty(_journal.Lines);
        Assert.Equal([Failure], _state.Current.Notices);
        Assert.False(_state.Current.IsRunning);
    });

    [Fact]
    public void Waits_for_the_projects_and_asks_once_however_often_it_is_asked_to() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        var found = new TaskCompletionSource();
        _engine.Ready = found.Task;
        _answer = request => new ProjectChoice([request.Projects[0].Key], request.Mode);

        var first = core.ChooseProjectsAsync();
        var second = core.ChooseProjectsAsync();
        await second.WaitAsync(Limit);
        Assert.False(first.IsCompleted);
        _engine.Find("a", "b");
        found.SetResult();
        await first.WaitAsync(Limit);
        Assert.Single(_picker!.Requests);

        await core.ChooseProjectsAsync().WaitAsync(Limit);
        Assert.Equal(2, _picker.Requests.Count);
    });

    [Fact]
    public void A_second_request_while_the_picker_is_open_is_dropped() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _engine.Find("a", "b");
        Task? inside = null;
        _answer = _ =>
        {
            // The dialog lets messages through, and the command comes with one.
            if (_picker!.Requests.Count == 1) inside = core.ChooseProjectsAsync();
            return null;
        };

        await core.ChooseProjectsAsync().WaitAsync(Limit);
        await inside!.WaitAsync(Limit);

        Assert.Single(_picker!.Requests);
    });

    [Fact]
    public void Stop_ends_the_wait_for_the_projects() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _engine.Ready = new TaskCompletionSource().Task;
        var choosing = core.ChooseProjectsAsync();

        core.Stop();
        await choosing.WaitAsync(Limit);

        Assert.Empty(_state.Current.Notices);
        Assert.Equal(["CancelRuns"], _journal.Lines);
    });

    [Fact]
    public void A_picker_that_fails_is_a_notice() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _engine.Find("a", "b");
        _answer = _ => throw new InvalidOperationException("No window.");

        await core.ChooseProjectsAsync().WaitAsync(Limit);

        Assert.Equal("Could not run coverage: No window.", Assert.Single(_state.Current.Notices).Text);
        Assert.DoesNotContain("Prepare", _journal.Lines);
    });

    [Fact]
    public void Forgets_and_asks_the_engine() => MainThread.Run(async factory =>
    {
        using var core = Core(factory);
        _engine.Find("a");

        core.Clear();

        Assert.Equal(["Clear"], _journal.Lines);
        Assert.True(core.IsRunnable("/w/a"));
        Assert.False(core.IsRunnable("/w/b"));
        await SettleAsync(factory);
    });

    [Fact]
    public void Closing_in_the_middle_of_a_run_cancels_it_and_lets_go_of_everything() => MainThread.Run(async factory =>
    {
        var core = Core(factory);
        CancellationToken given = default;
        _engine.Run = (_, token) =>
        {
            given = token;
            return UntilCancelledAsync(token);
        };
        var run = core.RunAllAsync();
        await UntilAsync(() => given.CanBeCanceled);

        core.Dispose();
        core.Dispose();

        Assert.True(given.IsCancellationRequested);
        Assert.Equal(1, _journal.Lines.Count(line => line == "Dispose engine"));
        Assert.False(_engine.HasListeners);
        await run.WaitAsync(Limit);
        Assert.DoesNotContain("RevealWindow", _journal.Lines);

        var before = _journal.Lines.Count;
        await Task.WhenAll(core.RunAllAsync(), core.RunPathsAsync(["/w"]), core.ChooseProjectsAsync()).WaitAsync(Limit);
        core.Open(Solution);
        core.Configure(ExtensionOptions.Default);
        core.Stop();
        core.Clear();
        Assert.Equal(before, _journal.Lines.Count);
        Assert.Empty(_log);
    });

    [Fact]
    public void Closing_while_the_run_is_prepared_ends_it_there() => MainThread.Run(async factory =>
    {
        var core = Core(factory);
        var isPreparing = false;
        _host.Prepare = (_, token) =>
        {
            isPreparing = true;
            return Task.Delay(Timeout.Infinite, token);
        };
        var run = core.RunAllAsync();
        await UntilAsync(() => isPreparing);

        core.Dispose();
        await run.WaitAsync(Limit);

        Assert.DoesNotContain("RunAll", _journal.Lines);
        Assert.Empty(_log);
    });

    private ServiceCore Core(JoinableTaskFactory factory)
    {
        _state = new StateStore(factory, this, Log);
        _state.Changed += (_, change) => _told.Add(change.Parts);
        _picker = new FakePicker(request => _answer(request));
        return new ServiceCore(factory, _state, _engine, _host, new Lazy<IProjectPicker>(() => _picker), _picked, Log);
    }

    private void Log(string line)
    {
        lock (_log) _log.Add(line);
    }

    private static int Count<T>(List<T> list)
    {
        lock (list) return list.Count;
    }

    /// <summary>One project fails, and the next one runs until it is cancelled.</summary>
    private Task FailAndGoOnAsync(CancellationToken token)
    {
        _engine.Raise(Failure);
        var cancelled = new TaskCompletionSource();
        token.Register(cancelled.SetResult);
        return cancelled.Task;
    }

    private static async Task UntilCancelledAsync(CancellationToken token)
    {
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (token.Register(cancelled.SetResult)) await cancelled.Task.ConfigureAwait(false);
    }

    private static async Task UntilAsync(Func<bool> isSo)
    {
        var end = DateTime.UtcNow + Limit;
        while (!isSo())
        {
            Assert.True(DateTime.UtcNow < end, "It never happened.");
            await Task.Yield();
        }
    }

    /// <summary>Lets what was sent to the main thread run, and what that sends.</summary>
    private static async Task SettleAsync(JoinableTaskFactory factory)
    {
        for (var i = 0; i < 10; i++) await factory.SwitchToMainThreadAsync(alwaysYield: true);
    }
}
