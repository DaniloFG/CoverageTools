using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.Commands;

/// <summary>What is selected in the Solution Explorer.</summary>
internal static class SolutionExplorerSelection
{
    /// <summary>
    /// The paths of the solution, projects, folders and files that are selected; what has no path is left out. On the UI thread, without touching the disk.
    /// </summary>
    public static IReadOnlyList<string> Paths(IVsMonitorSelection selection) => throw new NotImplementedException();
}
