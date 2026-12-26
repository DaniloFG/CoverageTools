using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Watcher;

/// <summary>What a <see cref="ReportWatcher"/> works with.</summary>
public sealed record ReportWatcherServices
{
    public required IFileEvents Events { get; init; }

    public required IReportLoader Reports { get; init; }

    public required ICoverageSink Coverage { get; init; }

    /// <summary>Gives what one key of <see cref="Coverage"/> holds to another, unless that one was replaced later.</summary>
    public required Action<string, string> Move { get; init; }

    public required Func<IFileReader> MakeReader { get; init; }

    /// <summary>
    /// The projects known now: a report belongs to the nearest one above it. Null until the first search for them has ended; none when it failed.
    /// </summary>
    public required Func<IReadOnlyList<Project>?> Projects { get; init; }

    public required Func<string, bool> IsSuppressed { get; init; }

    public required Action<string> Log { get; init; }

    public required IClock Clock { get; init; }
}

/// <summary>
/// Takes in the coverage reports that others write (a terminal, a script, a build): the file events that match the report globs, once each project has
/// been quiet for a while. Reports that are already there when a folder is opened are not read, nor old ones in a folder that is moved in. A
/// <c>.coverage</c> of Python is left alone, whatever the globs say: it takes an interpreter to read, and nothing runs without being asked to.
/// </summary>
/// <remarks>
/// <para>
/// A folder that is moved in, or created faster than it can be watched, brings one event, its own. So created paths that may be folders are looked at,
/// once it has been quiet for a while, and searched. So is a whole folder when its events were lost.
/// </para>
/// <para>
/// Whose a report is, is only known once the projects are: until the first search for them has ended, reports wait. The coverage of a report that no
/// project owned goes to its project if one is found later.
/// </para>
/// <para>Safe on several threads at once.</para>
/// </remarks>
public sealed class ReportWatcher : IDisposable
{
    /// <summary>At most this many created paths wait to be looked at. The earlier ones, which are the outer ones, are kept.</summary>
    private const int MaxCreated = 1000;

    /// <summary>At most this many of them are looked at, the outermost.</summary>
    private const int MaxSearched = 200;

    /// <summary>In a created folder, the time of at most this many reports is asked for.</summary>
    private const int MaxFound = 200;

    /// <summary>At most this many recent reports of a created folder are read.</summary>
    private const int MaxRead = 50;

    /// <summary>More reports than this are never written while something is open; what is known of them starts over instead of growing.</summary>
    private const int MaxKnown = 10_000;

    /// <summary>What the groups of the reports that no project owns begin with. Every results directory in one gives a report.</summary>
    private const string Unowned = "dir:";

    /// <summary>How long nothing is written before a report is read, or nothing is created before folders are searched.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(750);

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    /// <summary>How long ago a report may have been written that is found by a search.</summary>
    private static readonly TimeSpan Recent = TimeSpan.FromMinutes(1);

    private readonly ReportWatcherServices _services;
    private readonly PathRules _rules;
    private readonly ReportBatcher _batcher;

    /// <summary>The projects behind each key that several share (see <see cref="Owner"/>).</summary>
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _sharedKeys = new(StringComparer.Ordinal);

    /// <summary>When the last event of each report came, whatever was done about it.</summary>
    private readonly ConcurrentDictionary<string, DateTime> _lastEvents;

    private readonly object _lock = new();

    /// <summary>The created paths that may be folders, and the order in which they came.</summary>
    private readonly Dictionary<string, (int Order, FileEvent Event)> _created;

    /// <summary>The folders whose events were lost, and when that began.</summary>
    private readonly Dictionary<string, DateTime> _lost;

    /// <summary>The events of reports whose projects are not known yet, as they came: the report, and when.</summary>
    private readonly Queue<(string Path, DateTime At)> _waiting = new();

    /// <summary>Whether a thread is handing them over. It takes what the others bring meanwhile, too: so they keep their order.</summary>
    private bool _isPushing;

    /// <summary>By the key of coverage that no project owned, the report it was read from. Put in after the coverage, and taken out before it moves.</summary>
    private readonly Dictionary<string, string> _unowned = new(StringComparer.Ordinal);

    private readonly Countdown _untilSearch;
    private volatile Watched _watched = Watched.Nothing;

    /// <summary>Cancelled when nothing is watched any more.</summary>
    private CancellationTokenSource _open = new();
    private bool _disposed;

    public ReportWatcher(ReportWatcherServices services)
    {
        _services = services;
        _rules = services.MakeReader().Rules;
        _lastEvents = new ConcurrentDictionary<string, DateTime>(_rules.Comparer);
        _created = new Dictionary<string, (int, FileEvent)>(_rules.Comparer);
        _lost = new Dictionary<string, DateTime>(_rules.Comparer);
        _untilSearch = new Countdown(services.Clock, services.Log);
        _batcher = new ReportBatcher(new BatcherOptions
        {
            Debounce = Quiet,
            RetryDelay = RetryDelay,
            GroupOf = GroupOf,
            IngestsMany = group => group.StartsWith(Unowned, StringComparison.Ordinal),
            IsSuppressed = IsSuppressed,
            Ingest = (_, reportPath, _) => Task.FromResult(Ingest(reportPath)),
            Log = services.Log,
            Clock = services.Clock,
        });
        services.Events.Raised += OnEvent;
        services.Events.Lost += OnLost;
    }

    /// <summary>
    /// The folders to take reports from, and the settings of each by its path. A report that waits to be read is dropped when these do not ask for it.
    /// </summary>
    public void Watch(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, Settings> settings)
    {
        var watched = new Watched(folders, settings, _rules);
        CancellationTokenSource? closed = null;
        lock (_lock)
        {
            if (_disposed) return;
            _watched = watched;
            if (folders.Count == 0)
            {
                ForgetSearches();
                ForgetReports();
                _lastEvents.Clear();
                (closed, _open) = (_open, new CancellationTokenSource());
            }
        }
        closed?.Cancel();
    }

    /// <summary>To call when <see cref="ReportWatcherServices.Projects"/> are known, and each time they are other ones.</summary>
    public void ProjectsChanged()
    {
        PushWaiting();
        Adopt();
    }

    /// <summary>To call before all coverage is cleared: what was written while the projects were not known brings none any more.</summary>
    public void Forget()
    {
        lock (_lock) ForgetReports();
    }

    public void Dispose()
    {
        _services.Events.Raised -= OnEvent;
        _services.Events.Lost -= OnLost;
        lock (_lock)
        {
            _disposed = true;
            _watched = Watched.Nothing;
            ForgetSearches();
            ForgetReports();
        }
        _batcher.Dispose();
        _open.Cancel();
    }

    private void OnEvent(FileEvent e)
    {
        // A report that is gone brings no coverage, and takes none away.
        if (e.Kind == FileEventKind.Deleted || _watched.GlobsOf(e.Folder) is not { } globs) return;
        if (globs.IsReport(e.RelativePath)) Push(e.Path);
        else if (e.Kind == FileEventKind.Created && e.RelativePath.Length > 0 && FileNames.MayBeFolder(e.Name)) SearchLater(e);
    }

    private void OnLost(RootFolder folder)
    {
        if (_watched.GlobsOf(folder) is null) return;
        var now = _services.Clock.UtcNow;
        lock (_lock)
        {
            if (_disposed) return;
            if (!_lost.ContainsKey(folder.Path)) _lost.Add(folder.Path, now);
            SearchLater();
        }
    }

    private void Push(string reportPath)
    {
        var now = _services.Clock.UtcNow;
        if (_lastEvents.Count >= MaxKnown) _lastEvents.Clear();
        _lastEvents[reportPath] = now;
        lock (_lock)
        {
            if (_disposed) return;
            _waiting.Enqueue((reportPath, now));
        }
        // Asked after it waits: they may become known at any moment, and it must not miss that.
        if (_services.Projects() is not null) PushWaiting();
    }

    /// <summary>Not under the lock: the batcher asks whose a report is, and who answers may have a lock of its own.</summary>
    private void PushWaiting()
    {
        lock (_lock)
        {
            if (_isPushing) return;
            _isPushing = true;
        }
        try
        {
            // The folders and settings may be other ones, too.
            while (NextWaiting() is { } report)
                if (_watched.IsReport(report.Path)) _batcher.Push(report.Path, report.At);
        }
        catch
        {
            lock (_lock) _isPushing = false;
            throw;
        }
    }

    /// <summary>When none is left, whoever brings the next one hands it over.</summary>
    private (string Path, DateTime At)? NextWaiting()
    {
        lock (_lock)
        {
            _isPushing = _waiting.Count > 0;
            return _isPushing ? _waiting.Dequeue() : null;
        }
    }

    /// <summary>Gives what was read from reports that no project owned to those that own them now.</summary>
    private void Adopt()
    {
        KeyValuePair<string, string>[] unowned;
        lock (_lock) unowned = _unowned.ToArray();
        foreach (var report in unowned)
        {
            if (OwnerKeyOf(report.Value) is not { } owner) continue;
            lock (_lock) _unowned.Remove(report.Key);
            _services.Move(report.Key, owner);
        }
    }

    /// <summary>Under the lock.</summary>
    private void ForgetReports()
    {
        _waiting.Clear();
        _unowned.Clear();
    }

    private void SearchLater(FileEvent created)
    {
        lock (_lock)
        {
            if (_disposed) return;
            var isKnown = _created.TryGetValue(created.Path, out var known);
            if (!isKnown && _created.Count >= MaxCreated) return;
            // The last event: what the path was is asked once for each.
            _created[created.Path] = (isKnown ? known.Order : _created.Count, created);
            SearchLater();
        }
    }

    /// <summary>Under the lock.</summary>
    private void SearchLater() => _untilSearch.Start(Quiet, Search);

    /// <summary>Under the lock.</summary>
    private void ForgetSearches()
    {
        _untilSearch.Stop();
        _created.Clear();
        _lost.Clear();
    }

    private void Search(object run)
    {
        KeyValuePair<string, DateTime>[] lost;
        FileEvent[] created;
        CancellationToken cancellationToken;
        lock (_lock)
        {
            if (!_untilSearch.IsOver(run)) return;
            lost = _lost.ToArray();
            created = _created.Values.OrderBy(path => path.Order).Select(path => path.Event).ToArray();
            cancellationToken = _open.Token;
            ForgetSearches();
        }

        foreach (var folder in lost) SearchLost(folder.Key, folder.Value, cancellationToken);
        var searched = new HashSet<string>(lost.Select(folder => folder.Key).Concat(created.Select(e => e.Path)), _rules.Comparer);
        foreach (var e in created.Where(e => !IsBelowAny(e.Path, searched)).Take(MaxSearched)) SearchCreated(e, cancellationToken);
    }

    private bool IsBelowAny(string path, HashSet<string> folders)
    {
        var at = path;
        while (_rules.DirName(at) is var above && above != at)
        {
            if (folders.Contains(above)) return true;
            at = above;
        }
        return false;
    }

    /// <summary>Reads what was written in a folder since its events were lost, but for the reports whose last event was not.</summary>
    private void SearchLost(string folder, DateTime since, CancellationToken cancellationToken)
    {
        var files = _services.MakeReader();
        foreach (var report in ReportsIn(folder, files, cancellationToken))
        {
            if (files.LastWriteTimeUtc(report) is not { } written || written < since - Recent) continue;
            if (!_lastEvents.TryGetValue(report, out var seen) || seen < written) Push(report);
        }
    }

    private void SearchCreated(FileEvent created, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || created.KindOnDisk != PathKind.Directory) return;
        var since = _services.Clock.UtcNow - Recent;
        var files = _services.MakeReader();
        var recent = ReportsIn(created.Path, files, cancellationToken)
            .Take(MaxFound)
            .Where(report => files.LastWriteTimeUtc(report) >= since)
            .Take(MaxRead)
            .ToArray();
        foreach (var report in recent) Push(report);
    }

    private IEnumerable<string> ReportsIn(string folder, IFileReader files, CancellationToken cancellationToken)
    {
        var watched = _watched;
        if (watched.GlobsAt(folder) is not { } globs) return [];
        try
        {
            return files.Find(folder, globs.Names, globs.ExcludeAnywhere, cancellationToken).Where(watched.IsReport);
        }
        catch (OperationCanceledException)
        {
            return [];
        }
    }

    /// <summary>The project a report is of, or its results directory: only one report of a group is read at a time.</summary>
    private string GroupOf(string reportPath) => OwnerKeyOf(reportPath) ?? Unowned + Attribution.ResultsRootOf(reportPath, _rules);

    private string? OwnerKeyOf(string reportPath)
    {
        if (Attribution.OwnerOf(reportPath, _services.Projects() ?? [], _rules) is not { } owner) return null;
        if (owner.Projects.Count > 1) _sharedKeys[owner.Key] = owner.Projects;
        return owner.Key;
    }

    /// <summary>A run of any of the projects that share a key may be what wrote its reports.</summary>
    private bool IsSuppressed(string group) =>
        _sharedKeys.TryGetValue(group, out var projects) ? projects.Any(_services.IsSuppressed) : _services.IsSuppressed(group);

    private IngestResult Ingest(string reportPath)
    {
        CancellationToken cancellationToken;
        lock (_lock) cancellationToken = _open.Token;
        if (!IsWanted()) return IngestResult.Drop;
        ParsedReport report;
        try
        {
            report = _services.Reports.Load(reportPath, _watched.Roots, cancellationToken);
        }
        catch (Exception error)
        {
            if (error is NotCoverageReportException || !IsWanted()) return IngestResult.Drop;
            if (error is ReportParseException)
            {
                _services.Log($"Could not read the coverage report {reportPath} yet: {error.Message}");
                return IngestResult.Retry;
            }
            _services.Log($"Could not load the coverage report {reportPath}: {error.Message}");
            return IngestResult.Drop;
        }
        if (!IsWanted()) return IngestResult.Drop;

        var owner = OwnerKeyOf(reportPath);
        var key = owner ?? Attribution.UnownedKey(reportPath, report.Signature, _rules);
        if (!ReportIngestion.Apply(_services.Coverage, key, report, reportPath, _services.Log)) return IngestResult.Ok;
        if (owner is null)
        {
            lock (_lock) _unowned[key] = reportPath;
            Adopt(); // Its project may have been found while it was read.
        }
        _services.Log(FormattableString.Invariant($"Loaded {reportPath} ({report.Files.Count} file(s))."));
        return IngestResult.Ok;

        // Reading may take long, and what is open is another thing in the end.
        bool IsWanted() => !cancellationToken.IsCancellationRequested && _watched.IsReport(reportPath);
    }

    /// <summary>What one call of <see cref="Watch"/> asks for. Immutable.</summary>
    private sealed class Watched
    {
        private readonly WatchedFolders _folders;
        private readonly Dictionary<string, ReportGlobs> _globs = new(StringComparer.Ordinal);

        public Watched(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, Settings> settings, PathRules rules)
        {
            Roots = folders.Select(folder => folder.Path).ToArray();
            _folders = new WatchedFolders(folders, settings.ToDictionary(folder => folder.Key, folder => folder.Value.Exclude), rules);
            foreach (var folder in Roots)
                if (settings[folder] is { WatchEnabled: true, WatchGlobs.Count: > 0 } own) _globs[folder] = new ReportGlobs(own);
        }

        public static Watched Nothing { get; } = new([], new Dictionary<string, Settings>(), PathRules.Current);

        public IReadOnlyList<string> Roots { get; }

        /// <summary>Which files of a folder are reports; null when none is to be read.</summary>
        public ReportGlobs? GlobsOf(RootFolder folder) => _globs.TryGetValue(folder.Path, out var globs) ? globs : null;

        /// <summary>The same for the folder that holds a path. Null, too, for a path that is left out.</summary>
        public ReportGlobs? GlobsAt(string path) => _folders.Locate(path) is { } place ? GlobsOf(place.Folder) : null;

        public bool IsReport(string path) =>
            _folders.Locate(path) is { } place && GlobsOf(place.Folder) is { } globs && globs.IsReport(place.RelativePath);
    }

    private sealed class ReportGlobs(Settings settings)
    {
        private const string AnyFolder = "**/";

        private readonly GlobSet _globs = new(settings.WatchGlobs);

        /// <summary>What a folder is searched for: the names the globs end in, in any folder.</summary>
        public IReadOnlyList<string> Names { get; } = settings.WatchGlobs.Select(glob => AnyFolder + NameIn(glob)).Distinct().ToArray();

        /// <summary>The excludes that hold for the paths inside any folder, too. They keep a search from going where it need not.</summary>
        public IReadOnlyList<string> ExcludeAnywhere { get; } =
        [
            .. WatchedFolders.NeverWatched,
            .. settings.Exclude.Where(glob => glob.Replace('\\', '/').StartsWith(AnyFolder, StringComparison.Ordinal)),
        ];

        public bool IsReport(string relativePath) =>
            ReportFormats.Of(relativePath) is not (null or ReportFormat.CoveragePy) && _globs.IsMatch(relativePath);

        /// <summary>What a glob says of the name of a file; <c>*</c> when it ends in any path, or in one of several.</summary>
        private static string NameIn(string glob)
        {
            var normalized = glob.Replace('\\', '/');
            var name = normalized.Substring(normalized.LastIndexOf('/') + 1);
            var groups = 0;
            for (var i = 0; i < normalized.Length - name.Length; i++) groups += normalized[i] switch { '{' => 1, '}' => -1, _ => 0 };
            return name.Length == 0 || name == "**" || groups > 0 ? "*" : name;
        }
    }
}
