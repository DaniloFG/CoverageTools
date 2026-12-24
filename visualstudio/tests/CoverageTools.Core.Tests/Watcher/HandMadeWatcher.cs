using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

/// <summary>A watcher of a real folder that a test makes tell things by hand, too: errors, above all, which are hard to come by.</summary>
internal sealed class HandMadeWatcher(string path) : FileSystemWatcher(path)
{
    private volatile bool _isDisposed;

    public bool IsDisposed => _isDisposed;

    /// <param name="name">The path from the folder.</param>
    public void Tell(FileEventKind kind, string name) => Tell(Args(kind, name));

    public void Tell(FileSystemEventArgs e)
    {
        switch (e.ChangeType)
        {
            case WatcherChangeTypes.Created:
                OnCreated(e);
                break;
            case WatcherChangeTypes.Changed:
                OnChanged(e);
                break;
            case WatcherChangeTypes.Deleted:
                OnDeleted(e);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(e), e.ChangeType, null);
        }
    }

    public void TellRenamed(string? oldName, string? name) => OnRenamed(new RenamedEventArgs(WatcherChangeTypes.Renamed, Path, name, oldName));

    public void Fail(Exception error) => OnError(new ErrorEventArgs(error));

    public FileSystemEventArgs Args(FileEventKind kind, string name) => new(
        kind switch
        {
            FileEventKind.Created => WatcherChangeTypes.Created,
            FileEventKind.Changed => WatcherChangeTypes.Changed,
            _ => WatcherChangeTypes.Deleted,
        },
        Path,
        name.Replace('/', System.IO.Path.DirectorySeparatorChar));

    protected override void Dispose(bool disposing)
    {
        _isDisposed = true;
        base.Dispose(disposing);
    }
}
