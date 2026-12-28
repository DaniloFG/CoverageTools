using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>
/// What the window says of coverage. The percentages are those of lines; where there are no branches, nothing is said of them. The names a screen
/// reader hears are in <see cref="AutomationIds"/>.
/// </summary>
internal static class CoverageTexts
{
    public const string Total = "Total";

    /// <summary>What a screen reader says on the way into the list.</summary>
    public const string ListName = "Coverage of folders and files";

    /// <summary>In the filter box while it is empty.</summary>
    public const string FilterHint = "Filter files by path";

    /// <summary>The covered part of the lines, from 0 to 1.</summary>
    public static double Fraction(FileSummary summary) => CoverageFormat.Fraction(summary, DisplayedPercent.Statement);

    public static string Percent(FileSummary summary) => CoverageFormat.Percent(Fraction(summary));

    public static string Lines(FileSummary summary) => Count(summary.Statements);

    /// <summary>"" where there are none.</summary>
    public static string Branches(FileSummary summary) => summary.Branches.Total == 0 ? "" : Count(summary.Branches);

    /// <summary><c>src/Calculator.cs: 71.43%, 5/7 lines, 1/2 branches</c>.</summary>
    public static string Describe(string name, FileSummary summary)
    {
        var lines = $"{name}: {Percent(summary)}, {Lines(summary)} lines";
        return summary.Branches.Total == 0 ? lines : $"{lines}, {Branches(summary)} branches";
    }

    /// <summary>The whole path and every count, as the columns may have no room for them.</summary>
    public static string Tooltip(CoverageNode node)
    {
        var counts = $"{node.Path}\n{Percent(node.Summary)} ({CoverageFormat.Counts(node.Summary)})";
        return node.IsFolder ? FormattableString.Invariant($"{counts}, {node.FileCount} {(node.FileCount == 1 ? "file" : "files")}") : counts;
    }

    /// <summary>How the list is sorted by a column; "" when it is by another one.</summary>
    public static string SortStatus(bool isSorted, bool isDescending) => !isSorted ? "" : isDescending ? "sorted descending" : "sorted ascending";

    public static string Title(CoverageSnapshot coverage) => coverage.IsEmpty ? "Coverage" : $"Coverage - {Percent(coverage.Summary)}";

    private static string Count(CoverageCount count) => FormattableString.Invariant($"{count.Covered}/{count.Total}");
}
