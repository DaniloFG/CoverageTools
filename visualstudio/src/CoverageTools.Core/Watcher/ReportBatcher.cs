namespace CoverageTools.Core.Watcher;

public enum IngestResult
{
    Ok,

    /// <summary>The report could not be read, perhaps because it is still being written: worth one more attempt.</summary>
    Retry,
    Drop,
}

public sealed record BatcherOptions
{
    /// <summary>How long a group is quiet before its reports are read.</summary>
    public required TimeSpan Debounce { get; init; }

    /// <summary>How long after a failed attempt the only other one is made.</summary>
    public required TimeSpan RetryDelay { get; init; }

    public required Func<string, string> GroupOf { get; init; }

    /// <summary>Whether every directory of a group gives a report; otherwise, the default, the whole group gives one at a time.</summary>
    public Func<string, bool> IngestsMany { get; init; } = _ => false;

    public required Func<string, bool> IsSuppressed { get; init; }

    /// <summary>Takes in a report of a group. One that throws counts as <see cref="IngestResult.Drop"/>.</summary>
    public required Func<string, string, CancellationToken, Task<IngestResult>> Ingest { get; init; }

    public required IClock Clock { get; init; }
}

/// <summary>
/// Puts the events of reports in groups, one per project, waits for a group to be quiet, takes in its best report and makes one more attempt at one
/// that could not be read. Timers exist only while something waits.
/// </summary>
/// <remarks>
/// Safe on several threads at once. The callbacks are called on pool threads, under no lock; those of one group, one at a time.
/// </remarks>
public sealed class ReportBatcher : IDisposable
{
    public ReportBatcher(BatcherOptions options)
    {
    }

    /// <summary>A report was written.</summary>
    public void Push(string reportPath) => throw new NotImplementedException();

    /// <summary>Drops what waits and cancels what runs.</summary>
    public void Dispose() => throw new NotImplementedException();
}
