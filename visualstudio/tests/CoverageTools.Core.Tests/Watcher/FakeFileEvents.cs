using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

/// <summary>File events that the test makes, told on its own thread. What reaches the listeners is sorted out as for those of the disk.</summary>
internal sealed class FakeFileEvents(PathRules rules, Func<string, PathKind> kindOf) : IFileEvents
{
    private volatile WatchedFolders _folders = WatchedFolders.None;

    public event Action<FileEvent>? Raised;

    public event Action<RootFolder>? Lost;

    /// <summary>What each call of <see cref="Watch"/> asked for: the globs that leave paths out, by folder.</summary>
    public ConcurrentQueue<IReadOnlyDictionary<string, IReadOnlyList<string>>> Watched { get; } = new();

    public Action? OnWatch { get; init; }

    public bool IsDisposed { get; private set; }

    public int Listeners => (Raised?.GetInvocationList().Length ?? 0) + (Lost?.GetInvocationList().Length ?? 0);

    public void Watch(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, IReadOnlyList<string>> exclude)
    {
        OnWatch?.Invoke();
        _folders = new WatchedFolders(folders, exclude, rules);
        Watched.Enqueue(exclude);
    }

    public void Raise(FileEventKind kind, string path)
    {
        if (_folders.LocateEvent(path) is { } place) Raised?.Invoke(new FileEvent(kind, path, place.Folder, place.RelativePath, () => kindOf(path)));
    }

    public void Lose(RootFolder folder) => Lost?.Invoke(folder);

    public void Dispose()
    {
        _folders = WatchedFolders.None;
        IsDisposed = true;
    }
}
