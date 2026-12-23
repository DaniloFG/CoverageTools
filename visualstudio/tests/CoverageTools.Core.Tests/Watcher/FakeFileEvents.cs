using CoverageTools.Core.Adapters;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

/// <summary>File events that the test makes, told on its own thread. What reaches the listeners is sorted out as for those of the disk.</summary>
internal sealed class FakeFileEvents(PathRules rules, Func<string, PathKind> kindOf) : IFileEvents
{
    private WatchedFolders _folders = WatchedFolders.None;

    public event Action<FileEvent>? Raised;

    public event Action<RootFolder>? Lost;

    public int Listeners => (Raised?.GetInvocationList().Length ?? 0) + (Lost?.GetInvocationList().Length ?? 0);

    public void Watch(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, IReadOnlyList<string>> exclude) =>
        _folders = new WatchedFolders(folders, exclude, rules);

    public void Raise(FileEventKind kind, string path)
    {
        if (_folders.Locate(path) is { } place) Raised?.Invoke(new FileEvent(kind, path, place.Folder, place.RelativePath, () => kindOf(path)));
    }

    public void Lose(RootFolder folder) => Lost?.Invoke(folder);

    public void Dispose()
    {
    }
}
