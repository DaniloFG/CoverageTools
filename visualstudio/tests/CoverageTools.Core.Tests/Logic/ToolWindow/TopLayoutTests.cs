using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class TopLayoutTests
{
    [Fact]
    public void In_a_wide_window_the_filter_is_beside_the_total()
    {
        Assert.Equal(new TopLayout(IsOneLine: true, Total: 700, Filter: 300), TopLayout.Fit(1000, total: 350, filterMin: 120, filterMax: 300));
        Assert.Equal(new TopLayout(IsOneLine: true, Total: 350, Filter: 250), TopLayout.Fit(600, total: 350, filterMin: 120, filterMax: 300));
        Assert.Equal(new TopLayout(IsOneLine: true, Total: 350, Filter: 120), TopLayout.Fit(470, total: 350, filterMin: 120, filterMax: 300));
    }

    [Fact]
    public void Where_both_do_not_fit_each_has_a_line_of_its_own()
    {
        Assert.Equal(new TopLayout(IsOneLine: false, Total: 469, Filter: 469), TopLayout.Fit(469, total: 350, filterMin: 120, filterMax: 300));
        Assert.Equal(new TopLayout(IsOneLine: false, Total: 0, Filter: 0), TopLayout.Fit(0, total: 350, filterMin: 120, filterMax: 300));
    }

    [Fact]
    public void Without_a_total_the_filter_has_the_line() =>
        Assert.Equal(new TopLayout(IsOneLine: true, Total: 0, Filter: 1000), TopLayout.Fit(1000, total: 0, filterMin: 120, filterMax: 300));
}

public class TotalLayoutTests
{
    /// <summary>The space before each part included, but for the first.</summary>
    private static TotalLayout Fit(double width, double branches = 90) =>
        TotalLayout.Fit(width, label: 80, barMin: 50, barMax: 200, lines: 70, branches);

    [Fact]
    public void The_bar_takes_what_is_left_over_up_to_a_limit()
    {
        Assert.Equal(new TotalLayout(Label: 80, Bar: 200, Lines: 70, Branches: 90), Fit(600));
        Assert.Equal(new TotalLayout(Label: 80, Bar: 160, Lines: 70, Branches: 90), Fit(400));
        Assert.Equal(new TotalLayout(Label: 80, Bar: 50, Lines: 70, Branches: 90), Fit(290));
    }

    [Fact]
    public void What_does_not_fit_goes_away_the_branches_first()
    {
        Assert.Equal(new TotalLayout(Label: 80, Bar: 139, Lines: 70, Branches: 0), Fit(289));
        Assert.Equal(new TotalLayout(Label: 80, Bar: 119, Lines: 0, Branches: 0), Fit(199));
        Assert.Equal(new TotalLayout(Label: 80, Bar: 0, Lines: 0, Branches: 0), Fit(129));
    }

    [Fact]
    public void Never_wider_than_the_window()
    {
        for (var width = 0d; width < 700; width += 0.5)
        {
            var layout = Fit(width);
            Assert.True(layout.Label + layout.Bar + layout.Lines + layout.Branches <= width, $"{layout} at {width}.");
        }
        Assert.Equal(new TotalLayout(0, 0, 0, 0), Fit(double.NaN));
    }

    [Fact]
    public void Without_branches_there_is_no_room_for_them() =>
        Assert.Equal(new TotalLayout(Label: 80, Bar: 200, Lines: 70, Branches: 0), Fit(600, branches: 0));
}

public class IndentTests
{
    [Fact]
    public void What_is_deeper_is_further_to_the_right()
    {
        Assert.Equal([0, 16, 32, 160], new[] { 0, 1, 2, 10 }.Select(depth => Indent.Of(depth, step: 16, width: 600)));
    }

    /// <summary>However deep it is, there is room for its name.</summary>
    [Fact]
    public void At_most_a_third_of_the_column_is_empty()
    {
        Assert.Equal(200, Indent.Of(100, step: 16, width: 600));
        Assert.Equal(30, Indent.Of(3, step: 16, width: 90));
        Assert.Equal(0, Indent.Of(3, step: 16, width: 0));
    }
}
