using System.Security;
using CoverageTools.Core.Adapters;

namespace CoverageTools.Core;

/// <summary>
/// The files of the machine. A search does not go into the folders that an exclude of the form <c>**/name/**</c> leaves out, nor into
/// links, and what cannot be read is skipped.
/// </summary>
/// <remarks>
/// Make a new one for each discovery, refresh and run: adapters remember what they read through a reader, so an older one would give files as
/// they were. It keeps nothing open.
/// </remarks>
public sealed class DiskReader : IFileReader
{
    /// <summary>
    /// The longest file whose text is read, in bytes. No source, project or settings file is as long, and reading one takes four times as much
    /// memory: one that a repository has to do harm would leave Visual Studio without any.
    /// </summary>
    internal const int MaxTextLength = 64 * 1024 * 1024;

    public PathRules Rules => PathRules.Current;

    /// <summary>For tests: told of each folder that is read.</summary>
    internal Action<string>? FolderRead { get; init; }

    public string? ReadText(string path)
    {
        // Most of what adapters ask for is not there, and an exception costs far more than a question.
        if (!File.Exists(path)) return null;
        try
        {
            // An editor or a compiler may have it open.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > MaxTextLength) return null;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            return null;
        }
    }

    public PathKind KindOf(string path) => File.Exists(path) ? PathKind.File : Directory.Exists(path) ? PathKind.Directory : PathKind.Missing;

    public IReadOnlyList<string> Find(
        string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default)
    {
        var wanted = new GlobSet(include);
        var unwanted = new GlobSet(exclude);
        // One of these that matches a folder matches everything in it, too.
        var closed = new GlobSet(exclude.Where(glob => glob.EndsWith("/**", StringComparison.Ordinal)));
        var found = new List<string>();
        // Not by recursion: how deep the folders are is not for us to say.
        var ahead = new Stack<(string Path, string Relative)>();
        ahead.Push((Rules.Resolve(directory), ""));
        while (ahead.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (folder, relative) = ahead.Pop();
            FolderRead?.Invoke(folder);
            try
            {
                foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                {
                    // For each one: a folder may have any number of them, and the globs may take their time.
                    cancellationToken.ThrowIfCancellationRequested();
                    var path = relative + entry.Name;
                    if (entry is DirectoryInfo)
                    {
                        if (!closed.IsMatch(path) && !DiskLinks.IsLink(entry)) ahead.Push((entry.FullName, path + "/"));
                    }
                    else if (wanted.IsMatch(path) && !unwanted.IsMatch(path))
                    {
                        found.Add(entry.FullName);
                    }
                }
            }
            catch (Exception exception) when (IsUnreadable(exception))
            {
                // Without the rest of this folder. It may have been deleted, or belong to somebody else.
            }
        }
        return found.OrderBy(path => path, StringComparer.Ordinal).ToArray();
    }

    public DateTime? LastWriteTimeUtc(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? file.LastWriteTimeUtc : null;
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            return null;
        }
    }

    /// <summary>With the last two, .NET Framework answers a path that Windows cannot have.</summary>
    private static bool IsUnreadable(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException;
}
