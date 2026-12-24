using System.Diagnostics;

namespace CoverageTools.Core.Tests.Model;

/// <summary>
/// For input that is made to hurt, and for threads that might wait for each other. The work is done as in Visual Studio, on a thread with a
/// stack of 1 MB, and has to end in a time that is plenty when it grows with the input, and not enough when it grows with its square.
/// </summary>
internal static class Bounded
{
    /// <summary>How long the texts of such input are.</summary>
    public const int Size = 400_000;

    /// <summary>By the clock, and far from what a busy machine takes: only threads that wait for each other get there.</summary>
    public static readonly TimeSpan Ceiling = TimeSpan.FromMinutes(2);

    /// <summary>Of the processor, whose time does not grow on a busy machine. What the tests that run meanwhile use is in it.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public static T Run<T>(Func<T> work)
    {
        var result = default(T);
        Run(() => { result = work(); });
        return result!;
    }

    public static void Run(Action work)
    {
        Exception? failure = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    work();
                }
                catch (Exception error)
                {
                    failure = error;
                }
            },
            maxStackSize: 1 << 20) { IsBackground = true };
        var clock = Stopwatch.StartNew();
        var before = ProcessorTime();
        thread.Start();
        while (!thread.Join(TimeSpan.FromMilliseconds(100)))
        {
            var used = ProcessorTime() - before;
            Assert.True(
                used < Limit && clock.Elapsed < Ceiling,
                $"Still at work after {used.TotalSeconds:F0} seconds of the processor and {clock.Elapsed.TotalSeconds:F0} by the clock.");
        }
        Assert.Null(failure);
    }

    /// <summary>What the process has used so far.</summary>
    public static TimeSpan ProcessorTime()
    {
        using var process = Process.GetCurrentProcess();
        return process.TotalProcessorTime;
    }

    /// <summary>A text over and over, up to <see cref="Size"/>.</summary>
    public static string Repeat(string text) => string.Concat(Enumerable.Repeat(text, Size / text.Length));
}
