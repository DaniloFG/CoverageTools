using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CoverageTools.VisualStudio.Editor;
using CoverageTools.VisualStudio.Logic.Editor;

namespace CoverageTools.VisualStudio.Tests.Editor;

public class CoverageBackgroundTests
{
    private const string Green = "#FF3B9A3B";
    private const string Yellow = "#FFC27D00";
    private const string Red = "#FFDC3C41";

    [WpfFact]
    public async Task Marked_lines_have_a_background_behind_their_text_from_side_to_side()
    {
        var scene = await OpenAsync("a\nb\nc\nd", "1+ 2- 4~");
        scene.View.Show("1 ^2 3 4", left: 30, width: 300);

        Assert.Equal($"0-10:{Green} 16-26:{Red} 36-46:{Yellow}", scene.View.Layer.ToString());
        Assert.All(Backgrounds(scene), background =>
        {
            Assert.Equal((30, 300), (Canvas.GetLeft(background), background.Width));
            Assert.Equal(MarkColors.BackgroundOpacity, background.Fill.Opacity);
            Assert.False(background.IsHitTestVisible);
        });
    }

    [WpfFact]
    public async Task There_is_none_unless_the_option_asks_for_it()
    {
        var scene = await OpenAsync("a\nb", "1+", backgrounds: false);
        scene.View.Show("1 2");
        Assert.True(scene.View.Layer.IsEmpty);

        await scene.ShowMarksAsync(true, backgrounds: true);
        Assert.Equal($"0-10:{Green}", scene.View.Layer.ToString());

        await scene.ShowMarksAsync(false);
        Assert.True(scene.View.Layer.IsEmpty);
    }

    [WpfFact]
    public async Task Only_lines_that_are_new_are_painted_again()
    {
        var scene = await OpenAsync("a\nb\nc\nd\ne\nf", "1+ 2+ 3+ 4+ 5+ 6+");
        scene.View.Show("1 2 3 4 5");
        Assert.Equal(5, scene.View.Layer.Added);

        scene.View.Show("2 3 4 5 6", fresh: "6", top: 10);

        Assert.Equal(6, scene.View.Layer.Added);
        Assert.Equal(5, scene.View.Layer.Elements.Count);
    }

    [WpfFact]
    public async Task Goes_along_when_the_text_is_scrolled_sideways_or_gets_more_room()
    {
        var scene = await OpenAsync("a\nb", "1+ 2-");
        scene.View.Show("1 2");

        scene.View.Show("1 2", fresh: "", left: 40);
        Assert.All(Backgrounds(scene), background => Assert.Equal((40, 200), (Canvas.GetLeft(background), background.Width)));

        scene.View.Show("1 2", fresh: "", left: 40, width: 500);
        Assert.All(Backgrounds(scene), background => Assert.Equal((40, 500), (Canvas.GetLeft(background), background.Width)));
        Assert.Equal(2, scene.View.Layer.Added);
    }

    [WpfFact]
    public async Task Other_coverage_and_other_colours_are_seen_at_once()
    {
        var scene = await OpenAsync("a\nb", "1+ 2-");
        scene.View.Show("1 2");

        await scene.CoverAsync("1- 2+");
        Assert.Equal($"0-10:{Red} 10-20:{Green}", scene.View.Layer.ToString());

        scene.Formats.Choose(CoverageFormats.Covered, Colors.Blue);
        Assert.Equal($"0-10:{Red} 10-20:{Colors.Blue}", scene.View.Layer.ToString());

        await scene.ForgetAsync();
        Assert.True(scene.View.Layer.IsEmpty);
    }

    [WpfFact]
    public async Task Listens_to_nothing_after_the_editor_is_closed()
    {
        var scene = await OpenAsync("a", "1+");
        scene.View.Show("1");

        scene.View.Close();

        await scene.CoverAsync("1-");
        Assert.Equal($"0-10:{Green}", scene.View.Layer.ToString());
        Assert.True(scene.View.IsForgotten, "It still listens to the view.");
        Assert.True(scene.Formats.IsForgotten, "It still listens to the colours.");
    }

    [WpfFact]
    public void What_is_not_a_file_is_left_alone()
    {
        var scene = new EditorScene("a");
        var view = scene.Open(null);

        new CoverageBackground(scene.Documents, scene.FormatMaps).TextViewCreated(view.View);

        scene.AssertNothingFailed();
        Assert.DoesNotContain(view.Mock.Invocations, call => call.Method.Name.StartsWith("add_", StringComparison.Ordinal));
    }

    private static async Task<EditorScene> OpenAsync(string text, string marks, bool backgrounds = true)
    {
        var scene = new EditorScene(text);
        new CoverageBackground(scene.Documents, scene.FormatMaps).TextViewCreated(scene.View.View);
        await scene.ShowMarksAsync(true, backgrounds);
        await scene.CoverAsync(marks);
        return scene;
    }

    private static IEnumerable<System.Windows.Shapes.Rectangle> Backgrounds(EditorScene scene)
    {
        scene.AssertNothingFailed();
        Assert.False(scene.View.Layer.IsEmpty);
        return scene.View.Layer.Elements.Select(element => Assert.IsType<System.Windows.Shapes.Rectangle>(element.Adornment));
    }
}
