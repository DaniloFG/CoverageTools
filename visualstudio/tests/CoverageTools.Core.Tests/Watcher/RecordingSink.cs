namespace CoverageTools.Core.Tests.Watcher;

/// <summary>Remembers how many files each key was given.</summary>
internal sealed class RecordingSink : ICoverageSink
{
    public List<(string Key, int Files)> Replaced { get; } = [];

    public void Replace(string key, IReadOnlyList<FileCoverage> files) => Replaced.Add((key, files.Count));

    public void Union(string key, IReadOnlyList<FileCoverage> files) => throw new NotSupportedException("A report takes the place of what there was.");
}
