using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CoverageTools.Core.Parsers;

/// <summary>Tells where a folder really is: behind the letter of a network drive, or behind a link.</summary>
internal static class RealPath
{
    /// <summary>The longest path there is, and the zero at its end.</summary>
    private const int MaxLength = 32_768;

    private const uint ShareAll = 7;
    private const uint OpenExisting = 3;

    /// <summary>Without it a folder cannot be opened.</summary>
    private const uint BackupSemantics = 0x02000000;

    /// <summary>The folder as it was given when that cannot be told, and wherever the engine is not on Windows.</summary>
    public static string Of(string folder)
    {
        if (!PathRules.Current.IsWindows) return folder;
        using var handle = CreateFile(folder, 0, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) return folder;
        var path = new char[MaxLength];
        var length = GetFinalPathNameByHandle(handle, path, MaxLength, 0);
        // 0 when it failed, and the length that is needed when that is more than there is.
        return length is 0 or >= MaxLength ? folder : ReportPaths.ShortForm(new string(path, 0, (int)length));
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFile(
        string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint length, uint flags);
}
