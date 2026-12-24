using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using CoverageTools.Core;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Logic.ToolWindow;
using CoverageTools.VisualStudio.Services;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Tests.ToolWindow;

/// <summary>What the window looks like: its colours, and where things are in it.</summary>
[Collection(WindowCollection.Name)]
public class CoverageLookTests
{
    private static readonly Notice[] Notices =
        [new(NoticeSeverity.Error, "The coverage run failed.", ShowOutput: true), new(NoticeSeverity.Warning, "Two reports were skipped.")];

    // Its colours.

    /// <summary>
    /// All that is behind has one colour here, and all that is said another. The edges of a letter are a mix of the two, a little different for each part of
    /// the colour, and not always quite opaque: what is of neither has too much of a third part, or too little of all.
    /// </summary>
    [WpfTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Every_colour_is_of_the_theme_and_follows_a_change_of_it(bool hasCoverage)
    {
        using var scene = await WindowScene.OpenAsync(hasCoverage ? WindowScene.Few : [], theme: new FakeTheme(Colors.Red, Colors.Lime));
        scene.Service.Notices = Notices;
        await scene.RaiseAsync(StateParts.Notices);
        // Not in the filter: the cursor in it is of no theme.
        await scene.ActivateAsync();
        AssertColours("At first", "red and lime", color => color.B <= 3 && color.R + color.G is > 160 and < 350);

        scene.Window.Resources = new FakeTheme(Colors.Blue, Colors.Yellow);
        await scene.SettleAsync();
        AssertColours("After a change of theme", "blue and yellow", color => Math.Abs(color.R - color.G) <= 3 && color.R + color.B is > 160 and < 350);

        void AssertColours(string when, string colours, Func<Color, bool> isOfThem)
        {
            var picture = Picture.Of(scene.Control);
            for (var y = 0; y < picture.Height; y++)
            {
                for (var x = 0; x < picture.Width; x++)
                {
                    var color = picture[x, y];
                    if (color.A >= 253 && isOfThem(color)) continue;
                    var element = VisualTreeHelper.HitTest(scene.Control, new Point(x, y))?.VisualHit;
                    Assert.Fail($"{when}, the pixel at {x}, {y} is {color} and not of {colours}. It is in a {element?.GetType().Name ?? "hole"}.");
                }
            }
        }
    }

    [WpfFact]
    public async Task The_selected_row_has_colours_of_its_own_and_others_when_the_keyboard_is_somewhere_else()
    {
        var theme = FakeTheme.WithAColorPerKey();
        using var scene = await WindowScene.OpenAsync(WindowScene.Few, theme: theme);
        AssertLooks("b.cs", TreeViewColors.BackgroundBrushKey, TreeViewColors.BackgroundTextBrushKey, ProgressBarColors.IndicatorFillBrushKey);

        await scene.ActivateAsync();
        Assert.Equal("src", scene.Focused);
        AssertLooks(
            "src", TreeViewColors.SelectedItemActiveBrushKey, TreeViewColors.SelectedItemActiveTextBrushKey, TreeViewColors.SelectedItemActiveTextBrushKey);

        await scene.FocusAsync(AutomationIds.Filter);
        AssertLooks(
            "src", TreeViewColors.SelectedItemInactiveBrushKey, TreeViewColors.SelectedItemInactiveTextBrushKey,
            TreeViewColors.SelectedItemInactiveTextBrushKey);

        void AssertLooks(string name, ThemeResourceKey back, ThemeResourceKey text, ThemeResourceKey bar)
        {
            var row = scene.Row(name);
            // After the last column, where nothing is drawn but the row.
            var at = row.TranslatePoint(new Point(row.ActualWidth - 4, 4), scene.Control);
            Assert.Equal(ColorOf(theme[back]), Picture.Of(scene.Control)[(int)at.X, (int)at.Y]);
            Assert.All(scene.All<TextBlock>(row), block => Assert.Equal(ColorOf(theme[text]), ColorOf(block.Foreground)));
            Assert.Equal(ColorOf(theme[bar]), ColorOf(scene.All<PercentBar>(row).Single().GetValue(PercentBar.FillProperty)));
        }
    }

    [WpfFact]
    public async Task The_frame_around_the_row_with_the_keyboard_is_of_the_theme()
    {
        var theme = FakeTheme.WithAColorPerKey();
        using var scene = await WindowScene.OpenAsync(WindowScene.Few, theme: theme);
        await scene.ActivateAsync();
        await scene.PressAsync(Key.Down);

        var frame = Assert.Single(scene.All<Rectangle>(), rectangle => rectangle is { IsVisible: true, Stroke: not null });
        Assert.Equal(ColorOf(theme[TreeViewColors.FocusVisualBorderBrushKey]), ColorOf(frame.Stroke));
        var row = scene.Row("deep");
        Assert.Equal((row.ActualWidth, scene.TopOf(row)), (frame.ActualWidth, scene.TopOf(frame)));
    }

    // Where things are.

    [WpfTheory]
    [InlineData(12, 1)]
    [InlineData(12, 1.25)]
    [InlineData(12, 2)]
    [InlineData(30, 1)]
    public async Task Nothing_overlaps_and_no_number_is_cut_however_narrow_the_window_is(double fontSize, double scale)
    {
        CoveredFile[] files = [.. WindowScene.Few, Sample.File("/w/big.cs", 12_345, 23_456, 1_234, 2_345)];
        using var scene = await WindowScene.OpenAsync(files, width: 900, theme: FakeTheme.Dark(fontSize));
        await scene.ActivateAsync();
        await scene.PressAsync(Key.Down);
        // Visual Studio has one or the other, by the scale of the screen.
        foreach (var mode in new[] { TextFormattingMode.Display, TextFormattingMode.Ideal })
        {
            TextOptions.SetTextFormattingMode(scene.Window, mode);
            foreach (var width in new[] { 900, 600, 450, 360, 300, 240, 200, 160, 120, 90, 60 })
            {
                await scene.ResizeAsync(width);
                await scene.ScaleAsync(scale);
                AssertFits(scene, $"{width} wide, in {mode} mode");
                if (width == 900 && fontSize == 12)
                    Assert.All(CellsOf(scene.Row("src")), cell => Assert.True(cell.IsVisible, $"With room for all, a {cell.GetType().Name} is hidden."));
                if (mode == TextFormattingMode.Ideal && width is 600 or 240 && scale != 1.25)
                    scene.Photograph($"window-{width}-font-{fontSize}-scale-{scale * 100}", scale);
            }
        }
    }

    [WpfTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_headings_are_over_their_columns_with_a_scroll_bar_and_without_one(bool isLong)
    {
        using var scene = await WindowScene.OpenAsync(isLong ? WindowScene.Many(1_000) : WindowScene.Few);
        Assert.Equal(isLong ? Visibility.Visible : Visibility.Collapsed, scene.List.Viewer.ComputedVerticalScrollBarVisibility);

        var cells = CellsOf(scene.ElementsInSight[0]);
        var headings = CellsOf(scene.All<CoverageHeader>().Single());

        // That of the coverage is over the bar and the percentage. In the long list there are no branches.
        Assert.Equal(PlaceOf(cells[0], cells[0]), PlaceOf(headings[0], headings[0]));
        Assert.Equal(PlaceOf(cells[1], cells[2]), PlaceOf(headings[1], headings[1]));
        Assert.Equal(PlaceOf(cells[3], cells[3]), PlaceOf(headings[2], headings[2]));
        Assert.Equal((!isLong, !isLong), (cells[4].IsVisible, headings[3].IsVisible));
        if (!isLong) Assert.Equal(PlaceOf(cells[4], cells[4]), PlaceOf(headings[3], headings[3]));

        (double Left, double Right) PlaceOf(FrameworkElement first, FrameworkElement last) => (
            Math.Round(first.TranslatePoint(default, scene.Control).X, 1),
            Math.Round(last.TranslatePoint(new Point(last.ActualWidth, 0), scene.Control).X, 1));
    }

    [WpfTheory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public async Task The_bars_are_sharp_at_every_scale(double scale)
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few, theme: new FakeTheme(Colors.White, Colors.Black));
        await scene.ScaleAsync(scale);

        var picture = Picture.Of(scene.Control, scale);
        var bars = scene.All<PercentBar>().Where(bar => bar.IsVisible).ToList();
        // One for each row and that of the total.
        Assert.Equal(10, bars.Count);
        foreach (var bar in bars)
        {
            var (from, to) = (bar.TranslatePoint(default, scene.Control), bar.TranslatePoint(new Point(bar.ActualWidth, bar.ActualHeight), scene.Control));
            for (var y = (int)Math.Floor(from.Y * scale + 0.01); y < to.Y * scale - 0.01; y++)
            {
                for (var x = (int)Math.Floor(from.X * scale + 0.01); x < to.X * scale - 0.01; x++)
                {
                    var color = picture[x, y];
                    Assert.True(color == Colors.White || color == Colors.Black, $"In a bar from {from} to {to}, the pixel at {x}, {y} is {color}.");
                }
            }
        }
    }

    [WpfFact]
    public async Task The_notices_are_above_and_wrap_where_they_have_no_room()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few, theme: FakeTheme.Light());
        scene.Service.Notices = Notices;
        await scene.RaiseAsync(StateParts.Notices);
        await scene.ActivateAsync();
        scene.Photograph("window-notices");
        var wide = scene.All<NoticeView>().First().ActualHeight;

        await scene.ResizeAsync(150);
        scene.Photograph("window-notices-narrow");

        var notice = scene.All<NoticeView>().First();
        Assert.True(notice.ActualHeight > wide * 1.5, $"A notice is {notice.ActualHeight} high in a narrow window, and {wide} in a wide one.");
        var dismiss = scene.Find(AutomationIds.Dismiss);
        var end = dismiss.TranslatePoint(new Point(dismiss.ActualWidth, 0), scene.Control).X;
        Assert.True(end <= 150, $"The button that dismisses it ends at {end}, out of sight.");
    }

    private static Color ColorOf(object brush) => ((SolidColorBrush)brush).Color;

    /// <summary>The name, the bar, the percentage, the lines and the branches; in the header, one for the bar and the percentage.</summary>
    private static List<FrameworkElement> CellsOf(DependencyObject rowOrHeader) =>
        PanelIn(rowOrHeader).Children.Cast<FrameworkElement>().ToList();

    private static ColumnsPanel PanelIn(DependencyObject root)
    {
        var child = VisualTreeHelper.GetChild(root, 0);
        return child as ColumnsPanel ?? PanelIn(child);
    }

    private static void AssertFits(WindowScene scene, string when)
    {
        foreach (var panel in scene.All<Panel>().Where(panel => panel.IsVisible && panel is ColumnsPanel or TotalLine or TopPanel))
        {
            var cells = panel.Children.Cast<FrameworkElement>().Where(cell => cell.IsVisible).ToList();
            var places = cells.Select(LayoutInformation.GetLayoutSlot).ToList();
            for (var i = 0; i < cells.Count; i++)
            {
                var here = $"{when}, in a {panel.GetType().Name} of {panel.ActualWidth}, a {cells[i].GetType().Name} is at {places[i]}";
                Assert.True(places[i].Right <= panel.ActualWidth + 1, $"{here}.");
                for (var j = 0; j < i; j++)
                {
                    var both = Rect.Intersect(places[i], places[j]);
                    Assert.True(both.IsEmpty || both.Width <= 1 || both.Height <= 1, $"{here}, over a {cells[j].GetType().Name} at {places[j]}.");
                }

                // The first one is the name or the total, which gives way to the numbers and ends with three dots.
                if (panel is TopPanel || cells[i] == panel.Children[0]) continue;
                foreach (var text in cells[i] is TextBlock block ? [block] : scene.All<TextBlock>(cells[i]))
                {
                    var end = text.TranslatePoint(new Point(WidthOf(text), 0), cells[i]).X;
                    Assert.True(end <= places[i].Width + 1, $"{here}, and \"{text.Text}\" needs {end}.");
                }
            }
        }
    }

    /// <summary>What a text needs to be whole.</summary>
    private static double WidthOf(TextBlock text)
    {
        var whole = new TextBlock { Text = text.Text, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight };
        TextOptions.SetTextFormattingMode(whole, TextOptions.GetTextFormattingMode(text));
        VisualTreeHelper.SetRootDpi(whole, VisualTreeHelper.GetDpi(text));
        whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return whole.DesiredSize.Width;
    }
}
