using System.Diagnostics;
using CoverageTools.VisualStudio.Logic.Services;

namespace CoverageTools.Core.Tests.Logic.Services;

public class UiThreadTimeTests
{
    [Fact]
    public void Adds_up_what_is_measured_and_nothing_in_between()
    {
        var clock = Stopwatch.StartNew();
        var time = new UiThreadTime();
        LetSomeTimePass();
        Assert.Equal(TimeSpan.Zero, time.Total);

        using (time.Measure()) LetSomeTimePass();
        var first = time.Total;
        Assert.True(first > TimeSpan.Zero);
        LetSomeTimePass();
        Assert.Equal(first, time.Total);

        using (time.Measure()) LetSomeTimePass();
        Assert.True(time.Total > first);

        void LetSomeTimePass()
        {
            var now = clock.Elapsed;
            SpinWait.SpinUntil(() => clock.Elapsed > now);
        }
    }
}
