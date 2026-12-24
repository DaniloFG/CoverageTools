using System.Runtime.InteropServices;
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
                    var path = relative + entry.Name;
                    if (entry is DirectoryInfo)
                    {
                        if (!closed.IsMatch(path) && !IsLink(entry)) ahead.Push((entry.FullName, path + "/"));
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

    /// <summary>Whether a folder stands for one that is elsewhere, which may be the one the search began in.</summary>
    private static bool IsLink(FileSystemInfo folder) =>
        (folder.Attributes & FileAttributes.ReparsePoint) != 0 && (!PathRules.Current.IsWindows || ReparsePoint.IsLink(folder.FullName));

    /// <summary>
    /// What Windows says of a file or folder that is more than it seems. Links are, and so are all the folders of OneDrive and of virtual file
    /// systems, which have to be searched.
    /// </summary>
    private static class ReparsePoint
    {
        /// <summary>In the tag of those that stand for another file or folder, whoever made the tag.</summary>
        private const uint NameSurrogate = 0x20000000;

        private static readonly IntPtr Invalid = new(-1);

        /// <summary>Whether it stands for another one; also when that cannot be told.</summary>
        public static bool IsLink(string path)
        {
            var search = FindFirstFile(path, out var entry);
            if (search == Invalid) return true;
            FindClose(search);
            return (entry.Tag & NameSurrogate) != 0;
        }

        [DllImport("kernel32.dll", EntryPoint = "FindFirstFileW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr FindFirstFile(string path, out Entry entry);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FindClose(IntPtr search);

        /// <summary>WIN32_FIND_DATAW, with the one member that is read.</summary>
        [StructLayout(LayoutKind.Explicit, Size = 592)]
        private struct Entry
        {
            /// <summary>dwReserved0: the tag, for an entry that has the attribute of a reparse point.</summary>
            [FieldOffset(36)]
            public uint Tag;
        }
    }
}
