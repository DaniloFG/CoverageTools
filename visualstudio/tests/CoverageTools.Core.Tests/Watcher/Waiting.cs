namespace CoverageTools.Core.Tests.Watcher;

/// <summary>How long a test waits for something that is about to happen on another thread before it fails.</summary>
internal static class Limits
{
    public static readonly TimeSpan Long = TimeSpan.FromSeconds(30);
}

/// <summary>Waits for what other threads bring about, and no longer than it takes.</summary>
internal static class Eventually
{
    public static async Task TrueAsync(Func<bool> condition)
    {
        using var limit = new CancellationTokenSource(Limits.Long);
        while (!condition())
        {
            if (limit.IsCancellationRequested) throw new TimeoutException($"It is still not so after {Limits.Long.TotalSeconds} seconds.");
            await Task.Delay(1, CancellationToken.None);
        }
    }
}

/// <summary>Does something on another thread and waits for its end.</summary>
internal static class Elsewhere
{
    /// <exception cref="TimeoutException">It never ended: it waits for a lock that the caller holds.</exception>
    public static void Run(Action action)
    {
        var task = Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        if (!((IAsyncResult)task).AsyncWaitHandle.WaitOne(Limits.Long)) throw new TimeoutException("The other thread still waits: a lock is held.");
        task.GetAwaiter().GetResult();
    }
}
