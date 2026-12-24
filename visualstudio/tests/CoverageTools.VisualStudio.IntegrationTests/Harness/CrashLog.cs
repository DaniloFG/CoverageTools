using System.Diagnostics.Eventing.Reader;
using System.Globalization;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// What Windows writes in its event log about a program that crashes: the error, the module that it happened in and, when that was in managed code, the
/// stack.
/// </summary>
internal static class CrashLog
{
    private const string Crash = "Application Error";
    private const string ManagedCrash = ".NET Runtime";

    // Another process writes it, and may do so a moment after the end of the program is seen.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>The last entry of each kind about a program, line by line.</summary>
    /// <param name="program">The name of its file.</param>
    /// <param name="since">When it started: an older entry is about another crash.</param>
    public static IReadOnlyList<string> Read(string program, DateTime since)
    {
        var start = since.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        var query = new EventLogQuery(
            "Application",
            PathType.LogName,
            $"*[System[Provider[@Name='{Crash}' or @Name='{ManagedCrash}'] and TimeCreated[@SystemTime>='{start}']]]");
        var entries = new Dictionary<string, string[]>();
        try
        {
            Wait.Until($"Windows to write about a crash of {program}", () => (entries = Find(query, program)).ContainsKey(Crash), Limit);
        }
        catch (TimeoutException late)
        {
            entries[Crash] = [late.Message];
        }

        return [.. entries.Values.SelectMany(lines => lines)];
    }

    private static Dictionary<string, string[]> Find(EventLogQuery query, string program)
    {
        // The oldest comes first, and the last of each kind stays.
        var found = new Dictionary<string, string[]>();
        using var reader = new EventLogReader(query);
        while (reader.ReadEvent() is { } entry)
        {
            using (entry)
            {
                // The sentences are of whoever wrote it, and may not be installed. The values are always there.
                var text = entry.FormatDescription() ?? string.Join("\n", entry.Properties.Select(property => property.Value));
                if (text.IndexOf(program, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(line => $"  {line.Trim()}");
                    found[entry.ProviderName] = [$"{entry.TimeCreated:HH:mm:ss.fff} {entry.ProviderName}", .. lines];
                }
            }
        }

        return found;
    }
}
