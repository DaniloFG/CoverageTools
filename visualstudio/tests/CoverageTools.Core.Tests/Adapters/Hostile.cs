using System.Diagnostics;

namespace CoverageTools.Core.Tests.Adapters;

/// <summary>Files that nobody would write: 400 KB for which anything quadratic takes minutes, and what is read once a few milliseconds.</summary>
internal static class Hostile
{
    public static string Text(string start, string repeated, string end = "") =>
        start + string.Concat(Enumerable.Repeat(repeated, 400_000 / repeated.Length)) + end;

    public static void IsReadInOnePass(Action read)
    {
        var clock = Stopwatch.StartNew();
        read();
        Check(clock);
    }

    public static async Task IsReadInOnePassAsync(Func<Task> read)
    {
        var clock = Stopwatch.StartNew();
        await read();
        Check(clock);
    }

    private static void Check(Stopwatch clock) => Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"It took {clock.Elapsed}.");
}
