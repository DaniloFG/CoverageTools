using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>Waits for what Visual Studio does in its own time. A wait that runs out says what never came.</summary>
public static class Wait
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(200);

    /// <summary>Reads until there is something to return.</summary>
    /// <param name="what">What is waited for, to complete the sentence "timed out waiting for ...".</param>
    /// <param name="read">Returns null while it is not there yet.</param>
    /// <param name="limit">How long to insist.</param>
    /// <param name="state">What to add to the message when the time runs out: what was there instead.</param>
    public static T For<T>(string what, Func<T?> read, TimeSpan limit, Func<string>? state = null)
        where T : class
    {
        var clock = Stopwatch.StartNew();
        Exception? last;
        do
        {
            try
            {
                if (read() is { } value)
                {
                    return value;
                }

                last = null;
            }
            catch (Exception error) when (IsTransient(error))
            {
                last = error;
            }

            Thread.Sleep(Interval);
        }
        while (clock.Elapsed < limit);

        var message = $"Timed out after {limit.TotalSeconds:0} s waiting for {what}.";
        if (state is not null)
        {
            message += $" {state()}";
        }

        throw new TimeoutException(last is null ? message : $"{message} Last error: {last.Message}", last);
    }

    /// <summary>Checks until the condition holds.</summary>
    public static void Until(string what, Func<bool> condition, TimeSpan limit, Func<string>? state = null) =>
        For(what, () => condition() ? what : null, limit, state);

    // Elements disappear while they are read and Visual Studio refuses calls while it is busy: neither is an answer.
    private static bool IsTransient(Exception error) => error is COMException or ElementNotAvailableException or InvalidOperationException;
}
