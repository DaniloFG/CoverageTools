using System.Diagnostics;

namespace CoverageTools.Core.Tests.Adapters;

/// <summary>
/// Files that nobody would write: 400 KB, for which anything quadratic takes minutes, and what is read once a second at most. What counts is the
/// time of the processor, which does not grow when the machine is busy with something else. That of the tests that run meanwhile is in it.
/// </summary>
internal static class Hostile
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public static string Text(string start, string repeated, string end = "") =>
        start + string.Concat(Enumerable.Repeat(repeated, 400_000 / repeated.Length)) + end;

    public static void IsReadInOnePass(Action read)
    {
        var before = ProcessorTime();
        read();
        Check(before);
    }

    public static async Task IsReadInOnePassAsync(Func<Task> read)
    {
        var before = ProcessorTime();
        await read();
        Check(before);
    }

    private static void Check(TimeSpan before) => Assert.InRange(ProcessorTime() - before, TimeSpan.Zero, Limit);

    private static TimeSpan ProcessorTime()
    {
        using var process = Process.GetCurrentProcess();
        return process.TotalProcessorTime;
    }
}
