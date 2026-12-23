namespace CoverageTools.Core.Tests.Support;

/// <summary>A test of what only Windows has, such as <c>cmd.exe</c>. Elsewhere it is skipped, and the results say so.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "Only on Windows.";
    }
}

/// <summary>A test of what Windows does not have, such as signals. There it is skipped, and the results say so.</summary>
public sealed class UnixFactAttribute : FactAttribute
{
    public UnixFactAttribute()
    {
        if (OperatingSystem.IsWindows()) Skip = "Not on Windows.";
    }
}
