using System.Collections.Concurrent;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.Output;

namespace CoverageTools.Core.Tests.Logic.Output;

public class OutputPumpTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private readonly ManualClock _clock = new();
    private readonly BlockingCollection<string> _written = [];
    private readonly ConcurrentQueue<Exception> _failures = [];
    private readonly OutputPump _pump;
    private Func<Task> _finish = () => Task.CompletedTask;

    public OutputPumpTests()
    {
        _pump = Pump();
        _pump.Start();
    }

    [Fact]
    public void What_comes_before_there_is_something_to_write_to_goes_first()
    {
        var pump = Pump();
        pump.WriteLine("1");
        pump.WriteLine("2");
        Assert.False(_written.TryTake(out var early, TimeSpan.FromMilliseconds(50)), $"It wrote {early}");

        pump.Start();
        Assert.Equal(Text("1", "2"), Written());

        WaitForPause();
        pump.WriteLine("3");
        _clock.Advance(OutputPump.Interval);
        Assert.Equal(Text("3"), Written());
    }

    [Fact]
    public void The_first_line_is_written_at_once()
    {
        _pump.WriteLine("$ dotnet test");

        Assert.Equal(Text("$ dotnet test"), Written());
    }

    [Fact]
    public void What_comes_within_an_interval_is_written_together_and_in_order()
    {
        _pump.WriteLine("0");
        Assert.Equal(Text("0"), Written());
        WaitForPause();

        for (var line = 1; line <= 5000; line++) _pump.WriteLine($"{line}");
        _clock.Advance(OutputPump.Interval - TimeSpan.FromMilliseconds(1));
        Assert.Empty(_written);
        _clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(Text(Enumerable.Range(1, 5000).Select(line => $"{line}").ToArray()), Written());
    }

    [Fact]
    public void Who_writes_does_not_wait_for_the_window()
    {
        var shown = new TaskCompletionSource();
        _finish = () => shown.Task;
        _pump.WriteLine("1");
        Assert.Equal(Text("1"), Written());

        _pump.WriteLine("2");
        _pump.WriteLine("3");
        Assert.Empty(_written);
        Assert.Equal(0, _clock.Waiting);

        shown.SetResult();
        WaitForPause();
        _clock.Advance(OutputPump.Interval);
        Assert.Equal(Text("2", "3"), Written());
    }

    [Fact]
    public void Nothing_waits_when_there_is_nothing_to_write()
    {
        _pump.WriteLine("1");
        Written();
        WaitForPause();

        _clock.Advance(OutputPump.Interval);
        Assert.Equal(0, _clock.Waiting);
        Assert.Empty(_written);

        _pump.WriteLine("2");
        Assert.Equal(Text("2"), Written());
    }

    [Fact]
    public async Task Lines_of_several_threads_are_all_written_each_thread_in_its_order()
    {
        const int Threads = 4;
        const int Lines = 2000;
        var writers = Enumerable.Range(0, Threads).Select(thread => Task.Run(() =>
        {
            for (var line = 0; line < Lines; line++) _pump.WriteLine($"{thread} {line}");
        })).ToArray();

        var written = new List<string>();
        var until = DateTime.UtcNow + Limit;
        while (written.Count < Threads * Lines && DateTime.UtcNow < until)
        {
            _clock.Advance(OutputPump.Interval);
            if (_written.TryTake(out var text, 1)) written.AddRange(text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        }

        await Task.WhenAll(writers).WaitAsync(Limit);
        Assert.Equal(Threads * Lines, written.Count);
        for (var thread = 0; thread < Threads; thread++)
        {
            Assert.Equal(Enumerable.Range(0, Lines).Select(line => $"{thread} {line}"), written.Where(line => line[0] == '0' + thread));
        }
    }

    [Fact]
    public void A_failure_is_told_and_the_next_lines_still_come()
    {
        _finish = () => Task.FromException(new InvalidOperationException("no pane"));
        _pump.WriteLine("1");
        Written();
        WaitForPause();
        Assert.Equal("no pane", Assert.Single(_failures).Message);

        _finish = () => Task.CompletedTask;
        _pump.WriteLine("2");
        _clock.Advance(OutputPump.Interval);
        Assert.Equal(Text("2"), Written());
    }

    private OutputPump Pump() => new(
        _clock,
        text =>
        {
            _written.Add(text);
            return _finish();
        },
        _failures.Enqueue);

    private static string Text(params string[] lines) => string.Concat(lines.Select(line => line + Environment.NewLine));

    private string Written()
    {
        Assert.True(_written.TryTake(out var text, Limit), "Nothing was written.");
        return text!;
    }

    private void WaitForPause() => Assert.True(SpinWait.SpinUntil(() => _clock.Waiting == 1, Limit));
}
