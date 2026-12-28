using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using CoverageTools.VisualStudio.Editor;

namespace CoverageTools.VisualStudio.Tests.Editor;

public class CoverageMarginTests
{
    private const string Green = "#FF3B9A3B";
    private const string Yellow = "#FFC27D00";
    private const string Red = "#FFDC3C41";

    [WpfFact]
    public async Task Lines_in_sight_have_a_bar_in_the_colour_of_their_coverage()
    {
        var scene = new EditorScene("a\nb\nc\nd\ne\nf");
        var margin = new HostedMargin(scene);
        scene.View.Show("2 3 4 5");
        await scene.CoverAsync("1- 2+ 3+ 4- 5~ 6-");

        Assert.Equal($"0-19:{Green} 20-29:{Red} 30-39:{Yellow}", margin.Bars);
        Assert.Equal(8, margin.Margin.MarginSize);
    }

    [WpfFact]
    public async Task Bars_go_with_the_text_that_is_scrolled_and_typed()
    {
        var scene = new EditorScene("a\nb\nc\nd\ne\nf");
        var margin = new HostedMargin(scene);
        await scene.CoverAsync("2+ 3-");
        scene.View.Show("1 2 3 4");
        Assert.Equal($"10-19:{Green} 20-29:{Red}", margin.Bars);

        scene.View.Show("2 3 4 5", fresh: "5", top: 14);
        Assert.Equal($"0-9:{Green} 10-19:{Red}", margin.Bars);

        scene.Document.Insert("new\n", before: "b");
        scene.View.Show("1 2 3 4");
        Assert.Equal($"20-29:{Green} 30-39:{Red}", margin.Bars);
    }

    [WpfFact]
    public async Task Takes_no_room_while_the_file_has_no_marks()
    {
        var scene = new EditorScene("a\nb");
        var margin = new HostedMargin(scene);
        scene.View.Show("1 2");
        AssertIsGone();

        await scene.CoverAsync("1+", @"C:\w\other.cs");
        AssertIsGone();

        await scene.CoverAsync("1+");
        AssertIsThere();

        await scene.ShowMarksAsync(false);
        AssertIsGone();

        await scene.ShowMarksAsync(true);
        AssertIsThere();

        await scene.ForgetAsync();
        AssertIsGone();

        void AssertIsGone()
        {
            margin.Layout();
            Assert.Equal((Visibility.Collapsed, 0), (margin.Margin.Visibility, margin.Margin.MarginSize));
        }

        void AssertIsThere()
        {
            Assert.Equal($"0-9:{Green}", margin.Bars);
            Assert.Equal((Visibility.Visible, 8), (margin.Margin.Visibility, margin.Margin.MarginSize));
        }
    }

    /// <summary>The text is zoomed by its own element; what is around the margin may do all of it, some or nothing.</summary>
    [WpfTheory]
    [InlineData(1, 16, "0-19 20-39")]
    [InlineData(2, 8, "0-9.5 10-19.5")]
    [InlineData(1.6, 10, "0-11.875 12.5-24.375")]
    public async Task Bars_are_as_high_as_the_lines_at_every_zoom(double zoomAround, double width, string bars)
    {
        var scene = new EditorScene("a\nb");
        var margin = new HostedMargin(scene, zoomAround);
        scene.View.Show("1 2");
        await scene.CoverAsync("1+ 2~");
        margin.Layout();

        scene.View.Zoom(200);

        Assert.Equal(bars, string.Join(" ", margin.Bars.Split(' ').Select(bar => bar.Split(':')[0])));
        Assert.Equal(width, margin.Margin.MarginSize);
    }

    [WpfFact]
    public async Task Edges_are_between_pixels_on_every_screen()
    {
        var scene = new EditorScene("a\nb\nc");
        var margin = new HostedMargin(scene);
        scene.View.Show("1 2 3", top: 3);
        await scene.CoverAsync("1+ 2- 3~");
        margin.Layout();

        margin.SetPixels(1.5);

        Assert.All(margin.Boxes, box =>
        {
            foreach (var edge in new[] { box.Place.Left, box.Place.Top, box.Place.Right, box.Place.Bottom })
                Assert.True(Math.Abs((edge * 1.5) - Math.Round(edge * 1.5)) < 1e-6, $"{edge} is inside of a pixel.");
        });
    }

    [WpfFact]
    public async Task Colours_are_those_of_Fonts_and_Colors_and_change_with_them()
    {
        var scene = new EditorScene("a\nb");
        scene.Formats.Choose(CoverageFormats.Covered, Colors.Blue);
        var margin = new HostedMargin(scene);
        scene.View.Show("1 2");
        await scene.CoverAsync("1+ 2-");
        Assert.Equal($"0-9:{Colors.Blue} 10-19:{Red}", margin.Bars);

        scene.Formats.Choose(CoverageFormats.NotCovered, Colors.Black);
        Assert.Equal($"0-9:{Colors.Blue} 10-19:{Colors.Black}", margin.Bars);
    }

    /// <summary>On the screen: a full bar, an empty one and half a bar, for those who do not tell the colours apart.</summary>
    [WpfFact]
    public async Task Each_kind_of_line_has_its_own_shape()
    {
        var scene = new EditorScene("a\nb\nc");
        var margin = new HostedMargin(scene);
        scene.View.Show("1 2 3");
        await scene.CoverAsync("1+ 2- 3~");

        var pixels = margin.Draw();

        Assert.Equal(".GGGGGG..", pixels(4));
        Assert.Equal(".RRRRRR..", pixels(10));
        Assert.Equal(".RR..RR..", pixels(14));
        Assert.Equal(".........", pixels(19));
        Assert.Equal(".YYY.....", pixels(24));
    }

    [WpfFact]
    public async Task Is_found_by_its_automation_id_and_says_how_many_lines_there_are_of_each_kind()
    {
        var scene = new EditorScene("a\nb\nc\nd");
        var margin = new HostedMargin(scene);
        scene.View.Show("1");
        await scene.CoverAsync("1+ 2+ 3- 4~");

        var peer = UIElementAutomationPeer.CreatePeerForElement(margin.Margin);

        Assert.Equal(AutomationIds.Margin, peer.GetAutomationId());
        Assert.Equal("Coverage: 2 covered, 1 partially covered, 1 not covered", peer.GetName());
        scene.Document.Replace("b\n", "");
        Assert.Equal("Coverage: 1 covered, 1 partially covered, 1 not covered", peer.GetName());
    }

    [WpfFact]
    public async Task The_tooltip_is_about_the_line_under_the_mouse()
    {
        var scene = new EditorScene("a\nb\nc\nd\ne");
        var margin = new HostedMargin(scene);
        scene.View.Show("1 2 3 4:5");
        await scene.CoverAsync("1+ 2- 4+ 5-");
        margin.Layout();

        Assert.Equal("Covered, 1 hit", TipAt(5));
        Assert.Equal("Not covered", TipAt(10));
        Assert.Null(TipAt(25));
        Assert.Equal("Lines 4-5: 1 covered, 1 not covered", TipAt(39));
        Assert.Null(TipAt(40));
        scene.AssertNothingFailed();

        string? TipAt(double y)
        {
            margin.Margin.PointAt(new Point(3, y));
            return margin.Margin.Tip.Text;
        }
    }

    [WpfFact]
    public async Task The_tooltip_finds_the_line_at_every_zoom()
    {
        var scene = new EditorScene("a\nb\nc");
        var margin = new HostedMargin(scene);
        scene.View.Show("1 2");
        await scene.CoverAsync("1+ 2+ 3+");
        scene.View.Zoom(50);
        margin.Layout();
        scene.Document.Replace("a", "1");
        margin.Margin.PointAt(new Point(3, 7));
        Assert.Equal("Covered, 1 hit", margin.Margin.Tip.Text);

        scene.View.Zoom(100);
        Assert.Null(margin.Margin.Tip.Text);
    }

    /// <summary>WPF tells of a mouse that moves, and not of what comes under one that rests.</summary>
    [WpfFact]
    public async Task The_tooltip_is_about_the_line_that_the_text_brings_under_the_mouse_and_goes_away_when_somebody_types()
    {
        var scene = new EditorScene("a\nb\nc\nd");
        var margin = new HostedMargin(scene);
        scene.View.Show("1 2");
        await scene.CoverAsync("1+ 2+ 3-");
        margin.Layout();
        margin.Margin.PointAt(new Point(3, 15));
        Assert.Equal("Covered, 1 hit", margin.Margin.Tip.Text);

        scene.View.Show("1 2", fresh: "1");
        Assert.Equal("Covered, 1 hit", margin.Margin.Tip.Text);

        scene.View.Show("2 3", fresh: "3", top: 10);
        Assert.Equal("Not covered", margin.Margin.Tip.Text);
        await scene.CoverAsync("1+ 2+ 3+");
        Assert.Equal("Covered, 1 hit", margin.Margin.Tip.Text);
        scene.View.Show("3 4", fresh: "4", top: 20);
        Assert.Null(margin.Margin.Tip.Text);
        scene.View.Show("2 3", fresh: "2", top: 10);
        Assert.Equal("Covered, 1 hit", margin.Margin.Tip.Text);

        scene.Document.Replace("b", "B");
        scene.View.Show("2 3", fresh: "2", top: 10);
        Assert.Null(margin.Margin.Tip.Text);
        scene.View.Show("2 3", fresh: "2", top: 10);
        Assert.Null(margin.Margin.Tip.Text);
        margin.Margin.PointAt(new Point(3, 16));
        Assert.Equal("Covered, 1 hit", margin.Margin.Tip.Text);
        scene.AssertNothingFailed();
    }

    [WpfFact]
    public async Task Listens_to_nothing_after_it_is_closed()
    {
        var scene = new EditorScene("a\nb");
        var margin = new HostedMargin(scene);
        scene.View.Show("1 2");
        await scene.CoverAsync("1+ 2+");
        Assert.Equal($"0-19:{Green}", margin.Bars);

        margin.Margin.Dispose();

        await scene.CoverAsync("1-");
        Assert.Equal($"0-19:{Green}", margin.Bars);
        Assert.True(scene.View.IsForgotten, "It still listens to the view.");
        Assert.True(scene.Formats.IsForgotten, "It still listens to the colours.");
    }
}
