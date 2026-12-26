using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Watcher;

/// <summary>What a <see cref="ProjectDiscovery"/> works with.</summary>
public sealed record ProjectDiscoveryServices
{
    public required IDiscovery Discovery { get; init; }

    public required IFileEvents Events { get; init; }

    /// <summary>A new reader for each discovery and each refresh, as adapters remember what they read through one.</summary>
    public required Func<IFileReader> MakeReader { get; init; }

    /// <summary>What is looked for, asked when a discovery starts; null when nothing is open.</summary>
    public required Func<DiscoveryRequest?> Request { get; init; }

    /// <summary>The projects are other ones. Called on a pool thread, one at a time.</summary>
    public required Action<DiscoveryState> Changed { get; init; }

    public required Action<string> Log { get; init; }

    public required IClock Clock { get; init; }
}

/// <summary>
/// Keeps the projects up to date in the background: a new discovery, once things are quiet, after an event of a file that can add or remove a project,
/// and a refresh of one file or folder after any other event that matters. The only timer is that wait.
/// </summary>
/// <remarks>
/// <para>
/// Events are sorted out without a look at the disk. What was created or changed matters by its name: what a project around the path could take as
/// a test, and a Python test anywhere. What was deleted matters, whatever its name, when it is known (<see cref="DiscoveryState.Knows"/>). A new
/// path that may be a folder, which was moved in then, is the one thing the disk is asked about, and only a folder is looked into.
/// </para>
/// <para>Safe on several threads at once. One pool thread at a time does the work.</para>
/// </remarks>
public sealed class ProjectDiscovery : IDisposable
{
    /// <summary>With more paths than this to look at, one search is cheaper.</summary>
    private const int MaxPending = 200;

    /// <summary>
    /// With more new paths than this waiting for the disk to tell what they are, one search follows instead, once the burst is over. A question is
    /// far less than a search, so there may be many; when this many wait, the disk does not keep up.
    /// </summary>
    private const int MaxAsked = 1_000;

    /// <summary>How long nothing that can add or remove a project happens before the search.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(750);

    private readonly ProjectDiscoveryServices _services;
    private readonly NoFiles _noFiles;
    private readonly CancellationTokenSource _end = new();
    private readonly object _lock = new();
    private readonly Countdown _untilSearch;

    /// <summary>The paths to look at, in the order they came, and the last event of each.</summary>
    private readonly Queue<string> _pending = new();
    private readonly Dictionary<string, FileEvent> _events = new(StringComparer.Ordinal);

    /// <summary>The new paths that the disk has to tell about, whether they are folders.</summary>
    private readonly Queue<FileEvent> _created = new();

    /// <summary>The deleted paths, to be looked up in what is known once nothing is searched or looked at.</summary>
    private readonly Queue<FileEvent> _deleted = new();

    /// <summary>Whether the search that is due waits for the end of a burst: each new path that may be a folder puts it off.</summary>
    private bool _isBurst;

    /// <summary>The search that was asked for and has not started; whoever asks meanwhile gets it too.</summary>
    private TaskCompletionSource<bool>? _next;
    private DiscoveryState? _state;
    private bool _isBusy;
    private bool _isSearching;
    private bool _isDisposed;

    public ProjectDiscovery(ProjectDiscoveryServices services)
    {
        _services = services;
        _noFiles = new NoFiles(services.MakeReader().Rules);
        _untilSearch = new Countdown(services.Clock, services.Log);
        services.Events.Raised += OnEvent;
        services.Events.Lost += OnLost;
    }

    /// <summary>What is known now; null before the first discovery ends.</summary>
    public DiscoveryState? Current
    {
        get
        {
            lock (_lock) return _state;
        }
    }

    /// <summary>Whether something is searched or looked at, or will be without another event.</summary>
    internal bool IsBusy
    {
        get
        {
            lock (_lock) return _isBusy;
        }
    }

    /// <summary>Under the lock: whether a search is due that sees what happens now. One that waits for the end of a burst may be far off.</summary>
    private bool IsDue => _untilSearch.IsRunning && !_isBurst;

    /// <summary>Discovers at once, and gives a task that ends with that discovery, also when it fails.</summary>
    /// <remarks>While another discovery runs, this one comes after it: what that one has read may be old.</remarks>
    public Task DiscoverAsync()
    {
        lock (_lock)
        {
            if (_isDisposed) return Task.CompletedTask;
            _next ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Work();
            return _next.Task;
        }
    }

    /// <summary>Discovers once things are quiet.</summary>
    public void Schedule() => Schedule(isBurst: false);

    public void Dispose()
    {
        _services.Events.Raised -= OnEvent;
        _services.Events.Lost -= OnLost;
        TaskCompletionSource<bool>? next;
        lock (_lock)
        {
            _isDisposed = true;
            _untilSearch.Stop();
            Forget();
            next = _next;
            _next = null;
        }
        next?.SetResult(false);
        _end.Cancel();
    }

    private void Schedule(bool isBurst)
    {
        lock (_lock)
        {
            if (_isDisposed) return;
            _isBurst = isBurst;
            // It sees what waits, but for what cannot wait until a burst is over.
            if (isBurst) _created.Clear();
            else Forget();
            _untilSearch.Start(Quiet, run =>
            {
                lock (_lock)
                {
                    if (!_untilSearch.IsOver(run)) return;
                    _isBurst = false;
                }
                _ = DiscoverAsync();
            });
        }
    }

    private void OnLost(RootFolder folder) => Schedule();

    private void OnEvent(FileEvent e)
    {
        if (_services.Discovery.IsMarkerFile(e.Name)) Schedule();
        else if (e.Kind == FileEventKind.Deleted) OnDeleted(e);
        else if (MayBeNewFolder(e)) AskLater(e);
        else if (MayBeTest(e)) LookAt(e);
    }

    /// <summary>A folder does not change, it is created or deleted; what is in one that was moved is told by nobody.</summary>
    private static bool MayBeNewFolder(FileEvent e) =>
        e.Kind == FileEventKind.Created && e.RelativePath.Length > 0 && FileNames.MayBeFolder(e.Name);

    private bool MayBeTest(FileEvent e)
    {
        var name = e.Name;
        if (FileNames.IsPythonTest(name)) return true;
        var isCSharp = FileNames.IsCSharp(name);
        var isNode = FileNames.IsNode(name);
        if (!isCSharp && !isNode && !FileNames.IsPython(name)) return false;
        DiscoveryState? state;
        lock (_lock) state = _isSearching ? null : _state;
        // Whose it is will be known when the search has ended, which may find its project for the first time.
        return state is null || state.Projects.Any(project => project.SupportsPartial
            && _noFiles.Rules.IsWithin(project.Directory, e.Path)
            && project.Ecosystem switch
            {
                Ecosystem.Dotnet => isCSharp, // Only what is in it tells whether it has tests.
                Ecosystem.Node => isNode && IsTestByName(state, project, e.Path),
                _ => false,
            });
    }

    private bool IsTestByName(DiscoveryState state, Project project, string path) =>
        state.Request?.Adapters.FirstOrDefault(adapter => adapter.Id == project.Adapter)?.IsTestFile(project, path, _noFiles) == true;

    private void OnDeleted(FileEvent e)
    {
        lock (_lock)
        {
            if (_isDisposed || IsDue || e.RelativePath.Length == 0) return;
            _deleted.Enqueue(e);
            // What is searched or looked at just now may have found it while it was there.
            if (!_isBusy) LookUpDeleted();
        }
    }

    /// <summary>
    /// Under the lock. They come before what was created since: on Windows both may be one file, renamed in letter case only, and there under either name.
    /// </summary>
    private void LookUpDeleted()
    {
        if (_deleted.Count == 0) return;
        var since = _pending.Select(path => _events[path]).ToArray();
        ForgetPending();
        while (_deleted.Count > 0)
        {
            var e = _deleted.Dequeue();
            if (_state?.Knows(e.Path) == true) LookAt(e);
        }
        foreach (var e in since.Where(e => !_events.ContainsKey(e.Path))) LookAt(e);
    }

    private void AskLater(FileEvent e)
    {
        lock (_lock)
        {
            if (_isDisposed || IsDue) return;
            if (!_isBurst && _created.Count < MaxAsked)
            {
                _created.Enqueue(e);
                Work();
            }
            // The first search, which still runs, sees it itself.
            else if (_state is not null) Schedule(isBurst: true);
        }
    }

    private void LookAt(FileEvent e)
    {
        lock (_lock)
        {
            if (_isDisposed || IsDue) return;
            if (!_events.ContainsKey(e.Path)) _pending.Enqueue(e.Path);
            _events[e.Path] = e;
            if (_pending.Count <= MaxPending)
            {
                Work();
                return;
            }
            // A build or a checkout. The first search, which still runs, sees it itself.
            ForgetPending();
            if (_state is not null) Schedule(isBurst: MayBeNewFolder(e));
        }
    }

    /// <summary>Under the lock.</summary>
    private void ForgetPending()
    {
        _pending.Clear();
        _events.Clear();
    }

    /// <summary>Under the lock.</summary>
    private void Forget()
    {
        ForgetPending();
        _created.Clear();
        _deleted.Clear();
    }

    /// <summary>Under the lock: sees to it that what is asked for is done.</summary>
    private void Work()
    {
        if (_isBusy) return;
        _isBusy = true;
        ThreadPool.QueueUserWorkItem(static discovery => ((ProjectDiscovery)discovery!).WorkOn(), this);
    }

    private void WorkOn()
    {
        while (true)
        {
            TaskCompletionSource<bool>? search;
            FileEvent? created = null;
            FileEvent? changed = null;
            DiscoveryState? state;
            lock (_lock)
            {
                (search, _next, state) = (_next, null, _state);
                _isSearching = search is not null;
                if (_isSearching) Forget(); // It sees what has happened until now.
                else LookUpDeleted();
                if (state is not null && _created.Count > 0)
                {
                    created = _created.Dequeue();
                }
                else if (state is not null && _pending.Count > 0)
                {
                    var path = _pending.Dequeue();
                    changed = _events[path];
                    _events.Remove(path);
                }
                else if (search is null)
                {
                    _isBusy = false;
                    return;
                }
            }
            if (created is not null) Ask(created);
            else if (changed is not null) Refresh(state!, changed);
            else Discover();
            search?.SetResult(true);
        }
    }

    private void Discover()
    {
        try
        {
            var state = _services.Request() is { } request ? _services.Discovery.Discover(request, _services.MakeReader(), _end.Token) : null;
            if (!Keep(state) || state is null) return;
            _services.Changed(state);
            _services.Log(FormattableString.Invariant($"Discovery finished: {state.Projects.Count} project(s)."));
        }
        catch (Exception error)
        {
            // Whatever it is, what is known stays, and the next search may do better.
            if (!_end.IsCancellationRequested) _services.Log($"Project discovery failed: {error.Message}");
        }
    }

    /// <summary>Only a folder is looked into. A file of such a name changes nothing here.</summary>
    private void Ask(FileEvent created)
    {
        try
        {
            if (created.KindOnDisk != PathKind.Directory) return;
            lock (_lock)
            {
                // The search after a burst sees it itself.
                if (!_isBurst) LookAt(created);
            }
        }
        catch (Exception error)
        {
            _services.Log($"Could not re-evaluate {created.Path}: {error.Message}");
        }
    }

    private void Refresh(DiscoveryState state, FileEvent changed)
    {
        try
        {
            var refresh = _services.Discovery.Refresh(state, changed.Path, new EventFiles(changed, _services.MakeReader()), _end.Token);
            if (refresh.Rediscover) Schedule();
            else if (refresh.State != state && Keep(refresh.State)) _services.Changed(refresh.State);
        }
        catch (Exception error)
        {
            if (!_end.IsCancellationRequested) _services.Log($"Could not re-evaluate {changed.Path}: {error.Message}");
        }
    }

    /// <summary>Gives whether there is still somebody to tell.</summary>
    private bool Keep(DiscoveryState? state)
    {
        lock (_lock)
        {
            if (!_isDisposed) _state = state;
            return !_isDisposed;
        }
    }

    /// <summary>The disk, but for what the path of an event is: that was looked up for all who listen, or will be.</summary>
    private sealed class EventFiles(FileEvent e, IFileReader files) : IFileReader
    {
        public PathRules Rules => files.Rules;

        public string? ReadText(string path) => files.ReadText(path);

        public PathKind KindOf(string path) => path == e.Path ? e.KindOnDisk : files.KindOf(path);

        public IReadOnlyList<string> Find(
            string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default) =>
            files.Find(directory, include, exclude, cancellationToken);

        public DateTime? LastWriteTimeUtc(string path) => files.LastWriteTimeUtc(path);
    }

    /// <summary>For the adapters that know a test by its name: with this, asking them reads nothing.</summary>
    private sealed class NoFiles(PathRules rules) : IFileReader
    {
        public PathRules Rules => rules;

        public string? ReadText(string path) => null;

        public PathKind KindOf(string path) => PathKind.Missing;

        public IReadOnlyList<string> Find(
            string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default) => [];

        public DateTime? LastWriteTimeUtc(string path) => null;
    }
}
