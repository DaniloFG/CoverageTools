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
    public void Push(string reportPath)
    {
        var key = _options.GroupOf(reportPath);
        if (_options.IsSuppressed(key)) return;
        lock (_lock)
        {
            if (_disposed) return;
            if (!_groups.TryGetValue(key, out var group))
            {
                group = new Group(key);
                _groups.Add(key, group);
            }
            group.Written[reportPath] = ++_pushes;
            Wait(group, _options.Debounce);
        }
    }

    /// <summary>Drops what waits and cancels what runs.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var group in _groups.Values) StopWaiting(group);
            _groups.Clear();
        }
        // Not disposed: an ingestion that still runs may yet ask its token.
        _end.Cancel();
    }

    /// <summary>One report for each place: the first format by priority, and the last one written among equals.</summary>
    private static Report[] BestOf(IEnumerable<Report> written)
    {
        var best = new Dictionary<string, Report>(StringComparer.Ordinal);
        foreach (var report in written.OrderBy(report => report.Push))
            if (!best.TryGetValue(report.Place, out var other) || Rank(report.Path) <= Rank(other.Path)) best[report.Place] = report;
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

    /// <summary>Under the lock: calls <see cref="Flush"/> after a while, in place of what was waited for before.</summary>
    private void Wait(Group group, TimeSpan delay)
    {
        StopWaiting(group);
        // A timer that is cancelled may have started: this is how its callback is told from that of the current one.
        var wait = new object();
        group.Wait = wait;
        group.Timer = _options.Clock.After(delay, () => Flush(group, wait));
    }

    private static void StopWaiting(Group group)
    {
        group.Timer?.Dispose();
        group.Timer = null;
        group.Wait = null;
    }

    private void Flush(Group group, object wait)
    {
        var suppressed = _options.IsSuppressed(group.Key);
        var many = !suppressed && _options.IngestsMany(group.Key);
        lock (_lock)
        {
            if (group.Wait != wait) return;
            StopWaiting(group);
            if (!suppressed)
            {
                var written = BestOf(group.Written.Select(entry => new Report(many ? DirectoryOf(entry.Key) : "", entry.Key, entry.Value)));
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
                    if (group.Failed.Length > 0 && group.Wait is null) Wait(group, _options.RetryDelay);
                    if (group.Wait is null) _groups.Remove(group.Key);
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
    private sealed record Report(string Place, string Path, long Push)
    {
        /// <summary>Whether it could not be read once.</summary>
        public bool IsSecond { get; init; }
    }

    private sealed class Group(string key)
    {
        public string Key => key;

        /// <summary>The reports written since the group was last quiet, with the number of the last event of each.</summary>
        public Dictionary<string, long> Written { get; } = new(StringComparer.Ordinal);

        /// <summary>Those that could not be read and are worth another attempt.</summary>
        public Report[] Failed { get; set; } = [];

        /// <summary>Those chosen to be taken in.</summary>
        public Report[] Ready { get; set; } = [];

        /// <summary>Whether something is being taken in.</summary>
        public bool IsBusy { get; set; }

        /// <summary>What the timer that runs is known by; null when none does.</summary>
        public object? Wait { get; set; }

        public IDisposable? Timer { get; set; }
    }
}
