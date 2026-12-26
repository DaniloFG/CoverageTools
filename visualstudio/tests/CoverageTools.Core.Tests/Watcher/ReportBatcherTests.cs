using System.Collections.Concurrent;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

public class ReportBatcherTests
{
    private readonly ManualClock _clock = new();
    private readonly ConcurrentQueue<string> _ingested = new();
    private readonly ConcurrentQueue<string> _log = new();

    [Fact]
    public void Events_of_one_group_within_750_ms_are_ingested_once()
    {
        using var batcher = Batcher();
        batcher.Push("/a/coverage/lcov.info");
        Advance(500);
        batcher.Push("/a/coverage/lcov.info");
        Advance(749);
        Assert.Empty(_ingested);

        Advance(1);
        Assert.Equal(["/a: /a/coverage/lcov.info"], _ingested);
        Advance(5000);
        Assert.Single(_ingested);
    }

    [Fact]
    public void Groups_wait_each_by_itself()
    {
        using var batcher = Batcher();
        batcher.Push("/a/coverage/lcov.info");
        Advance(400);
        batcher.Push("/b/coverage/lcov.info");
        Advance(350);
        Assert.Equal(["/a: /a/coverage/lcov.info"], _ingested);
        Advance(400);
        Assert.Equal(["/a: /a/coverage/lcov.info", "/b: /b/coverage/lcov.info"], _ingested);
    }

    [Fact]
    public void Of_several_formats_that_arrive_together_the_first_by_priority_is_ingested()
    {
        using var batcher = Batcher();
        batcher.Push("/a/coverage/lcov.info");
        batcher.Push("/a/coverage/coverage-final.json");
        batcher.Push("/a/coverage/cobertura-coverage.xml");
        Advance(750);
        Assert.Equal(["/a: /a/coverage/coverage-final.json"], _ingested);
    }

    [Fact]
    public void Of_several_reports_in_one_format_the_last_one_written_is_ingested()
    {
        using var batcher = Batcher();
        batcher.Push("/a/TestResults/g1/coverage.cobertura.xml");
        batcher.Push("/a/TestResults/g2/coverage.cobertura.xml");
        Advance(750);
        batcher.Push("/a/TestResults/g2/coverage.cobertura.xml");
        batcher.Push("/a/TestResults/g1/coverage.cobertura.xml");
        Advance(750);
        Assert.Equal(["/a: /a/TestResults/g2/coverage.cobertura.xml", "/a: /a/TestResults/g1/coverage.cobertura.xml"], _ingested);
    }

    [Fact]
    public void Of_reports_that_waited_only_what_came_in_one_burst_with_the_last_one_competes_by_format()
    {
        using var batcher = Batcher();
        batcher.Push("/a/coverage/coverage-final.json", At(0));
        batcher.Push("/a/coverage/lcov.info", At(3000));
        batcher.Push("/a/coverage/cobertura-coverage.xml", At(3749));
        batcher.Push("/a/coverage/lcov.info", At(4498));
        Advance(750);
        Assert.Equal(["/a: /a/coverage/cobertura-coverage.xml"], _ingested);
    }

    [Fact]
    public void A_report_that_came_750_ms_after_the_last_event_of_its_group_takes_the_place_of_the_others_whatever_its_format()
    {
        using var batcher = Batcher();
        batcher.Push("/a/coverage/coverage-final.json", At(0));
        batcher.Push("/b/coverage/lcov.info", At(400)); // Of another group.
        batcher.Push("/a/coverage/lcov.info", At(750));
        Advance(750);
        Assert.Equal(["/a: /a/coverage/lcov.info", "/b: /b/coverage/lcov.info"], _ingested.Order());
    }

    [Fact]
    public void Events_of_a_suppressed_group_are_dropped()
    {
        using var batcher = Batcher(suppressed: group => group == "/a");
        batcher.Push("/a/coverage/lcov.info");
        Assert.Equal(0, _clock.Waiting);
        batcher.Push("/b/coverage/lcov.info");
        Advance(750);
        Assert.Equal(["/b: /b/coverage/lcov.info"], _ingested);
    }

    [Fact]
    public void A_group_that_is_suppressed_while_its_events_wait_is_not_ingested()
    {
        var suppressed = false;
        using var batcher = Batcher(suppressed: _ => suppressed);
        batcher.Push("/a/coverage/lcov.info");
        suppressed = true;
        Advance(750);
        Assert.Empty(_ingested);
        AssertAtRest(batcher);

        // What waited is gone for good.
        suppressed = false;
        batcher.Push("/a/other/lcov.info");
        Advance(750);
        Assert.Equal(["/a: /a/other/lcov.info"], _ingested);
    }

    [Fact]
    public void A_report_that_cannot_be_read_is_tried_once_more_after_a_second()
    {
        using var batcher = Batcher(_ => IngestResult.Retry);
        batcher.Push("/a/coverage/coverage-final.json");
        Advance(750);
        Assert.Single(_ingested);
        Advance(999);
        Assert.Single(_ingested);
        Advance(1);
        Assert.Equal(["/a: /a/coverage/coverage-final.json", "/a: /a/coverage/coverage-final.json"], _ingested);
        Advance(10_000);
        Assert.Equal(2, _ingested.Count);
        AssertAtRest(batcher);
    }

    [Fact]
    public void A_group_that_is_suppressed_while_the_second_attempt_waits_makes_none()
    {
        var suppressed = false;
        using var batcher = Batcher(_ => IngestResult.Retry, _ => suppressed);
        batcher.Push("/a/coverage/lcov.info");
        Advance(750);
        suppressed = true;
        Advance(1000);
        Assert.Single(_ingested);
        AssertAtRest(batcher);
    }

    [Fact]
    public void A_new_event_of_the_group_takes_the_place_of_the_second_attempt()
    {
        var results = new Queue<IngestResult>([IngestResult.Retry]);
        using var batcher = Batcher(_ => results.TryDequeue(out var result) ? result : IngestResult.Ok);
        batcher.Push("/a/coverage/coverage-final.json");
        Advance(750);
        batcher.Push("/a/coverage/coverage-final.json");
        Advance(750);
        Assert.Equal(2, _ingested.Count);
        Advance(10_000);
        Assert.Equal(2, _ingested.Count);
        AssertAtRest(batcher);
    }

    [Fact]
    public async Task What_is_written_while_a_group_is_ingested_waits_for_its_end()
    {
        var release = new TaskCompletionSource<IngestResult>();
        var second = new TaskCompletionSource();
        var active = 0;
        var most = 0;
        using var batcher = new ReportBatcher(Options() with
        {
            Ingest = async (group, report, _) =>
            {
                most = Math.Max(most, Interlocked.Increment(ref active));
                _ingested.Enqueue(report);
                var result = _ingested.Count == 1 ? await release.Task : IngestResult.Ok;
                Interlocked.Decrement(ref active);
                if (_ingested.Count == 2) second.SetResult();
                return result;
            },
        });
        batcher.Push("/a/coverage/lcov.info");
        Advance(750);
        batcher.Push("/a/coverage/coverage-final.json");
        Advance(750);
        Assert.Single(_ingested);

        release.SetResult(IngestResult.Retry);
        await second.Task.WaitAsync(Limits.Long);
        // No second attempt at the first one: a newer report has been taken in.
        Advance(10_000);
        Assert.Equal(["/a/coverage/lcov.info", "/a/coverage/coverage-final.json"], _ingested);
        Assert.Equal(1, most);
    }

    [Fact]
    public void No_second_attempt_is_made_when_a_newer_event_already_waits()
    {
        ReportBatcher? batcher = null;
        using (batcher = Batcher(report =>
        {
            // Written again while it is read.
            if (_ingested.Count == 1) batcher!.Push(report);
            return _ingested.Count == 1 ? IngestResult.Retry : IngestResult.Ok;
        }))
        {
            batcher.Push("/a/coverage/lcov.info");
            Advance(750);
            Assert.Equal(1, _clock.Waiting);
            Advance(750);
            Assert.Equal(2, _ingested.Count);
            AssertAtRest(batcher);
        }
    }

    [Fact]
    public void No_timer_and_no_group_is_left_after_the_last_ingestion()
    {
        using var batcher = Batcher();
        batcher.Push("/a/coverage/lcov.info");
        batcher.Push("/b/coverage/lcov.info");
        Assert.Equal(2, _clock.Waiting);
        Advance(750);
        AssertAtRest(batcher);
    }

    [Fact]
    public void An_ingestion_that_throws_counts_as_dropped()
    {
        using var batcher = Batcher(_ => throw new InvalidOperationException("boom"));
        batcher.Push("/a/coverage/lcov.info");
        Advance(5000);
        Assert.Single(_ingested);
        AssertAtRest(batcher);
    }

    [Fact]
    public void A_failure_that_nobody_expects_is_logged_and_the_next_report_is_read()
    {
        var fails = false;
        using var batcher = Batcher(suppressed: _ => fails ? throw new InvalidOperationException("no luck") : false);
        batcher.Push("/a/coverage/lcov.info");
        fails = true;
        Advance(750);
        Assert.Empty(_ingested);
        Assert.StartsWith("Unexpected error: System.InvalidOperationException: no luck", Assert.Single(_log));

        fails = false;
        batcher.Push("/a/coverage/lcov.info");
        Advance(5000);
        Assert.Equal(["/a: /a/coverage/lcov.info"], _ingested);
        AssertAtRest(batcher);
    }

    [Fact]
    public void Nothing_is_ingested_after_the_end()
    {
        var batcher = Batcher();
        batcher.Push("/a/coverage/lcov.info");
        batcher.Dispose();
        Assert.Equal(0, _clock.Waiting);
        batcher.Push("/a/coverage/lcov.info");
        Advance(5000);
        Assert.Empty(_ingested);
        batcher.Dispose();
    }

    [Fact]
    public async Task The_end_cancels_what_is_being_ingested_and_leaves_no_second_attempt()
    {
        var cancelled = new TaskCompletionSource();
        var batcher = new ReportBatcher(Options() with
        {
            IngestsMany = _ => true,
            Ingest = async (group, report, token) =>
            {
                _ingested.Enqueue(report);
                try
                {
                    await Task.Delay(Timeout.Infinite, token);
                }
                catch (OperationCanceledException)
                {
                    cancelled.SetResult();
                }
                return IngestResult.Retry;
            },
        });
        batcher.Push("/a/1/lcov.info");
        batcher.Push("/a/2/lcov.info");
        Advance(750);
        batcher.Dispose();
        await cancelled.Task.WaitAsync(Limits.Long);
        Assert.Equal(["/a/1/lcov.info"], _ingested);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void Each_directory_gives_a_report_where_the_group_allows_several()
    {
        using var batcher = new ReportBatcher(Options() with { GroupOf = _ => "dir:/w/TestResults", IngestsMany = _ => true });
        batcher.Push("/w/TestResults/g1/coverage.cobertura.xml");
        batcher.Push("/w/TestResults/g2/coverage.cobertura.xml");
        batcher.Push("/w/TestResults/g1/coverage.cobertura.xml");
        batcher.Push("/w/TestResults/g2/coverage.cobertura.xml");
        batcher.Push("/w/TestResults/g2/lcov.info");
        Advance(750);
        Assert.Equal(
            ["dir:/w/TestResults: /w/TestResults/g1/coverage.cobertura.xml", "dir:/w/TestResults: /w/TestResults/g2/coverage.cobertura.xml"],
            _ingested);
    }

    [Fact]
    public void Each_directory_gives_the_best_report_of_its_last_burst_where_the_group_allows_several()
    {
        using var batcher = new ReportBatcher(Options() with { GroupOf = _ => "dir:/w", IngestsMany = _ => true });
        batcher.Push("/w/1/coverage-final.json", At(0));
        batcher.Push("/w/2/coverage-final.json", At(0));
        batcher.Push("/w/2/lcov.info", At(700));
        batcher.Push("/w/1/lcov.info", At(3000));
        Advance(750);
        Assert.Equal(["dir:/w: /w/2/coverage-final.json", "dir:/w: /w/1/lcov.info"], _ingested);
    }

    [Fact]
    public void Only_the_report_that_failed_is_tried_again()
    {
        using var batcher = new ReportBatcher(Options(report => report.Contains("g2") && _ingested.Count < 3 ? IngestResult.Retry : IngestResult.Ok) with
        {
            GroupOf = _ => "dir:/w",
            IngestsMany = _ => true,
        });
        batcher.Push("/w/g1/a.xml");
        batcher.Push("/w/g2/a.xml");
        Advance(750);
        Advance(1000);
        Assert.Equal(["dir:/w: /w/g1/a.xml", "dir:/w: /w/g2/a.xml", "dir:/w: /w/g2/a.xml"], _ingested);
    }

    [Fact]
    public void What_several_directories_give_while_the_group_is_busy_is_all_ingested_later()
    {
        ReportBatcher? batcher = null;
        using (batcher = new ReportBatcher(Options(_ =>
        {
            if (_ingested.Count > 1) return IngestResult.Ok;
            // The first one takes three seconds to read, and these are written meanwhile.
            Advance(250);
            batcher!.Push("/w/1/a.xml");
            batcher.Push("/w/2/a.xml");
            Advance(1000);
            batcher.Push("/w/3/a.xml");
            batcher.Push("/w/2/b.info");
            Advance(1000);
            return IngestResult.Ok;
        }) with { GroupOf = _ => "dir:/w", IngestsMany = _ => true }))
        {
            batcher.Push("/w/0/a.xml");
            Advance(5000);
            // Of the second directory, the one written last: each was the best of its moment.
            Assert.Equal(["dir:/w: /w/0/a.xml", "dir:/w: /w/1/a.xml", "dir:/w: /w/3/a.xml", "dir:/w: /w/2/b.info"], _ingested);
            AssertAtRest(batcher);
        }
    }

    [Fact]
    public void A_report_that_failed_is_tried_again_also_when_another_directory_gives_one_meanwhile()
    {
        using var batcher = new ReportBatcher(Options(report => report.Contains("/0/") ? IngestResult.Retry : IngestResult.Ok) with
        {
            GroupOf = _ => "dir:/w",
            IngestsMany = _ => true,
        });
        batcher.Push("/w/0/a.xml");
        Advance(750);
        batcher.Push("/w/1/a.xml");
        Advance(5000);
        Assert.Equal(["dir:/w: /w/0/a.xml", "dir:/w: /w/0/a.xml", "dir:/w: /w/1/a.xml"], _ingested);
        AssertAtRest(batcher);
    }

    [Fact]
    public void A_report_that_failed_is_not_tried_again_when_its_directory_gives_another_one()
    {
        using var batcher = Batcher(report => report.EndsWith(".json") ? IngestResult.Retry : IngestResult.Ok);
        batcher.Push("/a/coverage/coverage-final.json");
        Advance(750);
        // Of a format that counts less, but newer.
        batcher.Push("/a/coverage/lcov.info");
        Advance(5000);
        Assert.Equal(["/a: /a/coverage/coverage-final.json", "/a: /a/coverage/lcov.info"], _ingested);
        AssertAtRest(batcher);
    }

    [Fact]
    public void What_waits_for_a_busy_group_is_dropped_when_the_group_is_suppressed_by_then()
    {
        var suppressed = false;
        ReportBatcher? batcher = null;
        using (batcher = Batcher(
            _ =>
            {
                batcher!.Push("/a/other/lcov.info");
                Advance(750);
                suppressed = true;
                return IngestResult.Ok;
            },
            _ => suppressed))
        {
            batcher.Push("/a/coverage/lcov.info");
            Advance(5000);
            Assert.Equal(["/a: /a/coverage/lcov.info"], _ingested);
            AssertAtRest(batcher);
        }
    }

    [Fact]
    public void A_timer_that_had_already_started_when_it_was_cancelled_does_nothing()
    {
        // As a timer of the pool may: cancelling it does not stop a callback that is about to run.
        var clock = new LateClock();
        var results = new Queue<IngestResult>([IngestResult.Retry]);
        var batcher = new ReportBatcher(Options(_ => results.TryDequeue(out var result) ? result : IngestResult.Ok) with { Clock = clock });
        batcher.Push("/a/coverage/lcov.info");
        batcher.Push("/a/coverage/lcov.info");
        clock.Callbacks[0]();
        Assert.Empty(_ingested);
        clock.Callbacks[1]();
        Assert.Single(_ingested);

        batcher.Push("/a/coverage/lcov.info");
        clock.Callbacks[2]();
        Assert.Single(_ingested);
        batcher.Dispose();
        clock.Callbacks[3]();
        Assert.Single(_ingested);
    }

    [Fact]
    public void Callbacks_are_called_with_no_lock_held()
    {
        ReportBatcher? batcher = null;
        var calls = new ConcurrentQueue<string>();
        // Another thread can use the batcher meanwhile: it would wait forever for a lock held around the callback.
        void PushElsewhere(string callback, string about)
        {
            if (about.StartsWith("/elsewhere", StringComparison.Ordinal)) return;
            calls.Enqueue(callback);
            Elsewhere.Run(() => batcher!.Push("/elsewhere/lcov.info"));
        }
        using (batcher = new ReportBatcher(new BatcherOptions
        {
            Debounce = TimeSpan.FromMilliseconds(750),
            RetryDelay = TimeSpan.FromMilliseconds(1000),
            Log = _log.Enqueue,
            Clock = _clock,
            GroupOf = report =>
            {
                PushElsewhere("GroupOf", report);
                return GroupOf(report);
            },
            IsSuppressed = group =>
            {
                PushElsewhere("IsSuppressed", group);
                return false;
            },
            IngestsMany = group =>
            {
                PushElsewhere("IngestsMany", group);
                return false;
            },
            Ingest = (group, _, _) =>
            {
                PushElsewhere("Ingest", group);
                return Task.FromResult(IngestResult.Retry);
            },
        }))
        {
            batcher.Push("/a/lcov.info");
            Advance(750);
            Advance(1000);
        }
        Assert.Equal(["GroupOf", "Ingest", "IngestsMany", "IsSuppressed"], calls.Distinct().Order());
    }

    [Fact]
    public async Task Events_that_come_on_several_threads_are_all_taken_in_and_each_group_one_at_a_time()
    {
        const int Groups = 7, Threads = 4, Pushes = 3000;
        var active = new int[Groups];
        var overlapped = false;
        var last = new ConcurrentDictionary<int, string>();
        using var batcher = new ReportBatcher(Options() with
        {
            Ingest = async (group, report, _) =>
            {
                var index = int.Parse(group.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture);
                if (Interlocked.Increment(ref active[index]) != 1) overlapped = true;
                await Task.Yield();
                last[index] = report;
                Interlocked.Decrement(ref active[index]);
                return report.Length % 2 == 0 ? IngestResult.Ok : IngestResult.Retry;
            },
        });
        var pushing = Task.WhenAll(Enumerable.Range(0, Threads).Select(thread => Task.Run(() =>
        {
            for (var i = 0; i < Pushes; i++) batcher.Push($"/{(i + thread) % Groups}/{i % 50}/lcov.info");
        })));
        while (!pushing.IsCompleted) Advance(400);
        await pushing;

        // The last word is with what is written last.
        for (var group = 0; group < Groups; group++) batcher.Push($"/{group}/last/lcov.info");
        await Eventually.TrueAsync(() =>
        {
            Advance(1000);
            return batcher.GroupCount == 0;
        });
        Assert.False(overlapped);
        Assert.Equal(Enumerable.Range(0, Groups).Select(group => $"/{group}/last/lcov.info"), last.OrderBy(entry => entry.Key).Select(entry => entry.Value));
        Assert.Equal(0, _clock.Waiting);
    }

    private static string GroupOf(string report) => report[..report.IndexOf('/', 1)];

    private ReportBatcher Batcher(Func<string, IngestResult>? result = null, Func<string, bool>? suppressed = null) =>
        new(Options(result) with { IsSuppressed = suppressed ?? (_ => false) });

    private BatcherOptions Options(Func<string, IngestResult>? result = null) => new()
    {
        Debounce = TimeSpan.FromMilliseconds(750),
        RetryDelay = TimeSpan.FromMilliseconds(1000),
        GroupOf = GroupOf,
        IsSuppressed = _ => false,
        Ingest = (group, report, _) =>
        {
            _ingested.Enqueue($"{group}: {report}");
            return Task.FromResult(result?.Invoke(report) ?? IngestResult.Ok);
        },
        Log = _log.Enqueue,
        Clock = _clock,
    };

    private void Advance(int milliseconds) => _clock.Advance(TimeSpan.FromMilliseconds(milliseconds));

    /// <summary>When an event came that waited to be pushed.</summary>
    private DateTime At(int milliseconds) => _clock.UtcNow.AddMilliseconds(milliseconds);

    private void AssertAtRest(ReportBatcher batcher)
    {
        Assert.Equal(0, _clock.Waiting);
        Assert.Equal(0, batcher.GroupCount);
    }

    /// <summary>A clock whose timers are fired by hand, even those that were cancelled.</summary>
    private sealed class LateClock : IClock
    {
        public List<Action> Callbacks { get; } = [];

        public DateTime UtcNow => DateTime.UnixEpoch;

        public IDisposable After(TimeSpan delay, Action callback)
        {
            Callbacks.Add(callback);
            return new Nothing();
        }

        private sealed class Nothing : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
