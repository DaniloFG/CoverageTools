using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>Where the user is in the list.</summary>
/// <param name="Selected">The selected row; -1 for none.</param>
/// <param name="Top">The first row in sight.</param>
internal readonly record struct ListPosition(int Selected, int Top)
{
    /// <summary>
    /// The same place once other rows have taken the place of these. The selected row stays where it is on the screen, and when it is out of sight the
    /// first row in sight does. Of a selected row that went away, the folder it was in is selected.
    /// </summary>
    /// <param name="rowsInSight">How many rows the list has room for.</param>
    public static ListPosition After(
        IReadOnlyList<CoverageRow> before, ListPosition position, int rowsInSight, IReadOnlyList<CoverageRow> after, PathRules rules)
    {
        var top = Math.Max(position.Top, 0);
        var end = Math.Min(top + Math.Max(rowsInSight, 1), before.Count);
        var isSelected = position.Selected >= 0 && position.Selected < before.Count;

        // One pass over the new rows, however many they are, looking for the few that matter.
        var wanted = new Dictionary<string, int>(rules.Comparer);
        for (var row = top; row < end; row++) wanted[before[row].Node.Path] = -1;
        if (isSelected)
            for (var row = position.Selected; row >= 0; row = ParentOf(before, row)) wanted[before[row].Node.Path] = -1;
        for (var row = 0; row < after.Count; row++)
            if (wanted.ContainsKey(after[row].Node.Path)) wanted[after[row].Node.Path] = row;

        var selected = -1;
        for (var row = isSelected ? position.Selected : -1; row >= 0 && selected < 0; row = ParentOf(before, row)) selected = Find(row);

        var anchor = isSelected && position.Selected >= top && position.Selected < end && Find(position.Selected) >= 0 ? position.Selected : top;
        while (anchor < end && Find(anchor) < 0) anchor++;
        var newTop = anchor < end ? Find(anchor) - (anchor - top) : top;
        return new ListPosition(selected, Math.Max(0, Math.Min(newTop, after.Count - rowsInSight)));

        int Find(int row) => wanted[before[row].Node.Path];
    }

    private static int ParentOf(IReadOnlyList<CoverageRow> rows, int row)
    {
        var parent = row - 1;
        while (parent >= 0 && rows[parent].Depth >= rows[row].Depth) parent--;
        return parent;
    }
}
