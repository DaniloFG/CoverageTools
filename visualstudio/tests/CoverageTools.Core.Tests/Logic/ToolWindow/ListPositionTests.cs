using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class ListPositionTests
{
    [Fact]
    public void The_selected_row_is_found_again_and_stays_where_it_is_on_the_screen()
    {
        var before = Files("c", "e", "g", "i", "k", "m", "o", "q", "s", "u");
        var after = Files("a", "b", "c", "d", "e", "f", "g", "h", "i", "k", "m", "o", "q", "s", "u");

        // "g" is the third row on the screen, and is so afterwards.
        Assert.Equal(new ListPosition(Selected: 6, Top: 4), Move(before, new ListPosition(Selected: 2, Top: 0), 4, after));
    }

    [Fact]
    public void When_the_selected_row_is_out_of_sight_the_first_row_in_sight_stays_there()
    {
        var before = Files("c", "e", "g", "i", "k", "m", "o", "q", "s", "u");
        var after = Files("a", "b", "c", "d", "e", "f", "g", "h", "i", "k", "m", "o", "q", "s", "u");

        // "k" is at the top, "c" is selected.
        Assert.Equal(new ListPosition(Selected: 2, Top: 9), Move(before, new ListPosition(Selected: 0, Top: 4), 4, after));
        Assert.Equal(new ListPosition(Selected: -1, Top: 9), Move(before, new ListPosition(Selected: -1, Top: 4), 4, after));
    }

    [Fact]
    public void When_the_first_row_in_sight_is_gone_the_next_one_that_is_left_stays_where_it_was()
    {
        var before = Files("a", "b", "c", "d", "e", "f", "g", "h");
        var after = Files("a", "b", "c", "f", "g", "h");

        // "d" was at the top and "f" two rows below it.
        Assert.Equal(new ListPosition(Selected: -1, Top: 1), Move(before, new ListPosition(Selected: -1, Top: 3), 3, after));
    }

    [Fact]
    public void A_row_that_went_away_with_its_folder_leaves_the_folder_selected()
    {
        CoverageNode[] roots =
        [
            Sample.Folder("/w/src", Sample.Folder("/w/src/Api", Sample.FileNode("/w/src/Api/A.cs"), Sample.FileNode("/w/src/Api/B.cs"))),
            Sample.FileNode("/w/z.cs"),
        ];
        var before = Sample.Rows(roots);

        Assert.Equal("B.cs", before[3].Node.Name);
        Assert.Equal(new ListPosition(Selected: 1, Top: 0), Move(before, new ListPosition(Selected: 3, Top: 0), 10, Sample.Rows(roots, "/w/src/Api")));
        Assert.Equal(new ListPosition(Selected: 0, Top: 0), Move(before, new ListPosition(Selected: 3, Top: 0), 10, Sample.Rows(roots, "/w/src")));
    }

    [Fact]
    public void A_row_that_is_gone_altogether_leaves_nothing_selected()
    {
        Assert.Equal(new ListPosition(Selected: -1, Top: 0), Move(Files("a", "b"), new ListPosition(Selected: 1, Top: 0), 5, Files("a", "c")));
    }

    [Fact]
    public void The_list_never_scrolls_past_its_ends()
    {
        var many = Files("a", "b", "c", "d", "e", "f", "g", "h");

        Assert.Equal(new ListPosition(Selected: -1, Top: 1), Move(many, new ListPosition(Selected: -1, Top: 5), 3, Files("a", "b", "f", "g")));
        Assert.Equal(new ListPosition(Selected: 0, Top: 0), Move(many, new ListPosition(Selected: 7, Top: 5), 3, Files("h")));
        Assert.Equal(new ListPosition(Selected: -1, Top: 0), Move(many, new ListPosition(Selected: 7, Top: 5), 3, []));
    }

    [Fact]
    public void With_nothing_before_the_list_starts_at_its_top()
    {
        Assert.Equal(new ListPosition(Selected: -1, Top: 0), Move([], new ListPosition(Selected: -1, Top: 0), 0, Files("a", "b")));
    }

    [Fact]
    public void Paths_are_the_same_when_the_platform_says_so()
    {
        var before = Sample.Rows([Sample.FileNode("/w/a.cs"), Sample.FileNode("/w/b.cs")]);
        var after = Sample.Rows([Sample.FileNode("/w/x.cs"), Sample.FileNode("/W/B.cs")]);
        var position = new ListPosition(Selected: 1, Top: 0);

        Assert.Equal(1, ListPosition.After(before, position, 5, after, PathRules.Windows).Selected);
        Assert.Equal(-1, ListPosition.After(before, position, 5, after, PathRules.Posix).Selected);
    }

    private static ListPosition Move(
        IReadOnlyList<CoverageRow> before, ListPosition position, int rowsInSight, IReadOnlyList<CoverageRow> after) =>
        ListPosition.After(before, position, rowsInSight, after, PathRules.Posix);

    private static IReadOnlyList<CoverageRow> Files(params string[] names) =>
        Sample.Rows(names.Select(name => Sample.FileNode($"/w/{name}.cs")));
}
