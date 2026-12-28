using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class RowNavigationTests
{
    /// <summary>0 src (open), 1 Api (open), 2 A.cs, 3 Web (closed), 4 Program.cs, 5 readme.py.</summary>
    private static readonly IReadOnlyList<CoverageRow> Rows = Sample.Rows(
        [
            Sample.Folder(
                "/w/src",
                Sample.Folder("/w/src/Api", Sample.FileNode("/w/src/Api/A.cs")),
                Sample.Folder("/w/src/Web", Sample.FileNode("/w/src/Web/B.cs")),
                Sample.FileNode("/w/src/Program.cs")),
            Sample.FileNode("/w/readme.py"),
        ],
        "/w/src/Web");

    [Fact]
    public void The_sample_is_what_its_comment_says()
    {
        Assert.Equal(["src", "Api", "A.cs", "Web", "Program.cs", "readme.py"], Rows.Select(row => row.Node.Name));
        Assert.Equal([true, true, false, false, false, false], Rows.Select(row => row.IsExpanded));
    }

    [Fact]
    public void Right_opens_a_closed_folder_and_goes_into_an_open_one()
    {
        Assert.Equal(new RowStep(3, IsToggled: true), RowNavigation.Right(Rows, 3));
        Assert.Equal(new RowStep(1, IsToggled: false), RowNavigation.Right(Rows, 0));
        Assert.Equal(new RowStep(2, IsToggled: false), RowNavigation.Right(Rows, 1));
    }

    [Fact]
    public void Left_closes_an_open_folder_and_goes_to_the_folder_of_anything_else()
    {
        Assert.Equal(new RowStep(1, IsToggled: true), RowNavigation.Left(Rows, 1));
        Assert.Equal(new RowStep(1, IsToggled: false), RowNavigation.Left(Rows, 2));
        Assert.Equal(new RowStep(0, IsToggled: false), RowNavigation.Left(Rows, 3));
        Assert.Equal(new RowStep(0, IsToggled: false), RowNavigation.Left(Rows, 4));
    }

    [Fact]
    public void Where_there_is_nowhere_to_go_the_row_stays_the_same()
    {
        Assert.Equal(new RowStep(2, IsToggled: false), RowNavigation.Right(Rows, 2));
        Assert.Equal(new RowStep(5, IsToggled: false), RowNavigation.Right(Rows, 5));
        Assert.Equal(new RowStep(5, IsToggled: false), RowNavigation.Left(Rows, 5));
    }

    [Theory]
    [InlineData(nameof(RowMove.Up), 5, 4)]
    [InlineData(nameof(RowMove.Up), 0, 0)]
    [InlineData(nameof(RowMove.Down), 5, 6)]
    [InlineData(nameof(RowMove.Down), 99, 99)]
    [InlineData(nameof(RowMove.First), 50, 0)]
    [InlineData(nameof(RowMove.Last), 50, 99)]
    public void The_keys_go_up_and_down_and_not_past_the_ends(string move, int from, int to)
    {
        Assert.Equal(to, RowNavigation.To(Named(move), from, count: 100, top: 0, rowsInSight: 10));
    }

    /// <summary>With the rows 20 to 29 in sight.</summary>
    [Theory]
    [InlineData(nameof(RowMove.PageDown), 20, 29)]
    [InlineData(nameof(RowMove.PageDown), 28, 29)]
    [InlineData(nameof(RowMove.PageDown), 29, 38)]
    [InlineData(nameof(RowMove.PageUp), 29, 20)]
    [InlineData(nameof(RowMove.PageUp), 21, 20)]
    [InlineData(nameof(RowMove.PageUp), 20, 11)]
    // From a row that is out of sight, a page further than it.
    [InlineData(nameof(RowMove.PageDown), 50, 59)]
    [InlineData(nameof(RowMove.PageDown), 5, 14)]
    [InlineData(nameof(RowMove.PageUp), 50, 41)]
    [InlineData(nameof(RowMove.PageUp), 5, 0)]
    [InlineData(nameof(RowMove.PageDown), 95, 99)]
    public void A_page_goes_to_the_last_row_in_sight_and_then_a_page_further(string move, int from, int to)
    {
        Assert.Equal(to, RowNavigation.To(Named(move), from, count: 100, top: 20, rowsInSight: 10));
    }

    [Theory]
    [InlineData(nameof(RowMove.Up), 20)]
    [InlineData(nameof(RowMove.Down), 20)]
    [InlineData(nameof(RowMove.PageUp), 20)]
    [InlineData(nameof(RowMove.PageDown), 29)]
    [InlineData(nameof(RowMove.First), 0)]
    [InlineData(nameof(RowMove.Last), 99)]
    public void With_no_row_selected_the_keys_begin_at_what_is_in_sight(string move, int to)
    {
        Assert.Equal(to, RowNavigation.To(Named(move), -1, count: 100, top: 20, rowsInSight: 10));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void In_a_window_with_no_room_a_page_is_still_a_row(int rowsInSight)
    {
        Assert.Equal(6, RowNavigation.To(RowMove.PageDown, 5, count: 100, top: 5, rowsInSight));
        Assert.Equal(4, RowNavigation.To(RowMove.PageUp, 5, count: 100, top: 5, rowsInSight));
    }

    [Fact]
    public void An_empty_list_has_no_row_to_go_to()
    {
        foreach (RowMove move in Enum.GetValues(typeof(RowMove)))
            Assert.Equal(-1, RowNavigation.To(move, -1, count: 0, top: 0, rowsInSight: 10));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    public void Without_a_row_there_is_nothing_to_do(int row)
    {
        Assert.Equal(new RowStep(row, IsToggled: false), RowNavigation.Left(Rows, row));
        Assert.Equal(new RowStep(row, IsToggled: false), RowNavigation.Right(Rows, row));
    }

    private static RowMove Named(string move) => (RowMove)Enum.Parse(typeof(RowMove), move);
}
