using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>What an arrow does.</summary>
/// <param name="Row">The row to be at afterwards.</param>
/// <param name="IsToggled">Whether the folder in it is opened or closed.</param>
internal readonly record struct RowStep(int Row, bool IsToggled);

/// <summary>What the keys that go up and down a list do.</summary>
internal enum RowMove
{
    Up,
    Down,
    PageUp,
    PageDown,
    First,
    Last,
}

/// <summary>The keys of a tree, in a list that shows one.</summary>
internal static class RowNavigation
{
    /// <summary>
    /// Where a key that goes up or down leads. A page goes to the last row in sight, and from there a page further. With no row selected, the keys
    /// begin at what is in sight.
    /// </summary>
    /// <param name="row">Where it starts; -1 for nowhere.</param>
    /// <param name="top">The first row in sight.</param>
    /// <param name="rowsInSight">How many rows the list has room for.</param>
    /// <returns>-1 when there are no rows.</returns>
    public static int To(RowMove move, int row, int count, int top, int rowsInSight)
    {
        var isSomewhere = row >= 0;
        var bottom = top + rowsInSight - 1;
        var page = Math.Max(rowsInSight - 1, 1);
        var to = move switch
        {
            RowMove.First => 0,
            RowMove.Last => count - 1,
            RowMove.Up => isSomewhere ? row - 1 : top,
            RowMove.Down => isSomewhere ? row + 1 : top,
            RowMove.PageUp => !isSomewhere || row > top && row <= bottom ? top : row - page,
            _ => !isSomewhere || row >= top && row < bottom ? bottom : row + page,
        };
        return Math.Min(Math.Max(to, 0), count - 1);
    }

    /// <summary>Opens a folder, or goes to the first thing in it when it is open.</summary>
    public static RowStep Right(IReadOnlyList<CoverageRow> rows, int row)
    {
        if (!Has(rows, row) || !rows[row].Node.IsFolder) return new RowStep(row, false);
        if (!rows[row].IsExpanded) return new RowStep(row, true);
        return new RowStep(Has(rows, row + 1) && rows[row + 1].Depth > rows[row].Depth ? row + 1 : row, false);
    }

    /// <summary>Closes a folder, or goes to the folder that a file or a closed folder is in.</summary>
    public static RowStep Left(IReadOnlyList<CoverageRow> rows, int row)
    {
        if (!Has(rows, row)) return new RowStep(row, false);
        if (rows[row].IsExpanded) return new RowStep(row, true);
        var parent = row - 1;
        while (parent >= 0 && rows[parent].Depth >= rows[row].Depth) parent--;
        return new RowStep(parent < 0 ? row : parent, false);
    }

    private static bool Has(IReadOnlyList<CoverageRow> rows, int row) => row >= 0 && row < rows.Count;
}
