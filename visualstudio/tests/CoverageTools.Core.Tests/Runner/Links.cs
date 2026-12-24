using System.Diagnostics;

namespace CoverageTools.Core.Tests.Runner;

internal static class Links
{
    /// <summary>Makes a link to a folder: on Windows a junction, as not everyone may make a symbolic link there.</summary>
    public static void Make(string link, string folder)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, folder);
            return;
        }
        using var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{folder}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
        })!;
        mklink.StandardOutput.ReadToEnd();
        mklink.WaitForExit();
        Assert.Equal(0, mklink.ExitCode);
    }
}
