namespace CoverageTools.Core.Tests.Shared;

public class SystemClockTests
{
    [Fact]
    public async Task Calls_back_once_also_when_nobody_keeps_the_timer()
    {
        var calls = 0;
        var called = new TaskCompletionSource();
        Forget(() =>
        {
            Interlocked.Increment(ref calls);
            called.SetResult();
        });
        GC.Collect();
        GC.WaitForPendingFinalizers();

        await called.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(50);

        Assert.Equal(1, calls);

        static void Forget(Action callback) => SystemClock.Instance.After(TimeSpan.FromMilliseconds(50), callback);
    }

    [Fact]
    public async Task Does_not_call_back_once_disposed()
    {
        var called = false;
        SystemClock.Instance.After(TimeSpan.FromMilliseconds(50), () => called = true).Dispose();

        await Task.Delay(150);

        Assert.False(called);
    }
}
