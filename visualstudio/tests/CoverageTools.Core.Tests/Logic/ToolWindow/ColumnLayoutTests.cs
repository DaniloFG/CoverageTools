using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class ColumnLayoutTests
{
    private static readonly ColumnWidths Needed = new(Name: 100, Bar: 60, Percent: 50, Lines: 40, Branches: 30);

    [Fact]
    public void In_a_wide_window_every_column_has_what_it_needs_and_the_name_the_rest()
    {
        Assert.Equal(new ColumnLayout(Name: 420, Bar: 60, Percent: 50, Lines: 40, Branches: 30), ColumnLayout.Fit(600, Needed));
    }

    [Theory]
    [InlineData(280, true, true, true, true)]
    [InlineData(279, true, true, true, false)]
    [InlineData(250, true, true, true, false)]
    [InlineData(249, true, true, false, false)]
    [InlineData(210, true, true, false, false)]
    [InlineData(209, false, true, false, false)]
    [InlineData(150, false, true, false, false)]
    [InlineData(149, false, false, false, false)]
    public void What_does_not_fit_goes_away_the_least_important_first(double width, bool bar, bool percent, bool lines, bool branches)
    {
        var layout = ColumnLayout.Fit(width, Needed);

        Assert.Equal((bar, percent, lines, branches), (layout.Bar > 0, layout.Percent > 0, layout.Lines > 0, layout.Branches > 0));
    }

    [Fact]
    public void The_columns_never_overlap_nor_go_past_the_edge_whatever_the_width()
    {
        for (var width = 0d; width <= 700; width += 0.5)
        {
            var layout = ColumnLayout.Fit(width, Needed);

            Assert.Equal(width, layout.Name + layout.Bar + layout.Percent + layout.Lines + layout.Branches, 6);
            Assert.True(layout.Name >= Math.Min(width, Needed.Name), $"At {width} the name has {layout.Name}.");
        }
    }

    [Fact]
    public void A_wider_window_never_shows_fewer_columns()
    {
        var before = 0;
        for (var width = 0d; width <= 700; width++)
        {
            var layout = ColumnLayout.Fit(width, Needed);
            var shown = new[] { layout.Bar, layout.Percent, layout.Lines, layout.Branches }.Count(column => column > 0);

            Assert.True(shown >= before, $"At {width} there are {shown} columns, and there were {before}.");
            before = shown;
        }
        Assert.Equal(4, before);
    }

    [Fact]
    public void A_column_with_nothing_to_show_takes_no_room_and_does_not_hide_others()
    {
        Assert.Equal(
            new ColumnLayout(Name: 150, Bar: 60, Percent: 50, Lines: 40, Branches: 0),
            ColumnLayout.Fit(300, Needed with { Branches = 0 }));
        Assert.Equal(
            new ColumnLayout(Name: 170, Bar: 60, Percent: 50, Lines: 0, Branches: 30),
            ColumnLayout.Fit(310, Needed with { Lines = 0 }));
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    public void A_width_that_is_none_leaves_no_room_for_anything(double width)
    {
        Assert.Equal(new ColumnLayout(0, 0, 0, 0, 0), ColumnLayout.Fit(width, Needed));
    }

    /// <summary>The line of the totals: the percentage stays longest, and the bar takes what is left over.</summary>
    [Theory]
    [InlineData(500, 4)]
    [InlineData(180, 4)]
    [InlineData(179, 3)]
    [InlineData(99, 1)]
    [InlineData(3, 1)]
    public void How_many_columns_fit_when_they_come_in_order_of_importance(double width, int expected)
    {
        Assert.Equal(expected, ColumnLayout.CountOfThoseThatFit(width, [50, 50, 40, 40]));
    }
}
