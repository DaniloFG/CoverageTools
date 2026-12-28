using System.Windows.Input;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Services;
using CoverageTools.VisualStudio.ToolWindow;

namespace CoverageTools.VisualStudio.Tests.ToolWindow;

/// <summary>What the keyboard and the mouse do in the window.</summary>
[Collection(WindowCollection.Name)]
public class CoverageListInputTests
{
    [WpfFact]
    public async Task The_keys_go_through_the_list_as_through_a_tree()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        await scene.ActivateAsync();
        var path = new List<string> { scene.Focused };
        foreach (var key in new[]
        {
            Key.Down, Key.Down, Key.Left, Key.Left, Key.Down, Key.Up, Key.Right, Key.Right, Key.End, Key.Home, Key.Left, Key.Left, Key.Down, Key.Up, Key.Right,
        })
        {
            await scene.PressAsync(key);
            path.Add($"{key}: {scene.Focused} of {scene.ViewModel.Rows.Count}");
        }

        Assert.Equal(
        [
            "src", "Down: deep of 9", "Down: c.cs of 9", "Left: deep of 9", "Left: deep of 7", "Down: a.cs of 7", "Up: deep of 7", "Right: deep of 9",
            "Right: c.cs of 9", "End: z.cs of 9", "Home: src of 9", "Left: src of 4", "Left: src of 4", "Down: test of 4", "Up: src of 4", "Right: src of 9",
        ], path);
    }

    [WpfFact]
    public async Task A_page_goes_to_the_end_of_what_is_in_sight_and_then_further()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Many(1_000));
        await scene.ActivateAsync();
        var last = scene.RowsInSight[(int)scene.List.Viewer.ViewportHeight - 1];

        await scene.PressAsync(Key.PageDown);
        Assert.Equal(last, scene.Focused);
        await scene.PressAsync(Key.PageDown);
        Assert.Equal(last, scene.RowsInSight[0]);
        Assert.Equal(scene.RowsInSight[(int)scene.List.Viewer.ViewportHeight - 1], scene.Focused);
        await scene.PressAsync(Key.PageUp, Key.PageUp);
        Assert.Equal("src", scene.Focused);
    }

    [WpfFact]
    public async Task Enter_opens_a_file_at_its_first_line_that_is_not_covered_and_closes_a_folder()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        await scene.ActivateAsync();

        await scene.PressAsync(Key.Down, Key.Enter);
        Assert.Equal(("deep", 7), (scene.Focused, scene.RowsInSight.Count));
        await scene.PressAsync(Key.Down, Key.Enter);

        Assert.Equal(["OpenFile /w/src/a.cs 6"], scene.Service.Calls);
    }

    [WpfFact]
    public async Task Letters_go_to_the_row_whose_name_begins_with_them()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        await scene.ActivateAsync();

        await scene.TypeAsync("e.");
        Assert.Equal("e.cs", scene.Focused);
    }

    [WpfFact]
    public async Task Tab_goes_around_the_window_in_both_directions()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        scene.Service.Notices = [new Notice(NoticeSeverity.Error, "The coverage run failed.", ShowOutput: true)];
        await scene.RaiseAsync(StateParts.Notices);
        await scene.ActivateAsync();
        await scene.PressAsync(Key.Down);
        string[] stops = ["deep", AutomationIds.ShowOutput, AutomationIds.Dismiss, AutomationIds.Filter, "Name", "Coverage", "deep"];

        Assert.Equal(stops, await GoAroundAsync(back: false));
        Assert.Equal(stops.Reverse(), await GoAroundAsync(back: true));

        async Task<List<string>> GoAroundAsync(bool back)
        {
            var path = new List<string> { scene.Focused };
            for (var i = 1; i < stops.Length; i++)
            {
                await scene.TabAsync(back);
                path.Add(scene.Focused);
            }
            return path;
        }
    }

    [WpfFact]
    public async Task Tab_is_a_key_of_the_window_too()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        await scene.ActivateAsync();
        await scene.PressAsync(Key.Tab);
        Assert.Equal(AutomationIds.Filter, scene.Focused);
    }

    [WpfFact]
    public async Task A_click_on_the_arrow_closes_a_folder_and_selects_nothing()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        await scene.ClickAsync(scene.All<Glyph>(scene.Row("src")).Single());

        Assert.Equal(["src", "test", "e.cs", "z.cs"], scene.RowsInSight);
        Assert.Equal(-1, scene.List.SelectedIndex);
    }

    [WpfFact]
    public async Task A_click_selects_and_a_second_one_opens()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        await scene.ClickAsync(scene.All<NameCell>(scene.Row("a.cs")).Single().Text);
        Assert.Equal(("a.cs", 4), (scene.Focused, scene.List.SelectedIndex));
        Assert.Empty(scene.Service.Calls);
        await scene.ClickAsync(scene.All<NameCell>(scene.Row("a.cs")).Single().Text, count: 2);
        Assert.Equal(["OpenFile /w/src/a.cs 6"], scene.Service.Calls);

        await scene.ClickAsync(scene.All<NameCell>(scene.Row("src")).Single().Text);
        await scene.ClickAsync(scene.All<NameCell>(scene.Row("src")).Single().Text, count: 2);
        Assert.Equal(["src", "test", "e.cs", "z.cs"], scene.RowsInSight);
        Assert.Equal("src", scene.Focused);
    }
}
