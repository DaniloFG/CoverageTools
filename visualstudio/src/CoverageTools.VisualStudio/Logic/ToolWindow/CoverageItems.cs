using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>A row as an item of the list.</summary>
internal sealed class CoverageItem(CoverageRow row)
{
    public CoverageRow Row { get; set; } = row;

    /// <summary>What a screen reader says of it, also while it is out of sight and has no element.</summary>
    public override string ToString() => CoverageTexts.Describe(Row.Node.Name, Row.Node.Summary);
}

/// <summary>
/// The items of the list. A file or folder has the same one for as long as it is in the list, so that a screen reader stays where it is when the
/// coverage changes or a folder is opened.
/// </summary>
internal sealed class CoverageItems(PathRules rules)
{
    private Dictionary<string, CoverageItem> _byPath = new(rules.Comparer);

    public IReadOnlyList<CoverageItem> Of(IReadOnlyList<CoverageRow> rows)
    {
        var items = new CoverageItem[rows.Count];
        var byPath = new Dictionary<string, CoverageItem>(rows.Count, rules.Comparer);
        for (var i = 0; i < items.Length; i++)
        {
            var path = rows[i].Node.Path;
            if (byPath.ContainsKey(path) || !_byPath.TryGetValue(path, out var item)) item = new CoverageItem(rows[i]);
            item.Row = rows[i];
            items[i] = byPath[path] = item;
        }
        _byPath = byPath;
        return items;
    }
}
