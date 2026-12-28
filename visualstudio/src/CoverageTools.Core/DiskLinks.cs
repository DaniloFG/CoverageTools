using System.Runtime.InteropServices;

namespace CoverageTools.Core;

/// <summary>Tells the files and folders that stand for others, which no search follows: they may lead to where it began.</summary>
internal static class DiskLinks
{
    /// <summary>In the tag of a reparse point that stands for another file or folder, whoever made the tag.</summary>
    private const uint NameSurrogate = 0x20000000;

    private static readonly IntPtr Invalid = new(-1);

    /// <summary>
    /// Whether a file or folder stands for another one; also when that cannot be told. All those of OneDrive and of virtual file systems are
    /// marked like links on Windows, but do not: their folders have to be searched.
    /// </summary>
    public static bool IsLink(FileSystemInfo entry) =>
        (entry.Attributes & FileAttributes.ReparsePoint) != 0 && (!PathRules.Current.IsWindows || IsNameSurrogate(entry.FullName));

    private static bool IsNameSurrogate(string path)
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
