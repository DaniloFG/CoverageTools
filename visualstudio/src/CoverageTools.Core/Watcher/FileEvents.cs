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
        _kindOnDisk = new Lazy<PathKind>(kindOf);
    }

    public FileEventKind Kind { get; }

    public string Path { get; }

    /// <summary>The innermost folder that holds the path.</summary>
    public RootFolder Folder { get; }

    /// <summary>The path inside the folder, with forward slashes; "" for the folder itself.</summary>
    public string RelativePath { get; }

    public string Name => RelativePath.Substring(RelativePath.LastIndexOf('/') + 1);

    /// <summary>What the path is now. Waits for the disk the first time, for all who listen together.</summary>
    public PathKind KindOnDisk => _kindOnDisk.Value;
}

/// <summary>The file events of the folders that are open.</summary>
public interface IFileEvents : IDisposable
{
    /// <summary>Raised one at a time, on a pool thread. Paths under <c>.git</c> and excluded ones never get here.</summary>
    event Action<FileEvent>? Raised;

    /// <summary>Events of a folder were lost: there were more than fit. What is known of it has to be read again.</summary>
    event Action<RootFolder>? Lost;

    /// <summary>Watches these folders, and no other, from now on.</summary>
    /// <param name="exclude">The globs of each folder, by its path.</param>
    void Watch(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, IReadOnlyList<string>> exclude);
}

/// <summary>One <see cref="System.IO.FileSystemWatcher"/> per folder, shared by discovery and the report watcher. It has no timer.</summary>
/// <remarks>Safe on several threads at once.</remarks>
public sealed class FileEvents : IFileEvents
{
    /// <param name="log">Gets a message when a folder cannot be watched.</param>
    public FileEvents(Action<string> log)
    {
    }

    /// <inheritdoc />
    public event Action<FileEvent>? Raised
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <inheritdoc />
    public event Action<RootFolder>? Lost
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <inheritdoc />
    public void Watch(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, IReadOnlyList<string>> exclude) =>
        throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();
}
