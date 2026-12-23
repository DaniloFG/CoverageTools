using System.Diagnostics;
using System.IO;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// The story of a run, each line with its time. It goes to harness.log as well as to the console, because the test
/// runner keeps the console to itself and a run that is killed loses it.
/// </summary>
public static class HarnessLog
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly object Gate = new();
    private static readonly string File = Path.Combine(HarnessSettings.ResultsDirectory, "harness.log");

    public static void Write(string text)
    {
        var line = $"[{Clock.Elapsed.TotalSeconds,6:0.0}] {text}{Environment.NewLine}";
        lock (Gate)
        {
            Console.Write(line);
            System.IO.File.AppendAllText(File, line);
        }
    }

    /// <summary>Runs a step and writes down how long it took, whether or not it worked.</summary>
    public static T Time<T>(string step, Func<T> action)
    {
        var started = Clock.Elapsed;
        Write($"{step}...");
        var outcome = "failed";
        try
        {
            var result = action();
            outcome = "done";
            return result;
        }
        finally
        {
            Write($"{step}: {outcome} in {(Clock.Elapsed - started).TotalSeconds:0.0} s");
        }
    }

    public static void Time(string step, Action action) => Time(step, () =>
    {
        action();
        return true;
    });
}
