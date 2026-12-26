using System.Windows;
using System.Windows.Media;
using CoverageTools.VisualStudio.Tests.Support;
using CoverageTools.VisualStudio.ToolWindow;

namespace CoverageTools.VisualStudio.Tests.ToolWindow;

public class PercentBarTests
{
    [WpfTheory]
    [InlineData(1, 0)]
    [InlineData(1, 0.3)]
    [InlineData(1, 1)]
    [InlineData(1.25, 0)]
    [InlineData(1.25, 0.3)]
    [InlineData(1.25, 1)]
    [InlineData(1.5, 0.3)]
    [InlineData(2, 0)]
    [InlineData(2, 0.3)]
    [InlineData(2, 1)]
    public void Is_filled_in_proportion_inside_a_frame_and_no_pixel_is_filled_in_part(double scale, double fraction)
    {
        var bar = new PercentBar { Fraction = fraction };
        bar.SetValue(PercentBar.FillProperty, Brushes.Black);
        Screen.SetPixels(bar, scale);
        bar.Measure(new Size(100, 8));
        bar.Arrange(new Rect(0, 0, 100, 8));

        var picture = Picture.Of(bar, scale);
        var frame = (int)scale;
        var rows = Enumerable.Range(0, picture.Height).Select(RowOf).ToArray();
        var full = new string('#', picture.Width);
        var filled = (int)Math.Round((picture.Width - 2 * frame) * fraction);
        var inside = new string('#', frame + filled) + new string('.', picture.Width - 2 * frame - filled) + new string('#', frame);
        Assert.Equal(Enumerable.Range(0, picture.Height).Select(y => y < frame || y >= picture.Height - frame ? full : inside), rows);

        // A pixel that is filled in part would be a question mark.
        string RowOf(int y) => new(Enumerable.Range(0, picture.Width).Select(x => picture[x, y].A switch { 255 => '#', 0 => '.', _ => '?' }).ToArray());
    }

    [WpfFact]
    public void Without_a_colour_it_draws_nothing()
    {
        var bar = new PercentBar { Fraction = 0.5 };
        bar.Measure(new Size(100, 8));
        bar.Arrange(new Rect(0, 0, 100, 8));

        Assert.Equal(0, Picture.Of(bar)[50, 4].A);
    }
}
