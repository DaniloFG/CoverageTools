using CoverageTools.Core.Parsers;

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

    public required Action<string> Log { get; init; }

    public required IClock Clock { get; init; }
}

/// <summary>
/// Puts the events of reports in groups, one per project, waits for a group to be quiet, takes in its best report and makes one more attempt at one
/// that could not be read. Timers exist only while something waits.
/// </summary>
/// <remarks>
/// Safe on several threads at once. The callbacks are called under no lock: <see cref="BatcherOptions.GroupOf"/> and
/// <see cref="BatcherOptions.IsSuppressed"/> by <see cref="Push"/> too, and the others on pool threads. Of one group, one report is taken in at a time.
/// </remarks>
public sealed class ReportBatcher : IDisposable
{
    private readonly BatcherOptions _options;
    private readonly object _lock = new();
    private readonly Dictionary<string, Group> _groups = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _end = new();
    private long _pushes;
    private bool _disposed;

    public ReportBatcher(BatcherOptions options) => _options = options;

    /// <summary>How many groups have something that waits or is being taken in.</summary>
    internal int GroupCount
    {
        get
        {
            lock (_lock) return _groups.Count;
        }
    }

    /// <summary>A report was written.</summary>
    /// <param name="at">When, if the event waited to be pushed: each burst takes the place of the one before it, as it would have done then.</param>
    public void Push(string reportPath, DateTime? at = null)
    {
        var written = at ?? _options.Clock.UtcNow;
        var key = _options.GroupOf(reportPath);
        if (_options.IsSuppressed(key)) return;
        lock (_lock)
        {
            if (_disposed) return;
            if (!_groups.TryGetValue(key, out var group))
            {
                group = new Group(key, _options);
                _groups.Add(key, group);
            }
            if (written - group.LastEvent >= _options.Debounce) group.Burst++;
            group.LastEvent = written;
            group.Written[reportPath] = (++_pushes, group.Burst);
            FlushAfter(_options.Debounce, group);
        }
    }

    /// <summary>Drops what waits and cancels what runs.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var group in _groups.Values) group.Wait.Stop();
            _groups.Clear();
        }
        // Not disposed: an ingestion that still runs may yet ask its token.
        _end.Cancel();
    }

    /// <summary>One report for each place: of its last burst, the first format by priority, and the last one written among equals.</summary>
    private static Report[] BestOf(IEnumerable<Report> written)
    {
        var best = new Dictionary<string, Report>(StringComparer.Ordinal);
        foreach (var report in written.OrderBy(report => report.Push))
        {
            if (!best.TryGetValue(report.Place, out var other) || report.Burst != other.Burst || Rank(report.Path) <= Rank(other.Path))
                best[report.Place] = report;
        }
        return best.Values.OrderBy(report => report.Push).ToArray();
    }

    /// <summary>The newer reports, and before them the older ones of the places that have no newer one.</summary>
    private static Report[] Join(IEnumerable<Report> older, IReadOnlyCollection<Report> newer) => [.. NotReplaced(older, newer), .. newer];

    private static IEnumerable<Report> NotReplaced(IEnumerable<Report> older, IEnumerable<Report> newer)
    {
        var places = new HashSet<string>(newer.Select(report => report.Place), StringComparer.Ordinal);
        return older.Where(report => !places.Contains(report.Place));
    }

    private static int Rank(string reportPath)
    {
        var format = ReportFormats.Of(reportPath);
        var rank = 0;
        while (rank < ReportFormats.Priority.Count && ReportFormats.Priority[rank] != format) rank++;
        return rank;
    }

    /// <summary>Under the lock.</summary>
    private void FlushAfter(TimeSpan time, Group group) => group.Wait.Start(time, run => Flush(group, run));

    private void Flush(Group group, object run)
    {
        var suppressed = _options.IsSuppressed(group.Key);
        var many = !suppressed && _options.IngestsMany(group.Key);
        lock (_lock)
        {
            if (!group.Wait.IsOver(run)) return;
            if (!suppressed)
            {
                var written = BestOf(group.Written.Select(
                    entry => new Report(many ? DirectoryOf(entry.Key) : "", entry.Key, entry.Value.Push, entry.Value.Burst)));
                group.Ready = Join(group.Ready, Join(group.Failed, written));
            }
            group.Written.Clear();
            group.Failed = [];
            if (group.IsBusy) return;
            group.IsBusy = true;
        }
        _ = IngestReadyAsync(group);
    }

    private static string DirectoryOf(string reportPath) => reportPath.Substring(0, reportPath.LastIndexOfAny(['/', '\\']) + 1);

    /// <summary>Takes in what is ready, and what gets ready meanwhile.</summary>
    private async Task IngestReadyAsync(Group group)
    {
        while (true)
        {
            var suppressed = _options.IsSuppressed(group.Key);
            Report[] reports;
            lock (_lock)
            {
                if (_disposed) return;
                reports = suppressed ? [] : group.Ready;
                group.Ready = [];
                if (reports.Length == 0)
                {
                    group.IsBusy = false;
                    if (group.Failed.Length > 0 && !group.Wait.IsRunning) FlushAfter(_options.RetryDelay, group);
                    if (!group.Wait.IsRunning) _groups.Remove(group.Key);
                    return;
                }
                group.Failed = NotReplaced(group.Failed, reports).ToArray();
            }
            var failed = new List<Report>();
            foreach (var report in reports)
            {
                if (_end.IsCancellationRequested) return;
                var result = await IngestAsync(group.Key, report.Path).ConfigureAwait(false);
                if (result == IngestResult.Retry && !report.IsSecond) failed.Add(report with { IsSecond = true });
            }
            lock (_lock) group.Failed = Join(group.Failed, failed);
        }
    }

    private async Task<IngestResult> IngestAsync(string group, string reportPath)
    {
        try
        {
            return await _options.Ingest(group, reportPath, _end.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return IngestResult.Drop;
        }
    }

    /// <param name="Place">Of the reports with the same one, only one is taken in: the directory where every directory gives one, "" otherwise.</param>
    /// <param name="Push">The number of its last event.</param>
    /// <param name="Burst">That of the burst of its last event.</param>
    private sealed record Report(string Place, string Path, long Push, int Burst)
    {
        /// <summary>Whether it could not be read once.</summary>
        public bool IsSecond { get; init; }
    }

    private sealed class Group(string key, BatcherOptions options)
    {
        public string Key => key;

        /// <summary>For the group to be quiet, or for the time of another attempt.</summary>
        public Countdown Wait { get; } = new(options.Clock, options.Log);

        /// <summary>The reports written since the group was last quiet, with the numbers of the last event of each and of its burst.</summary>
        public Dictionary<string, (long Push, int Burst)> Written { get; } = new(StringComparer.Ordinal);

        /// <summary>The number of the last burst: events with less than the quiet time from each to the next.</summary>
        public int Burst { get; set; }

        /// <summary>When the last event came.</summary>
        public DateTime LastEvent { get; set; }

        /// <summary>Those that could not be read and are worth another attempt.</summary>
        public Report[] Failed { get; set; } = [];

        /// <summary>Those chosen to be taken in.</summary>
        public Report[] Ready { get; set; } = [];

        /// <summary>Whether something is being taken in.</summary>
        public bool IsBusy { get; set; }
    }
}
