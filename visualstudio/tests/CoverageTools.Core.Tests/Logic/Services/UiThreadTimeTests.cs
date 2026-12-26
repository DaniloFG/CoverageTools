using System.Diagnostics;
using CoverageTools.VisualStudio.Logic.Services;

namespace CoverageTools.Core.Tests.Logic.Services;

public class UiThreadTimeTests
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly UiThreadTime _time = new();

    [Fact]
    public void Adds_up_what_is_measured_and_nothing_in_between()
    {
        LetSomeTimePass();
        Assert.Equal(TimeSpan.Zero, _time.Total);

        using (_time.Measure("options")) LetSomeTimePass();
        var first = _time.Total;
        Assert.True(first > TimeSpan.Zero);
        LetSomeTimePass();
        Assert.Equal(first, _time.Total);

        using (_time.Measure("options")) LetSomeTimePass();
        var second = _time.Total;
        Assert.True(second > first);

        using (_time.Measure("commands")) LetSomeTimePass();
        Assert.True(_time.Total > second);
    }

    [Fact]
    public void Tells_what_the_time_went_into()
    {
        Assert.Equal("0.0 ms on the UI thread", _time.ToString());

        foreach (var what in new[] { "options", "solution", "options" })
        {
            using (_time.Measure(what)) LetSomeTimePass();
        }

        Assert.Matches(@"^\d+\.\d ms on the UI thread \(options \d+\.\d, solution \d+\.\d\)$", _time.ToString());
    }

    private void LetSomeTimePass()
    {
        var now = _clock.Elapsed;
        SpinWait.SpinUntil(() => _clock.Elapsed > now);
    }
}
