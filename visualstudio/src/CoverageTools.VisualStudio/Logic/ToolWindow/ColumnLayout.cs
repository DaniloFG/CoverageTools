namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>What the columns need, the space before each included; 0 for one with nothing to show.</summary>
/// <param name="Name">The least room for the name of a file, which takes all that is left over.</param>
internal sealed record ColumnWidths(double Name, double Bar, double Percent, double Lines, double Branches);

/// <summary>
/// How wide each column of the list is, from left to right; 0 for one that is not shown. Together they are as wide as the list, so none overlaps
/// another. Immutable, and compared by value.
/// </summary>
internal sealed record ColumnLayout(double Name, double Bar, double Percent, double Lines, double Branches)
{
    /// <summary>
    /// The columns for a list this wide. When they do not all fit, the branches go away first, then the lines, the bar and at last the percentage.
    /// </summary>
    public static ColumnLayout Fit(double width, ColumnWidths needed)
    {
        if (!(width > 0)) return new ColumnLayout(0, 0, 0, 0, 0);
        var count = CountOfThoseThatFit(width, [needed.Name, needed.Percent, needed.Bar, needed.Lines, needed.Branches]);
        var percent = count > 1 ? needed.Percent : 0;
        var bar = count > 2 ? needed.Bar : 0;
        var lines = count > 3 ? needed.Lines : 0;
        var branches = count > 4 ? needed.Branches : 0;
        return new ColumnLayout(width - percent - bar - lines - branches, bar, percent, lines, branches);
    }

    /// <summary>
    /// How many of these fit next to each other, the most important first: one that does not fit takes those after it along. The first always stays.
    /// </summary>
    public static int CountOfThoseThatFit(double width, IReadOnlyList<double> byImportance)
    {
        var taken = byImportance[0];
        var count = 1;
        while (count < byImportance.Count && taken + byImportance[count] <= width) taken += byImportance[count++];
        return count;
    }
}
