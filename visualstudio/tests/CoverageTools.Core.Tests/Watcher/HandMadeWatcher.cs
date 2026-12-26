using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

/// <summary>A watcher of a real folder that a test makes tell things by hand, too: errors, above all, which are hard to come by.</summary>
internal sealed class HandMadeWatcher : FileSystemWatcher
{
    private volatile bool _isDisposed;

    /// <param name="hearsDisk">
    /// Without it, it tells only what it is made to. With it, Windows also tells, some time later, what happened just before anyone watched: that a folder
    /// changed when another was made in it, for one.
    /// </param>
    public HandMadeWatcher(string path, bool hearsDisk)
        : base(path)
    {
        // What is told by hand passes no filter.
        if (!hearsDisk) Filter = "nothing has this name";
    }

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
            case WatcherChangeTypes.Renamed:
                OnRenamed((RenamedEventArgs)e);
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
