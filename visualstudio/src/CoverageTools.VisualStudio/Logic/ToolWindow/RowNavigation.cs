using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>What an arrow does.</summary>
/// <param name="Row">The row to be at afterwards.</param>
/// <param name="IsToggled">Whether the folder in it is opened or closed.</param>
internal readonly record struct RowStep(int Row, bool IsToggled);

/// <summary>The right and left arrows of a tree, in a list that shows one.</summary>
internal static class RowNavigation
{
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
