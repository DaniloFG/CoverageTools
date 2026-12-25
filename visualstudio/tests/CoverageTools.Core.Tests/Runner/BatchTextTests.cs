using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Runner;

/// <summary>What the runs say: in the output, in the progress and at their end. The same words as in VS Code.</summary>
public class BatchTextTests
{
    [Fact]
    public async Task Logs_the_start_the_output_line_by_line_and_the_end()
    {
        var log = new List<string>();
        var outcome = await Batch.LoggedRunAsync(Items.Full("web"), log.Add, async output =>
        {
            await Task.Yield();
            output("one\ntw");
            output("o\r\nthree");
            return new RunOutcome(RunStatus.TestsFailed);
        }, tagged: false, default).Soon();
        Assert.Equal(new RunOutcome(RunStatus.TestsFailed), outcome);
        Assert.Equal(["Running coverage for web (all tests).", "one", "two", "three", "Finished coverage for web: tests-failed."], log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Logs_what_there_is_and_the_end_of_a_run_that_fails(bool atOnce)
    {
        var log = new List<string>();
        var item = Items.Partial(Items.Node("web"), "/w/web/a.test.js", "/w/web/b.test.js");
        var outcome = await Batch.LoggedRunAsync(item, log.Add, output =>
        {
            output("no end of line");
            return atOnce
                ? throw new InvalidOperationException("boom")
                : Task.FromException<RunOutcome>(new InvalidOperationException("boom"));
        }, tagged: false, default).Soon();
        Assert.Equal(new RunOutcome(RunStatus.SpawnError, "Unexpected error: boom"), outcome);
        Assert.Equal(
            ["Running coverage for web (/w/web/a.test.js, /w/web/b.test.js).", "no end of line", "Finished coverage for web: spawn-error."],
            log);
    }

    [Fact]
    public async Task Logs_only_the_end_of_a_run_that_is_cancelled_before_it_starts()
    {
        var log = new List<string>();
        var cancelled = new CancellationToken(true);
        var given = Task.FromResult(new RunOutcome(RunStatus.Cancelled));
        await Batch.LoggedRunAsync(Items.Full("web"), log.Add, _ => given, tagged: false, cancelled).Soon();
        Assert.Equal(["Finished coverage for web: cancelled."], log);

        var thrown = await Batch.LoggedRunAsync(
            Items.Full("web"), log.Add, _ => throw new OperationCanceledException(cancelled), tagged: false, cancelled).Soon();
        Assert.Equal(new RunOutcome(RunStatus.Cancelled), thrown);
    }

    [Fact]
    public async Task Tags_each_line_of_output_with_the_project_when_asked()
    {
        var log = new List<string>();
        await Batch.LoggedRunAsync(Items.Full("web"), log.Add, output =>
        {
            output("one\ntwo");
            return Task.FromResult(new RunOutcome(RunStatus.Ok));
        }, tagged: true, default).Soon();
        Assert.Equal(["Running coverage for web (all tests).", "[web] one", "[web] two", "Finished coverage for web: ok."], log);
    }

    [Theory]
    [InlineData("a|", "a\n")]
    [InlineData("a|b|", "a\nb")]
    [InlineData("a|b|", "a\nb", "")]
    [InlineData("a|b|", "a\r", "\nb")]
    [InlineData("a|b|", "a", "\r\n", "b", "\n")]
    [InlineData("a\rb|", "a\rb\r\n")]
    [InlineData("|a||b|", "\na\n\nb\n")]
    [InlineData("a\r|", "a\r\r\n")]
    [InlineData("")]
    public void Splits_what_comes_into_lines(string expected, params string[] chunks)
    {
        var log = "";
        var lines = new LineLogger(line => log += line + "|");
        foreach (var chunk in chunks) lines.Write(chunk);
        lines.Flush();
        lines.Flush();
        Assert.Equal(expected, log);
    }

    [Fact]
    public void Holds_back_a_line_without_an_end_until_it_is_flushed()
    {
        var log = new List<string>();
        var lines = new LineLogger(log.Add);
        lines.Write("a\nb");
        Assert.Equal(["a"], log);
        lines.Flush();
        Assert.Equal(["a", "b"], log);
        lines.Write("c\n");
        Assert.Equal(["a", "b", "c"], log);
    }

    [Fact]
    public void Takes_a_long_line_in_small_pieces()
    {
        var log = new List<string>();
        var lines = new LineLogger(log.Add);
        var started = DateTime.UtcNow;
        for (var i = 0; i < 400_000; i++) lines.Write(".");
        lines.Write("\n");
        Assert.Equal([.. Enumerable.Repeat(65_536, 6), 6_784], log.Select(line => line.Length));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData(65_536, "\n", 65_536)]
    [InlineData(65_537, "\nend\n", 65_536, 1, 3)]
    [InlineData(65_536, "\r\n", 65_536)]
    [InlineData(65_536, "\r\r\n", 65_536, 1)]
    [InlineData(131_072, "\n\nend", 65_536, 65_536, 0, 3)]
    [InlineData(200_000, "", 65_536, 65_536, 65_536, 3_392)]
    public void Logs_a_line_of_more_than_65536_characters_in_pieces_which_are_the_same_however_it_comes(int length, string end, params int[] expected)
    {
        var text = new string('x', length) + end;
        foreach (var size in new[] { text.Length, 65_536, 1_000, 7 })
        {
            var log = new List<string>();
            var lines = new LineLogger(log.Add);
            for (var i = 0; i < text.Length; i += size) lines.Write(text.Substring(i, Math.Min(size, text.Length - i)));
            lines.Flush();
            Assert.Equal(expected, log.Select(line => line.Length));
            Assert.Equal(text.Replace("\r\n", "").Replace("\n", ""), string.Concat(log));
        }
    }

    [Fact]
    public void Does_not_wait_for_the_end_of_a_line_that_may_never_end()
    {
        var log = new List<string>();
        var lines = new LineLogger(log.Add);
        for (var i = 0; i < 10; i++)
        {
            lines.Write(new string('x', 65_536));
            Assert.Equal(i, log.Count);
        }
        lines.Flush();
        Assert.Equal(10, log.Count);
        lines.Write("\n");
        Assert.Equal([""], log.Skip(10));
    }

    [Fact]
    public void The_progress_names_the_runs_under_way_and_counts_those_started()
    {
        var progress = new ProgressText(5);
        Assert.Equal("Running coverage: a (1/5)", progress.Start("a"));
        Assert.Equal("Running coverage: a, b (2/5)", progress.Start("b"));
        Assert.Equal("Running coverage: b (2/5)", progress.End("a"));
        Assert.Equal("Running coverage: b, c (3/5)", progress.Start("c"));
        Assert.Equal("Running coverage: b, c, d (4/5)", progress.Start("d"));
        Assert.Equal("Running coverage: b, c, d and 1 more (5/5)", progress.Start("e"));
        Assert.Equal("Running coverage: c, d, e (5/5)", progress.End("b"));
        Assert.Equal("Running coverage: c, d, e (5/5)", progress.End("no such run"));
    }

    [Fact]
    public void The_progress_says_nothing_when_no_run_is_left_under_way()
    {
        var progress = new ProgressText(2);
        Assert.Equal(Batch.ProgressMessage("a", 1, 2), progress.Start("a"));
        Assert.Null(progress.End("a"));
        Assert.Equal("Running coverage: b (2/2)", progress.Start("b"));
        Assert.Null(progress.End("b"));
    }

    [Theory]
    [InlineData(RunStatus.Ok, null, null, null)]
    [InlineData(RunStatus.Cancelled, null, null, null)]
    [InlineData(RunStatus.TestsFailed, "A step exited with code 1", null, "Tests failed in web; coverage was still loaded.")]
    [InlineData(RunStatus.ThresholdNotMet, null, null, "Coverage threshold not met in web; coverage was still loaded.")]
    [InlineData(RunStatus.NoReport, null, "Install @vitest/coverage-v8.", "Coverage failed for web: Install @vitest/coverage-v8.")]
    [InlineData(RunStatus.NoReport, null, null, "Coverage failed for web: no coverage report was found.")]
    [InlineData(RunStatus.NoReport, "", "", "Coverage failed for web: no coverage report was found.")]
    [InlineData(RunStatus.BadReport, "/t/lcov.info: bad", null, "Coverage failed for web: /t/lcov.info: bad")]
    [InlineData(
        RunStatus.SpawnError, "Could not start yarn: ENOENT", "Install yarn.",
        "Coverage failed for web: Could not start yarn: ENOENT Install yarn.")]
    public void Each_outcome_has_its_notice(RunStatus status, string? message, string? hint, string? expected)
    {
        var failed = status is RunStatus.NoReport or RunStatus.BadReport or RunStatus.SpawnError;
        var severity = failed ? NoticeSeverity.Error : NoticeSeverity.Warning;
        var notice = expected is null ? null : new Notice(severity, expected, ShowOutput: failed);
        var outcome = new RunOutcome(status, message, hint);
        Assert.Equal(notice, Batch.OutcomeNotice("web", outcome));
        // One run alone is told as such.
        Assert.Equal(notice is null ? [] : [notice], Batch.Notices([new RunResult(Items.Full("web"), outcome)]));
    }

    [Theory]
    [InlineData(RunStatus.Ok, null, null, null)]
    [InlineData(RunStatus.Cancelled, null, null, null)]
    [InlineData(
        RunStatus.SpawnError, "Could not start yarn: ENOENT", "Install yarn.",
        "Coverage failed for web (spawn-error): Could not start yarn: ENOENT Install yarn.")]
    [InlineData(RunStatus.NoReport, null, null, "Coverage failed for web (no-report)")]
    [InlineData(RunStatus.BadReport, "x", null, "Coverage failed for web (bad-report): x")]
    [InlineData(RunStatus.TestsFailed, "A step exited with code 1", null, "Tests failed in web (tests-failed): A step exited with code 1")]
    [InlineData(RunStatus.TestsFailed, null, null, "Tests failed in web (tests-failed)")]
    [InlineData(
        RunStatus.ThresholdNotMet, "The coverage threshold was not met", null,
        "Coverage threshold not met in web (threshold-not-met): The coverage threshold was not met")]
    [InlineData(RunStatus.ThresholdNotMet, null, null, "Coverage threshold not met in web (threshold-not-met)")]
    public void The_details_of_a_failure_name_the_project_the_status_and_the_reason(
        RunStatus status, string? message, string? hint, string? expected) =>
        Assert.Equal(expected, Batch.FailureDetails("web", new RunOutcome(status, message, hint)));

    [Fact]
    public void Several_runs_have_at_most_one_notice_per_kind_of_problem()
    {
        static RunResult Ended(string name, RunStatus status, string? message = null) =>
            new(Items.Full(name), new RunOutcome(status, message));

        Assert.Empty(Batch.Notices([]));
        Assert.Empty(Batch.Notices([Ended("a", RunStatus.Ok), Ended("b", RunStatus.Cancelled)]));
        Assert.Equal(
            [
                new Notice(NoticeSeverity.Warning, "Tests failed in a, c; coverage was still loaded."),
                new Notice(NoticeSeverity.Warning, "Coverage threshold not met in g, h; coverage was still loaded."),
                new Notice(NoticeSeverity.Error, "Coverage failed for 3 project(s): b, d, i. See the output for details.", true),
            ],
            Batch.Notices(
            [
                Ended("a", RunStatus.TestsFailed), Ended("b", RunStatus.NoReport, "x"), Ended("c", RunStatus.TestsFailed),
                Ended("d", RunStatus.SpawnError, "y"), Ended("e", RunStatus.Cancelled), Ended("f", RunStatus.Ok),
                Ended("g", RunStatus.ThresholdNotMet), Ended("h", RunStatus.ThresholdNotMet), Ended("i", RunStatus.BadReport),
            ]));
    }
}
