using Microsoft.VisualStudio.Threading;

namespace CoverageTools.Core.Tests.Support;

public class MainThreadTests
{
    [Fact]
    public void Handles_what_is_sent_to_it_while_the_test_waits()
    {
        var threads = new List<int>();
        MainThread.Run(async factory =>
        {
            threads.Add(Environment.CurrentManagedThreadId);
            var sent = new TaskCompletionSource();
            _ = factory.RunAsync(async () =>
            {
                await TaskScheduler.Default;
                Assert.False(factory.Context.IsOnMainThread);
                await factory.SwitchToMainThreadAsync();
                threads.Add(Environment.CurrentManagedThreadId);
                sent.SetResult();
            });
            await sent.Task;
            threads.Add(Environment.CurrentManagedThreadId);
        });

        Assert.Equal(3, threads.Count);
        Assert.Single(threads.Distinct());
    }

    [Fact]
    public void Gives_the_failure_of_the_test_as_it_is()
    {
        var failure = Assert.Throws<InvalidOperationException>(() => MainThread.Run(async _ =>
        {
            await Task.Yield();
            throw new InvalidOperationException("as it is");
        }));
        Assert.Equal("as it is", failure.Message);
    }
}
