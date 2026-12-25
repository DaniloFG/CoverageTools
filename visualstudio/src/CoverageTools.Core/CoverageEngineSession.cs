using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core;

/// <summary>What a session tells the engine, on any thread and under its lock: nothing of this may do more than take note.</summary>
internal sealed record CoverageEngineSessionEvents(Action<string> Log, Action DiscoveryChanged, Action CoverageChanged);

/// <summary>
/// What is open, from when it is opened until it is closed: the settings of its folders, its projects, its coverage, and what keeps all that up to date.
/// Whatever ends after it was closed changes only this, and tells nobody.
/// </summary>
/// <remarks>Any thread. No member waits for the disk: what does is done on a pool thread, one thing at a time.</remarks>
internal sealed class CoverageEngineSession
{
    /// <summary>How long the settings of a folder are not written before they are read again.</summary>
    private static readonly TimeSpan QuietSettings = TimeSpan.FromMilliseconds(750);

    /// <summary>How long the coverage does not change before that is told.</summary>
    private static readonly TimeSpan QuietCoverage = TimeSpan.FromMilliseconds(150);

    private readonly EngineServices _services;
    private readonly CoverageEngineSessionEvents _tell;
    private readonly PathRules _rules;
    private readonly CoverageStore _store;
    private readonly RunSuppressions _suppressions;
    private readonly IFileEvents _fileEvents;
    private readonly ProjectDiscovery _projects;
    private readonly ReportWatcher _reports;
    private readonly TestFileCache _testFiles = new();
    private readonly TaskCompletionSource<bool> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>What may wait for the disk.</summary>
    private readonly SerialQueue _work = new();

    private readonly object _lock = new();
    private readonly Countdown _untilRead;
    private readonly Countdown _untilPublished;
    private WorkspaceRoots _roots;
    private EngineSettings _user;

    /// <summary>The settings files that were read, by folder.</summary>
    private IReadOnlyDictionary<string, SettingsFile> _files = new Dictionary<string, SettingsFile>();

    /// <summary>The mode that was asked for last, until the user or the repository changes to another one.</summary>
    private RunMode? _askedMode;
    private DiscoveryStatus _discovery = new(DiscoveryPhase.Searching, [], PathSet.Empty);

    /// <summary>What <see cref="_discovery"/> tells of; null when no search has ended well.</summary>
    private DiscoveryState? _state;

    /// <summary>The roots of the search that started last.</summary>
    private WorkspaceRoots? _searched;
    private CoverageSnapshot _coverage = CoverageSnapshot.Empty;
    private bool _isClosed;

    /// <summary>What is watched and searched; null before that. Written by one piece of work at a time.</summary>
    private volatile Watched? _watched;

    public CoverageEngineSession(
        EngineOptions options, EngineServices services, WorkspaceRoots roots, EngineSettings user, CoverageEngineSessionEvents tell)
    {
        (_services, _roots, _user, _tell) = (services, roots, user, tell);
        _rules = services.MakeReader().Rules;
        _untilRead = new Countdown(services.Clock, tell.Log);
        _untilPublished = new Countdown(services.Clock, tell.Log);
        _suppressions = new RunSuppressions(services.Clock);
        _store = new CoverageStore(tell.Log, _rules);
        _store.Changed += (_, _) => PublishOnceQuiet();
        _fileEvents = services.MakeFileEvents(tell.Log);
        _fileEvents.Raised += OnFileEvent;
        _fileEvents.Lost += OnLost;
        _projects = new ProjectDiscovery(new ProjectDiscoveryServices
        {
            Discovery = services.Discovery,
            Events = _fileEvents,
            MakeReader = services.MakeReader,
            Request = Request,
            Changed = OnProjectsChanged,
            Log = tell.Log,
            Clock = services.Clock,
        });
        _reports = new ReportWatcher(new ReportWatcherServices
        {
            Events = _fileEvents,
            Reports = services.Reports,
            Coverage = _store,
            Move = _store.Move,
            MakeReader = services.MakeReader,
            Projects = () => Discovery is { Phase: DiscoveryPhase.Ready } known ? known.Projects : null,
            IsSuppressed = _suppressions.IsSuppressed,
            Log = tell.Log,
            Clock = services.Clock,
        });
        Runner = services.MakeProjectRunner(new ProjectRunnerServices
        {
            Adapters = AdapterRegistry.ForRuns,
            Processes = services.MakeProcessRunner(),
            Reports = services.Reports,
            Coverage = _store,
            MakeReader = services.MakeReader,
            Suppress = _suppressions.Suppress,
            Options = options,
        });
    }

    public InFlight InFlight { get; } = new();

    public IProjectRunner Runner { get; }

    /// <summary>Ends when the projects are known, or it is closed.</summary>
    public Task Ready => _ready.Task;

    public bool IsClosed
    {
        get
        {
            lock (_lock) return _isClosed;
        }
    }

    public WorkspaceRoots Roots
    {
        get
        {
            lock (_lock) return _roots;
        }
    }

    public DiscoveryStatus Discovery
    {
        get
        {
            lock (_lock) return _discovery;
        }
    }

    public CoverageSnapshot Coverage
    {
        get
        {
            lock (_lock) return _coverage;
        }
    }

    public RunSettings RunSettings
    {
        get
        {
            lock (_lock)
            {
                var settings = FileOf(_files, _roots.Folders[0].Path).Over(_user).Run;
                return _askedMode is { } mode ? settings with { Mode = mode } : settings;
            }
        }
    }

    /// <summary>To call once.</summary>
    public void Start() => Do(() => Update(mustSearch: true));

    public void Open(WorkspaceRoots roots)
    {
        lock (_lock)
        {
            if (roots.Equals(_roots)) return;
            _roots = roots;
        }
        Do(() => Update(mustSearch: true));
    }

    public void Configure(EngineSettings user)
    {
        lock (_lock)
        {
            ForgetAskedMode(_user.Run.Mode, user.Run.Mode);
            _user = user;
        }
        Do(() => Update(mustSearch: false));
    }

    /// <summary>How runs are scheduled from now on.</summary>
    public void Ask(RunMode mode)
    {
        lock (_lock) _askedMode = mode;
    }

    public void Rediscover() => _ = _projects.DiscoverAsync();

    /// <summary>The settings of a folder, or of the first one when it has none of its own.</summary>
    public Settings SettingsOf(string folder)
    {
        lock (_lock) return FileOf(_files, folder).Over(_user).Settings;
    }

    /// <summary>What to run for these paths, each project once. Looks them up on the disk.</summary>
    public IReadOnlyList<RunItem> ItemsAt(IReadOnlyList<string> paths)
    {
        DiscoveryState? state;
        lock (_lock) state = _state;
        if (state is null) return [];
        var files = _services.MakeReader();
        var items = new List<RunItem>();
        // Visual Studio also has items that are nowhere on the disk.
        foreach (var path in paths.Where(_rules.IsAbsolute))
        {
            var place = _rules.Resolve(_rules.Canonical(path));
            var kind = files.KindOf(place);
            if (kind != PathKind.Missing) items.AddRange(_services.Discovery.ResolveTarget(state, place, kind == PathKind.Directory));
        }
        return Batch.MergeItems(items, _rules);
    }

    /// <summary>Makes the coverage there is now the one that is told. Adds it up, which may take long.</summary>
    public void PublishCoverage()
    {
        lock (_lock) _untilPublished.Stop();
        var coverage = _store.Snapshot();
        lock (_lock)
        {
            if (_isClosed || coverage.Version <= _coverage.Version) return;
            _coverage = coverage;
            _tell.CoverageChanged();
        }
    }

    public void ClearCoverage()
    {
        _reports.Forget();
        _store.Clear();
        _ = Task.Run(PublishCoverage);
    }

    public void Close()
    {
        lock (_lock)
        {
            _isClosed = true;
            _untilRead.Stop();
            _untilPublished.Stop();
        }
        _ready.TrySetResult(false);
        Do(() =>
        {
            _reports.Dispose();
            _projects.Dispose();
            _fileEvents.Raised -= OnFileEvent;
            _fileEvents.Lost -= OnLost;
            _fileEvents.Dispose();
            _suppressions.Dispose();
        });
    }

    /// <summary>The file of a folder, or that of the first folder when it has none.</summary>
    private WorkspaceSettingsFile FileOf(IReadOnlyDictionary<string, SettingsFile> files, string folder) =>
        files.TryGetValue(folder, out var own) || files.TryGetValue(_roots.Folders[0].Path, out own) ? own.Settings : WorkspaceSettingsFile.Empty;

    /// <summary>One that changes to the mode that was asked for agrees with it: the user's options may only be keeping it.</summary>
    private void ForgetAskedMode(RunMode? before, RunMode? now)
    {
        if (now != before && now != _askedMode) _askedMode = null;
    }

    private void Do(Action action) => _work.Post(() =>
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            // On a pool thread, it would take Visual Studio with it.
            _tell.Log($"Unexpected error: {error}");
            lock (_lock) KnowNothing();
        }
    });

    /// <summary>Reads the settings of the folders, then watches and searches what is open with them.</summary>
    private void Update(bool mustSearch)
    {
        WorkspaceRoots roots;
        IReadOnlyDictionary<string, SettingsFile> files;
        lock (_lock)
        {
            if (_isClosed) return;
            (roots, files) = (_roots, _files);
        }
        files = Read(roots.Folders, files);
        Watched watched;
        lock (_lock)
        {
            if (_isClosed) return;
            ForgetAskedMode(FileOf(_files, roots.Folders[0].Path).RunMode, FileOf(files, roots.Folders[0].Path).RunMode);
            _files = files;
            watched = new Watched(roots, roots.Folders.ToDictionary(folder => folder.Path, folder => FileOf(files, folder.Path).Over(_user).Settings));
        }

        var before = _watched;
        _watched = watched;
        if (before is null || !watched.IsSameAs(before))
        {
            _reports.Watch(roots.Folders, watched.Settings);
            _fileEvents.Watch(roots.Folders, watched.Settings.ToDictionary(folder => folder.Key, folder => folder.Value.Exclude));
        }
        if (before is null) _tell.Log("Watching for coverage reports.");
        if (mustSearch || before is null || watched.MayHaveOtherProjectsThan(before)) _ = SearchAsync(roots);
    }

    /// <summary>The settings files there are. Of one that is broken now, or cannot be read, what it said before stays.</summary>
    private IReadOnlyDictionary<string, SettingsFile> Read(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, SettingsFile> known)
    {
        var files = _services.MakeReader();
        var read = new Dictionary<string, SettingsFile>();
        foreach (var folder in folders)
        {
            var path = _rules.Join(folder.Path, WorkspaceSettings.RelativePath);
            var text = files.ReadText(path);
            if (text is null && files.KindOf(path) != PathKind.File) continue;
            if (!known.TryGetValue(folder.Path, out var file) || file.Text != text)
                file = new SettingsFile(text, Parse(text, path) ?? file?.Settings ?? WorkspaceSettingsFile.Empty);
            read.Add(folder.Path, file);
        }
        return read;
    }

    private WorkspaceSettingsFile? Parse(string? text, string path)
    {
        if (text is not null) return WorkspaceSettingsFile.Read(text, path, _tell.Log);
        _tell.Log($"Could not read {path}.");
        return null;
    }

    private async Task SearchAsync(WorkspaceRoots roots)
    {
        await _projects.DiscoverAsync().ConfigureAwait(false);
        lock (_lock)
        {
            // One that did not fail has told what it found.
            if (roots.Equals(_roots)) KnowNothing();
        }
    }

    private DiscoveryRequest? Request()
    {
        if (_watched is not { } watched) return null;
        lock (_lock) _searched = watched.Roots;
        return new DiscoveryRequest
        {
            Folders = watched.Roots.Folders,
            Settings = watched.Settings,
            Adapters = _services.Adapters,
            SolutionPath = watched.Roots.SolutionPath,
            DotnetProjects = watched.Roots.DotnetProjects,
            TestFiles = _testFiles,
        };
    }

    private void OnProjectsChanged(DiscoveryState state)
    {
        lock (_lock)
        {
            // While a solution loads, it is opened again with each project: the projects are known when those of the last time are.
            if (_discovery.Phase != DiscoveryPhase.Searching || _roots.Equals(_searched)) Know(state);
        }
    }

    /// <summary>Under the lock: the first search ends without anything.</summary>
    private void KnowNothing()
    {
        if (_discovery.Phase == DiscoveryPhase.Searching) Know(null);
    }

    /// <summary>Under the lock.</summary>
    private void Know(DiscoveryState? state)
    {
        if (_isClosed) return;
        _state = state;
        _discovery = new DiscoveryStatus(DiscoveryPhase.Ready, state?.Projects ?? [], state?.RunnablePaths ?? PathSet.Empty);
        _ready.TrySetResult(true);
        _tell.DiscoveryChanged();
        Do(_reports.ProjectsChanged);
    }

    private void OnFileEvent(FileEvent e)
    {
        // Of a folder that is moved, or created faster than it can be watched, nothing is told but that.
        if (_rules.Comparer.Equals(e.RelativePath, WorkspaceSettings.RelativePath)
            || (e.Kind != FileEventKind.Changed && _rules.Comparer.Equals(e.RelativePath, WatchedFolders.SettingsFolder)))
        {
            ReadOnceQuiet();
        }
    }

    private void OnLost(RootFolder folder) => ReadOnceQuiet();

    private void ReadOnceQuiet() => StartOnceQuiet(_untilRead, QuietSettings, () => Do(() => Update(mustSearch: false)));

    private void PublishOnceQuiet() => StartOnceQuiet(_untilPublished, QuietCoverage, PublishCoverage);

    private void StartOnceQuiet(Countdown countdown, TimeSpan quiet, Action action)
    {
        lock (_lock)
        {
            if (_isClosed) return;
            countdown.Start(quiet, run =>
            {
                lock (_lock)
                {
                    if (!countdown.IsOver(run)) return;
                }
                action();
            });
        }
    }

    /// <param name="Text">Null when it could not be read.</param>
    private sealed record SettingsFile(string? Text, WorkspaceSettingsFile Settings);

    /// <param name="Settings">By folder.</param>
    private sealed record Watched(WorkspaceRoots Roots, IReadOnlyDictionary<string, Settings> Settings)
    {
        public bool IsSameAs(Watched other) => Roots.Equals(other.Roots) && Settings.All(folder => folder.Value.Equals(other.Settings[folder.Key]));

        /// <summary>With the same roots.</summary>
        public bool MayHaveOtherProjectsThan(Watched other) => Settings.Any(folder => !other.Settings.TryGetValue(folder.Key, out var before)
            || folder.Value.NestedProjects != before.NestedProjects
            || !folder.Value.Exclude.SequenceEqual(before.Exclude)
            || !folder.Value.Commands.SequenceEqual(before.Commands));
    }
}
