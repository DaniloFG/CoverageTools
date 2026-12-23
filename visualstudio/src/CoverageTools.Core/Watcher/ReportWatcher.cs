using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Watcher;

/// <summary>What a <see cref="ReportWatcher"/> works with.</summary>
public sealed record ReportWatcherServices
{
    public required IFileEvents Events { get; init; }

    public required IReportLoader Reports { get; init; }

    public required ICoverageSink Coverage { get; init; }

    public required Func<IFileReader> MakeReader { get; init; }

    /// <summary>The projects known now: a report belongs to the nearest one above it.</summary>
    public required Func<IReadOnlyList<Project>> Projects { get; init; }

    public required Func<string, bool> IsSuppressed { get; init; }

    public required Action<string> Log { get; init; }

    public required IClock Clock { get; init; }
}

/// <summary>
/// Takes in the coverage reports that others write (a terminal, a script, a build): the file events that match the report globs, once each project has
/// been quiet for a while. Reports that are already there when a folder is opened are not read, nor old ones in a folder that is moved in. A
/// <c>.coverage</c> of Python is left alone, whatever the globs say: it takes an interpreter to read, and nothing runs without being asked to.
/// </summary>
/// <remarks>Safe on several threads at once.</remarks>
public sealed class ReportWatcher : IDisposable
{
    public ReportWatcher(ReportWatcherServices services)
    {
    }

    /// <summary>The folders to take reports from, and the settings of each by its path. What waits is dropped.</summary>
    public void Watch(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, Settings> settings) => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();
}
