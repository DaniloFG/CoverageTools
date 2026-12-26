namespace CoverageTools.Core.Tests.Runner;

/// <summary>Waiting in tests: for something that must come, and for something that must not.</summary>
internal static class Waits
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>A task that must end; a test that would hang fails instead.</summary>
    public static async Task Soon(this Task task)
    {
        if (await Task.WhenAny(task, Task.Delay(Limit)) != task) throw new TimeoutException("What the test waits for did not end.");
        await task;
    }

    /// <inheritdoc cref="Soon(Task)"/>
    public static async Task<T> Soon<T>(this Task<T> task)
    {
        await Soon((Task)task);
        return await task;
    }

    /// <summary>Waits until something other threads bring about holds.</summary>
    public static async Task Until(Func<bool> condition)
    {
        for (var end = DateTime.UtcNow + Limit; !condition(); await Task.Delay(5))
            Assert.True(DateTime.UtcNow < end, "What the test waits for did not happen.");
    }

    /// <summary>Gives what must not happen the time to happen. A test that passes for want of time never fails for it.</summary>
    public static Task AWhile() => Task.Delay(50);
}
