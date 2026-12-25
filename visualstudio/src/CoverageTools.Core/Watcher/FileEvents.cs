using System.ComponentModel;
using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Watcher;

public enum FileEventKind
{
    Created,
    Changed,
    Deleted,
}

/// <summary>Something happened to a path inside a folder that is open.</summary>
public sealed class FileEvent
{
    private readonly Lazy<PathKind> _kindOnDisk;

    /// <param name="kindOf">Asked at most once, when someone wants to know.</param>
    public FileEvent(FileEventKind kind, string path, RootFolder folder, string relativePath, Func<PathKind> kindOf)
    {
        Kind = kind;
        Path = path;
        Folder = folder;
        RelativePath = relativePath;
        Name = relativePath.Substring(relativePath.LastIndexOf('/') + 1);
        _kindOnDisk = new Lazy<PathKind>(kindOf);
    }

    public FileEventKind Kind { get; }

    public string Path { get; }

    /// <summary>The innermost folder that holds the path.</summary>
    public RootFolder Folder { get; }

    /// <summary>The path inside the folder, with forward slashes; "" for the folder itself.</summary>
    public string RelativePath { get; }

    public string Name { get; }

    /// <summary>What the path is now. Waits for the disk the first time, for all who listen together.</summary>
    public PathKind KindOnDisk => _kindOnDisk.Value;
}

/// <summary>The file events of the folders that are open.</summary>
public interface IFileEvents : IDisposable
{
    /// <summary>
    /// Raised one at a time, on a pool thread. Paths under <c>.git</c> and <c>.vs</c> and excluded ones never get here, except for the settings of a folder
    /// (<see cref="WorkspaceSettings.RelativePath"/>) and what they are in.
    /// </summary>
    event Action<FileEvent>? Raised;

    /// <summary>Events of a folder were lost: there were more than fit. What is known of it has to be read again.</summary>
    event Action<RootFolder>? Lost;

    /// <summary>Watches these folders, and no other, from now on.</summary>
    /// <param name="exclude">The globs of each folder, by its path.</param>
    void Watch(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, IReadOnlyList<string>> exclude);
}

/// <summary>One <see cref="FileSystemWatcher"/> per folder, shared by discovery and the report watcher. It has no timer.</summary>
/// <remarks>
/// <para>
/// A folder that is not there, or no longer, is waited for with a watcher of the nearest one above it. <see cref="Lost"/> is raised for it when it
/// goes and when it is back.
/// </para>
/// <para>Safe on several threads at once.</para>
/// </remarks>
public sealed class FileEvents : IFileEvents
{
    /// <summary>The most that works everywhere, folders on the network included.</summary>
    private const int BufferSize = 64 * 1024;

    /// <summary>So many watchers of one folder may break, one after the other, before any of them tells anything.</summary>
    private const int MaxFailures = 3;

    private readonly Action<string> _log;
    private readonly Func<string, PathKind> _kindOf;
    private readonly Func<string, FileSystemWatcher> _makeWatcher;
    private readonly PathRules _rules = PathRules.Current;

    /// <summary>
    /// What the watchers tell and is not left out. Their own threads do no more than to put it here, or the system runs out of room for the next events.
    /// </summary>
    private readonly SerialQueue _told;

    /// <summary>Held while watchers are made and ended, which waits for the disk. What a watcher tells never needs it.</summary>
    private readonly object _gate = new();

    private readonly List<FolderWatch> _watches = [];
    private volatile WatchedFolders _folders = WatchedFolders.None;
    private bool _isDisposed;
    private bool _hasLoggedListener;

    /// <param name="log">Gets a message when a folder cannot be watched.</param>
    public FileEvents(Action<string> log)
        : this(log, path => new DiskReader().KindOf(path), path => new FileSystemWatcher(path))
    {
    }

    internal FileEvents(Action<string> log, Func<string, PathKind> kindOf, Func<string, FileSystemWatcher> makeWatcher)
    {
        _log = log;
        _kindOf = kindOf;
        _makeWatcher = makeWatcher;
        _told = new SerialQueue(LogUnexpected);
    }

    /// <inheritdoc />
    public event Action<FileEvent>? Raised;

    /// <inheritdoc />
    public event Action<RootFolder>? Lost;

    /// <inheritdoc />
    /// <remarks>Waits for the disk. A folder that was watched before keeps its watcher, so none of its events is missed.</remarks>
    public void Watch(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, IReadOnlyList<string>> exclude)
    {
        lock (_gate)
        {
            if (_isDisposed) return;
            _folders = new WatchedFolders(folders, exclude, _rules);
            foreach (var gone in _watches.Where(watch => _folders.At(watch.Path) is null).ToArray())
            {
                gone.Stop();
                _watches.Remove(gone);
            }
            foreach (var path in folders.Select(folder => folder.Path).Where(path => _watches.All(watch => watch.Path != path)).ToArray())
            {
                var watch = new FolderWatch(this, path);
                _watches.Add(watch);
                watch.Start();
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _isDisposed = true;
            _folders = WatchedFolders.None;
            foreach (var watch in _watches) watch.Stop();
            _watches.Clear();
        }
    }

    /// <summary>On the thread of the watcher. What matters to nobody ends here, and most of a build or an installation does.</summary>
    private void Tell(FolderWatch from, FileEventKind kind, string path)
    {
        var folders = _folders;
        if (PlaceOf(from, path, folders) is not { } place) return;
        _told.Post(() =>
        {
            var current = _folders;
            if (current != folders)
            {
                if (PlaceOf(from, path, current) is not { } other) return;
                place = other;
            }
            Raise(Raised, new FileEvent(kind, path, place.Folder, place.RelativePath, () => _kindOf(path)));
        });
    }

    /// <summary>Null, too, for what the watcher of another folder tells: that of a folder around this one sees the same.</summary>
    private static Place? PlaceOf(FolderWatch from, string path, WatchedFolders folders) =>
        folders.Above(path)?.Path == from.Path ? folders.LocateEvent(path) : null;

    private void TellLost(FolderWatch watch)
    {
        if (_folders.At(watch.Path) is { } folder) Raise(Lost, folder);
    }

    /// <summary>The watcher of a folder no longer works, or the folder that is waited for may be there.</summary>
    private void Restart(FolderWatch watch, FileSystemWatcher watcher, Exception? error)
    {
        bool hasGaps;
        lock (_gate) hasGaps = watch.Restart(watcher, error);
        // Only now: what is written while the folder is searched must be told, too.
        if (hasGaps) TellLost(watch);
    }

    /// <summary>What nobody else catches: on the thread of a watcher or of the pool, it would take Visual Studio with it.</summary>
    private void LogUnexpected(Exception error) => _log($"Unexpected error: {error}");

    private void Raise<T>(Action<T>? listeners, T what)
    {
        foreach (var listener in listeners?.GetInvocationList() ?? [])
        {
            try
            {
                ((Action<T>)listener)(what);
            }
            catch (Exception error)
            {
                // It must keep nobody else from this event, nor anybody from the next.
                if (!_hasLoggedListener) _log($"A file event listener failed: {error}");
                _hasLoggedListener = true;
            }
        }
    }

    /// <summary>Watches one folder or, while it is not there, for it to come. Its members are called under the gate.</summary>
    private sealed class FolderWatch(FileEvents owner, string path)
    {
        private FileSystemWatcher? _watcher;
        private bool _isThere;

        /// <summary>How many watchers broke, one after the other, without telling anything.</summary>
        private int _failures;
        private volatile bool _hasTold;

        public string Path => path;

        public void Start()
        {
            while (true)
            {
                Stop();
                if (NearestFolder() is not { } nearest)
                {
                    Log("the folder does not exist");
                    return;
                }
                try
                {
                    _isThere = nearest == path;
                    _watcher = owner._makeWatcher(nearest);
                    if (_isThere) SeeEverything(_watcher);
                    else WaitForNext(_watcher, nearest);
                    _watcher.EnableRaisingEvents = true;
                }
                catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or Win32Exception)
                {
                    Stop();
                    if (!Directory.Exists(nearest)) continue; // It went away meanwhile.
                    Log(error.Message);
                    return;
                }
                // What came before the watcher was there was told by nobody.
                if (_isThere || NearestFolder() == nearest) return;
            }
        }

        public void Stop()
        {
            _watcher?.Dispose();
            _watcher = null;
            _isThere = false;
        }

        /// <summary>Starts over, unless that has happened since. Gives whether events of the folder may have been missed.</summary>
        public bool Restart(FileSystemWatcher watcher, Exception? error)
        {
            if (watcher != _watcher) return false;
            var wasThere = _isThere;
            _failures = (_hasTold ? 0 : _failures) + (error is null ? 0 : 1);
            _hasTold = false;
            if (_failures > MaxFailures)
            {
                Stop();
                Log(error!.Message);
                return wasThere;
            }
            Start();
            return wasThere || _isThere;
        }

        private string? NearestFolder()
        {
            for (var at = path; ; at = owner._rules.DirName(at))
            {
                if (Directory.Exists(at)) return at;
                if (owner._rules.DirName(at) == at) return null;
            }
        }

        private void SeeEverything(FileSystemWatcher watcher)
        {
            watcher.IncludeSubdirectories = true;
            watcher.InternalBufferSize = BufferSize;
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;
            watcher.Created += (_, e) => Tell(FileEventKind.Created, e.FullPath);
            watcher.Changed += (_, e) => Tell(FileEventKind.Changed, e.FullPath);
            watcher.Deleted += (_, e) => Tell(FileEventKind.Deleted, e.FullPath);
            watcher.Renamed += (_, e) =>
            {
                // Windows gives only one of the names when the two do not come together. On .NET Framework, OldFullPath can throw.
                if (e.OldName is not null) Tell(FileEventKind.Deleted, PathOf(e.OldName));
                if (e.Name is not null) Tell(FileEventKind.Created, e.FullPath);
            };
            watcher.Error += (_, e) => owner._told.Post(() =>
            {
                // After too many events at once, and only then, it goes on by itself.
                if (e.GetException() is InternalBufferOverflowException) owner.TellLost(this);
                else owner.Restart(this, watcher, e.GetException());
            });
        }

        private void WaitForNext(FileSystemWatcher watcher, string nearest)
        {
            var next = owner._rules.RelativePosix(nearest, path).Split('/')[0];
            watcher.NotifyFilter = NotifyFilters.DirectoryName;
            watcher.Created += OnNew;
            watcher.Renamed += (_, e) => OnNew(watcher, e);
            watcher.Error += (_, e) => owner._told.Post(() => owner.Restart(this, watcher, e.GetException()));

            void OnNew(object sender, FileSystemEventArgs e)
            {
                if (!owner._rules.Comparer.Equals(e.Name, next)) return;
                _hasTold = true;
                owner._told.Post(() => owner.Restart(this, watcher, null));
            }
        }

        private string PathOf(string name) => owner._rules.IsSeparator(path[path.Length - 1]) ? path + name : path + owner._rules.Separator + name;

        private void Tell(FileEventKind kind, string changed)
        {
            _hasTold = true;
            try
            {
                owner.Tell(this, kind, changed);
            }
            catch (Exception error)
            {
                owner.LogUnexpected(error);
            }
        }

        private void Log(string message) => owner._log($"Could not watch {path} for changes: {message}");
    }
}
