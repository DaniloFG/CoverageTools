using CoverageTools.Core.Runner;

namespace CoverageTools.VisualStudio.Logic.Progress;

/// <summary>How far the runs of a command are, as the task status center shows it.</summary>
internal static class RunPercent
{
    /// <summary>Null, for a bar that only moves, while the number of runs is not known.</summary>
    public static int? Of(RunProgress progress) => progress.Total > 0 ? Math.Min(100, progress.Finished * 100 / progress.Total) : null;
}
