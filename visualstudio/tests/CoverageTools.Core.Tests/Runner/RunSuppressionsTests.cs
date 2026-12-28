using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Runner;

public class RunSuppressionsTests
{
    private const string A = "project:/a";
    private const string B = "project:/b";

    private static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(1);

    private readonly ManualClock _clock = new();
    private readonly RunSuppressions _suppressions;

    public RunSuppressionsTests() => _suppressions = new RunSuppressions(_clock);

    [Fact]
    public void A_project_is_ignored_while_it_runs_and_for_two_seconds_after()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(2000), RunSuppressions.Tail);
        Assert.False(_suppressions.IsSuppressed(A));
        var run = _suppressions.Suppress(A);
        Assert.True(_suppressions.IsSuppressed(A));
        Assert.False(_suppressions.IsSuppressed(B));
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True(_suppressions.IsSuppressed(A));

        run.Dispose();
        _clock.Advance(RunSuppressions.Tail - Instant);
        Assert.True(_suppressions.IsSuppressed(A));
        _clock.Advance(Instant);
        Assert.False(_suppressions.IsSuppressed(A));
    }

    [Fact]
    public void A_timer_exists_only_after_a_run()
    {
        var run = _suppressions.Suppress(A);
        Assert.Equal(0, _clock.Waiting);
        run.Dispose();
        Assert.Equal(1, _clock.Waiting);
        _clock.Advance(RunSuppressions.Tail);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void A_new_run_in_the_two_seconds_starts_over()
    {
        _suppressions.Suppress(A).Dispose();
        _clock.Advance(TimeSpan.FromMilliseconds(1500));
        var again = _suppressions.Suppress(A);
        Assert.Equal(0, _clock.Waiting);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Assert.True(_suppressions.IsSuppressed(A));

        again.Dispose();
        _clock.Advance(RunSuppressions.Tail - Instant);
        Assert.True(_suppressions.IsSuppressed(A));
        _clock.Advance(Instant);
        Assert.False(_suppressions.IsSuppressed(A));
    }

    [Fact]
    public void Of_several_runs_of_a_project_the_last_to_end_counts()
    {
        var first = _suppressions.Suppress(A);
        var second = _suppressions.Suppress(A);
        first.Dispose();
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.True(_suppressions.IsSuppressed(A));
        second.Dispose();
        _clock.Advance(RunSuppressions.Tail);
        Assert.False(_suppressions.IsSuppressed(A));
    }

    [Fact]
    public void Ending_twice_counts_once()
    {
        var first = _suppressions.Suppress(A);
        var second = _suppressions.Suppress(A);
        first.Dispose();
        first.Dispose();
        _clock.Advance(RunSuppressions.Tail);
        Assert.True(_suppressions.IsSuppressed(A));
        second.Dispose();
        _clock.Advance(RunSuppressions.Tail);
        Assert.False(_suppressions.IsSuppressed(A));

        // Nor does it end a later run of the same project.
        var third = _suppressions.Suppress(A);
        first.Dispose();
        second.Dispose();
        _clock.Advance(RunSuppressions.Tail);
        Assert.True(_suppressions.IsSuppressed(A));
        Assert.Equal(0, _clock.Waiting);
        third.Dispose();
    }

    [Fact]
    public void Disposed_it_ignores_nothing_and_leaves_no_timer()
    {
        var running = _suppressions.Suppress(A);
        _suppressions.Suppress(A).Dispose();
        _suppressions.Suppress(B).Dispose();
        Assert.Equal(1, _clock.Waiting);
        _suppressions.Dispose();
        Assert.Equal(0, _clock.Waiting);
        Assert.False(_suppressions.IsSuppressed(A));
        Assert.False(_suppressions.IsSuppressed(B));

        running.Dispose();
        _suppressions.Suppress(B).Dispose();
        Assert.Equal(0, _clock.Waiting);
        Assert.False(_suppressions.IsSuppressed(B));
        _suppressions.Dispose();
    }

    /// <summary>A timer that fires as another thread starts and ends a run must not cut short the two seconds of that run.</summary>
    [Fact]
    public void A_timer_that_fires_too_late_to_be_stopped_changes_nothing()
    {
        var clock = new LateClock();
        var suppressions = new RunSuppressions(clock);
        suppressions.Suppress(A).Dispose();
        var late = clock.Callbacks.Single();
        var again = suppressions.Suppress(A);
        late();
        Assert.True(suppressions.IsSuppressed(A));
        again.Dispose();
        late();
        Assert.True(suppressions.IsSuppressed(A));
        clock.Callbacks[1]();
        Assert.False(suppressions.IsSuppressed(A));
    }

    [Fact]
    public async Task Counts_right_with_many_threads_at_once()
    {
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 2000; i++)
            {
                var run = _suppressions.Suppress(A);
                Assert.True(_suppressions.IsSuppressed(A));
                run.Dispose();
            }
        }))).Soon();
        Assert.Equal(1, _clock.Waiting);
        _clock.Advance(RunSuppressions.Tail);
        Assert.False(_suppressions.IsSuppressed(A));
    }

    /// <summary>A clock whose timers have always fired already when they are stopped.</summary>
    private sealed class LateClock : IClock
    {
        public List<Action> Callbacks { get; } = [];

        public DateTime UtcNow => DateTime.UnixEpoch;

        public IDisposable After(TimeSpan delay, Action callback)
        {
            Callbacks.Add(callback);
            return new MemoryStream();
        }
    }
}
