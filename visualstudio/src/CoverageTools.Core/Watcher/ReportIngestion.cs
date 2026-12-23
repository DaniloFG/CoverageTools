using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Watcher;

/// <summary>Any thread but the UI thread.</summary>
public static class ReportIngestion
{
    /// <summary>
    /// Stores a report under <paramref name="key"/> in place of what the key had. A report none of whose files was found (one of a build
    /// server or a container) changes nothing: what was there stays, and the log says so.
    /// </summary>
    /// <returns>Whether the report was stored.</returns>
    public static bool Apply(ICoverageSink coverage, string key, ParsedReport report, string reportPath, Action<string> log) =>
        throw new NotImplementedException();
}
