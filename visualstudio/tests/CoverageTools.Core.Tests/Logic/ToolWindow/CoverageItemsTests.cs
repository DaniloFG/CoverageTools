using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class CoverageItemsTests
{
    private readonly CoverageItems _items = new(PathRules.Windows);

    /// <summary>A screen reader stays where it is when the item it is at does.</summary>
    [Fact]
    public void A_file_keeps_its_item_when_its_coverage_changes_or_other_rows_come_and_go()
    {
        var before = _items.Of(Sample.Rows([Sample.FileNode("/w/a.cs", 1, 2), Sample.FileNode("/w/b.cs", 1, 2)]));
        var after = _items.Of(Sample.Rows([Sample.FileNode("/w/0.cs"), Sample.FileNode("/w/B.cs", 2, 2)]));

        Assert.Equal(["0.cs: 50.00%, 1/2 lines", "B.cs: 100.00%, 2/2 lines"], after.Select(item => item.ToString()));
        Assert.Same(before[1], after[1]);
        Assert.DoesNotContain(after[0], before);
    }

    [Fact]
    public void A_folder_keeps_its_item_when_it_is_closed()
    {
        var folder = Sample.Folder("/w/src", Sample.FileNode("/w/src/a.cs"));
        var open = _items.Of(Sample.Rows([folder]));
        var closed = _items.Of(Sample.Rows([folder], "/w/src"));

        Assert.Equal(2, open.Count);
        Assert.Same(open[0], Assert.Single(closed));
        Assert.False(closed[0].Row.IsExpanded);
    }

    /// <summary>A list that has an item twice cannot tell which one is selected.</summary>
    [Fact]
    public void No_item_is_in_the_list_twice()
    {
        var rows = Sample.Rows([Sample.FileNode("/w/a.cs"), Sample.FileNode("/w/a.cs")]);

        Assert.Equal(2, _items.Of(rows).Distinct().Count());
        Assert.Equal(2, _items.Of(rows).Distinct().Count());
    }
}
