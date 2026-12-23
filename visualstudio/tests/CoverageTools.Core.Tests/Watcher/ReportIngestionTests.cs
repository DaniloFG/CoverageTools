using CoverageTools.Core.Parsers;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

public class ReportIngestionTests
{
    private readonly Recorder _coverage = new();
    private readonly List<string> _log = [];

    [Fact]
    public void A_report_none_of_whose_files_is_found_keeps_the_earlier_coverage_and_says_so_once()
    {
        Assert.False(ReportIngestion.Apply(_coverage, "k", new ParsedReport([], "", 3), "/r/lcov.info", _log.Add));

        Assert.Empty(_coverage.Replaced);
        Assert.Equal(
            "Kept the earlier coverage: none of the 3 file(s) in /r/lcov.info could be found in the workspace "
            + "(paths outside the workspace, or files that no longer exist).",
            Assert.Single(_log));
    }

    [Fact]
    public void An_empty_report_that_dropped_nothing_and_one_with_files_replace_what_there_was()
    {
        Assert.True(ReportIngestion.Apply(_coverage, "a", new ParsedReport([], "", 0), "/r", _log.Add));
        Assert.True(ReportIngestion.Apply(_coverage, "b", new ParsedReport([new FileBuilder("/a.js").Build()], "", 2), "/r", _log.Add));

        Assert.Equal([("a", 0), ("b", 1)], _coverage.Replaced);
        Assert.Empty(_log);
    }

    private sealed class Recorder : ICoverageSink
    {
        public List<(string Key, int Files)> Replaced { get; } = [];

        public void Replace(string key, IReadOnlyList<FileCoverage> files) => Replaced.Add((key, files.Count));

        public void Union(string key, IReadOnlyList<FileCoverage> files) => throw new NotSupportedException();
    }
}
