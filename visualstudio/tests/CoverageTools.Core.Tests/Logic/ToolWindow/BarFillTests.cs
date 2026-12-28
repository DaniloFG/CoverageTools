using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class BarFillTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.5, 30)]
    [InlineData(0.75, 45)]
    [InlineData(1, 60)]
    public void A_bar_is_filled_in_proportion(double fraction, double expected) => Assert.Equal(expected, BarFill.WidthOf(60, fraction));

    [Fact]
    public void Only_nothing_looks_empty_and_only_everything_looks_full()
    {
        Assert.Equal(1, BarFill.WidthOf(60, 0.0001));
        Assert.Equal(59, BarFill.WidthOf(60, 0.9999));
    }

    /// <summary>It is asked while drawing, where an exception takes Visual Studio down, as a rectangle with a negative width would be.</summary>
    [Theory]
    [InlineData(60, double.NaN, 0)]
    [InlineData(60, -1, 0)]
    [InlineData(60, 7, 60)]
    [InlineData(0, 0.5, 0)]
    [InlineData(-3, 0.5, 0)]
    [InlineData(double.NaN, 0.5, 0)]
    [InlineData(0.5, 0.5, 0)]
    public void Whatever_it_gets_the_filled_part_is_inside_the_bar(double width, double fraction, double expected) =>
        Assert.Equal(expected, BarFill.WidthOf(width, fraction));
}
