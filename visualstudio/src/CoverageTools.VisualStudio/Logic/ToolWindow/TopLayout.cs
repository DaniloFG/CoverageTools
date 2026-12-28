namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>The widths of the line of the totals and of the filter: beside each other where there is room, as the window is often wide and low.</summary>
/// <param name="IsOneLine">False when the filter is below the totals.</param>
internal readonly record struct TopLayout(bool IsOneLine, double Total, double Filter)
{
    /// <param name="total">What the totals need, with the space after them; 0 when there are none.</param>
    /// <param name="filterMax">How wide the filter gets when it shares the line.</param>
    public static TopLayout Fit(double width, double total, double filterMin, double filterMax)
    {
        if (!(total > 0)) return new TopLayout(true, 0, width);
        if (total + filterMin > width) return new TopLayout(false, width, width);
        var filter = Math.Min(filterMax, width - total);
        return new TopLayout(true, width - filter, filter);
    }
}

/// <summary>The widths of the parts of the line of the totals, from left to right, the space before each included; 0 for one that is not shown.</summary>
internal readonly record struct TotalLayout(double Label, double Bar, double Lines, double Branches)
{
    /// <summary>The bar takes what is left over. When they do not all fit, the branches go away first, then the lines and the bar.</summary>
    public static TotalLayout Fit(double width, double label, double barMin, double barMax, double lines, double branches)
    {
        if (!(width > 0)) return default;
        var count = ColumnLayout.CountOfThoseThatFit(width, [label, barMin, lines, branches]);
        if (count < 4) branches = 0;
        if (count < 3) lines = 0;
        label = Math.Min(label, width);
        return new TotalLayout(label, count > 1 ? Math.Min(width - label - lines - branches, barMax) : 0, lines, branches);
    }
}

/// <summary>How far to the right the name of a row begins.</summary>
internal static class Indent
{
    /// <param name="step">That of one level.</param>
    /// <param name="width">Of the column. At most a third of it stays empty, so that there is room for the name however deep the row is.</param>
    public static double Of(int depth, double step, double width) => Math.Min(depth * step, width / 3);
}
