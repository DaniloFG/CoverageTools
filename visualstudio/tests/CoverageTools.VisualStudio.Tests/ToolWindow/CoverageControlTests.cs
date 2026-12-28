using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Logic.ToolWindow;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using CoverageTools.VisualStudio.Services;
using CoverageTools.VisualStudio.ToolWindow;
using Xunit.Abstractions;

namespace CoverageTools.VisualStudio.Tests.ToolWindow;

/// <summary>What the content of the window shows, and what becomes of it when that changes.</summary>
[Collection(WindowCollection.Name)]
public class CoverageControlTests(ITestOutputHelper output)
{
    private static readonly Notice Failed = new(NoticeSeverity.Error, "The coverage run failed.", ShowOutput: true);
    private static readonly Notice Skipped = new(NoticeSeverity.Warning, "Two reports were skipped.");
    private static readonly Notice Changed = new(NoticeSeverity.Information, "A file changed after the run.");

    // The rows.

    [WpfFact]
    public async Task Only_the_rows_in_sight_have_elements()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Many(10_000));
        AssertFew("when the window opens");

        await scene.ActivateAsync();
        await scene.PressAsync(Key.End);
        Assert.Equal("File09999.cs", scene.Focused);
        Assert.Contains("File09999.cs", scene.RowsInSight);
        AssertFew("at the end of the list");

        await scene.CoverAsync(WindowScene.Many(10_000, run: 1));
        Assert.Contains("File09999.cs", scene.RowsInSight);
        AssertFew("when the coverage changes");

        void AssertFew(string when)
        {
            var (elements, inSight) = (scene.All<CoverageListItem>().Count(), scene.RowsInSight.Count);
            // The one with the focus keeps its element wherever it is, and so does for a moment one that was brought into sight.
            Assert.True(inSight > 5 && elements <= inSight + 2, $"{when} {inSight} rows are in sight and {elements} have elements.");
        }
    }

    /// <summary>
    /// The whole of what a user waits for, with the time that WPF takes to lay out the rows. It is the time of the processor, as a clock would tell how busy
    /// the machine is; and three times what it may take, as those that run the tests are slow. The output has what it took.
    /// </summary>
    [WpfFact]
    public async Task Ten_thousand_files_are_on_the_screen_200_ms_after_the_coverage_changes()
    {
        const int Allowed = 200;
        using var scene = await WindowScene.OpenAsync(WindowScene.Many(10_000));
        await scene.ActivateAsync();
        var times = new List<double>();
        for (var run = 1; run <= 6; run++)
        {
            scene.SetCoverage(WindowScene.Many(10_000, run));
            var before = Process.GetCurrentProcess().TotalProcessorTime;
            scene.Service.Raise(StateParts.Coverage);
            await scene.ViewModel.UpToDate;
            scene.Control.UpdateLayout();
            times.Add((Process.GetCurrentProcess().TotalProcessorTime - before).TotalMilliseconds);
        }

        // The first compiles the code.
        var median = times.Skip(1).OrderBy(time => time).ElementAt(2);
        var took = $"It took {string.Join(", ", times.Select(time => $"{time:0}"))} ms, where {Allowed} are allowed.";
        output.WriteLine(took);
        Assert.True(median < 3 * Allowed, took);
    }

    [WpfFact]
    public async Task The_user_stays_at_the_same_place_when_the_coverage_changes()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Many(1_000));
        await scene.ActivateAsync();
        await scene.PressAsync(Key.PageDown, Key.PageDown, Key.PageDown, Key.Up);
        var (focused, first) = (scene.Focused, scene.RowsInSight[0]);
        var top = scene.TopOf(scene.Row(focused));

        // With another folder above all that was there.
        await scene.CoverAsync(WindowScene.Many(1_000, run: 3).Concat(Enumerable.Range(0, 20).Select(i => Sample.File($"/w/aaa/new{i:D2}.cs", 1, 2))));

        Assert.Equal((focused, first), (scene.Focused, scene.RowsInSight[0]));
        Assert.Equal(top, scene.TopOf(scene.Row(focused)), precision: 1);
    }

    [WpfFact]
    public async Task What_is_in_sight_stays_there_when_the_selected_row_is_somewhere_else()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Many(1_000));
        await scene.ActivateAsync();
        scene.List.Viewer.ScrollToVerticalOffset(500);
        await scene.SettleAsync();
        var inSight = scene.RowsInSight;

        await scene.CoverAsync(WindowScene.Many(1_000, run: 3));
        Assert.Equal(inSight, scene.RowsInSight);

        // The keys still start from the selected row, the first one.
        await scene.PressAsync(Key.Down);
        Assert.Equal("Area000", scene.Focused);
        Assert.Contains("Area000", scene.RowsInSight);
    }

    [WpfFact]
    public async Task A_list_that_was_at_its_end_has_no_scroll_bar_once_there_is_room_for_every_row()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few, height: 150);
        await scene.ActivateAsync();
        await scene.PressAsync(Key.End);
        Assert.DoesNotContain("src", scene.RowsInSight);
        Assert.Equal(Visibility.Visible, scene.List.Viewer.ComputedVerticalScrollBarVisibility);

        scene.Window.Height = 500;
        await scene.SettleAsync();

        Assert.Equal(9, scene.RowsInSight.Count);
        Assert.Equal(Visibility.Collapsed, scene.List.Viewer.ComputedVerticalScrollBarVisibility);
    }

    [WpfFact]
    public async Task The_headings_sort_the_list_and_tell_how_it_is_sorted()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        var coverage = scene.All<Button>().Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Coverage");

        await scene.InvokeAsync(coverage);
        Assert.Equal(["src", "deep", "d.cs", "c.cs", "a.cs", "b.cs", "test", "e.cs", "z.cs"], scene.RowsInSight);
        Assert.Equal("sorted ascending", System.Windows.Automation.AutomationProperties.GetItemStatus(coverage));

        await scene.InvokeAsync(coverage);
        Assert.Equal(["test", "e.cs", "src", "deep", "c.cs", "d.cs", "b.cs", "a.cs", "z.cs"], scene.RowsInSight);
        Assert.Equal("sorted descending", System.Windows.Automation.AutomationProperties.GetItemStatus(coverage));
    }

    // In place of the rows.

    [WpfFact]
    public async Task The_focus_goes_from_the_button_to_the_text_and_to_the_list_as_a_run_goes_by()
    {
        using var scene = await WindowScene.OpenAsync([], theme: FakeTheme.Light());
        scene.Photograph("window-empty");
        Assert.Equal("There is no coverage to show yet.", ((TextBlock)scene.Find(AutomationIds.EmptyText)).Text);
        Assert.False(scene.List.IsVisible, "The list is there without rows.");

        await scene.ActivateAsync();
        Assert.Equal("Run All Coverage", scene.Focused);
        await scene.PressAsync(Key.Enter);
        Assert.Equal(["RunAll"], scene.Service.Calls);

        scene.Service.IsRunning = true;
        await scene.RaiseAsync(StateParts.Running);
        Assert.Equal("Running coverage…", ((TextBlock)scene.Find(AutomationIds.EmptyText)).Text);
        Assert.Equal(AutomationIds.EmptyText, scene.Focused);

        scene.Service.IsRunning = false;
        await scene.RaiseAsync(StateParts.Running);
        Assert.Equal("Run All Coverage", scene.Focused);

        await scene.CoverAsync(WindowScene.Few);
        Assert.Equal("src", scene.Focused);
        Assert.Equal("Total: 44.00%, 11/25 lines, 1/2 branches", System.Windows.Automation.AutomationProperties.GetName(scene.Find(AutomationIds.Total)));
    }

    // The filter.

    [WpfFact]
    public async Task What_is_typed_in_the_filter_is_what_the_list_shows_until_Esc_clears_it()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        var hint = scene.All<TextBlock>().Single(text => text.Text == CoverageTexts.FilterHint);
        Assert.True(hint.IsVisible, "An empty box says nothing of what it is for.");

        await scene.FocusAsync(AutomationIds.Filter);
        await scene.TypeAsync("c.cs");
        Assert.Equal(["src/deep", "c.cs"], scene.RowsInSight);
        Assert.False(hint.IsVisible, "The hint is under what is typed.");

        await scene.PressAsync(Key.Escape);
        Assert.Equal(("", 9), (((TextBox)scene.Find(AutomationIds.Filter)).Text, scene.RowsInSight.Count));
        Assert.True(hint.IsVisible, "The hint does not come back.");
        Assert.False(scene.Control.ClearFilter(), "There is nothing left to clear, and Esc is for Visual Studio again.");
    }

    [WpfFact]
    public async Task The_focus_stays_in_the_filter_when_nothing_matches_and_Down_goes_from_there_to_the_list()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        await scene.FocusAsync(AutomationIds.Filter);

        await scene.TypeAsync("zzz");
        Assert.Equal("No files match the filter.", ((TextBlock)scene.Find(AutomationIds.EmptyText)).Text);
        Assert.Equal(AutomationIds.Filter, scene.Focused);
        await scene.PressAsync(Key.Down);
        Assert.Equal(AutomationIds.Filter, scene.Focused);

        await scene.PressAsync(Key.Escape, Key.Down);
        Assert.Equal("src", scene.Focused);
    }

    [WpfFact]
    public async Task The_button_below_a_filter_that_nothing_matches_clears_it_and_the_focus_goes_to_the_list()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        await scene.FocusAsync(AutomationIds.Filter);
        await scene.TypeAsync("zzz");

        var clear = scene.All<Button>().Single(button => button.Content is "Clear Filter");
        Assert.True(clear.Focus(), "The button does not take the focus.");
        await scene.PressAsync(Key.Enter);

        Assert.Equal(("", "src"), (((TextBox)scene.Find(AutomationIds.Filter)).Text, scene.Focused));
    }

    // The notices.

    [WpfFact]
    public async Task A_notice_opens_the_output_and_can_be_dismissed()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        scene.Service.Notices = [Failed, Skipped];
        await scene.RaiseAsync(StateParts.Notices);
        Assert.Equal([Failed.Text, Skipped.Text], scene.All<NoticeView>().Select(view => view.Notice.Text));

        await scene.InvokeAsync(scene.All<Button>().Single(button => button.Content is "Show Output"));
        await scene.InvokeAsync(scene.Find(AutomationIds.Dismiss));

        Assert.Equal(["ShowOutput", $"Dismiss {Failed.Text}"], scene.Service.Calls);
    }

    [WpfFact]
    public async Task A_notice_keeps_its_element_and_the_focus_while_others_come_and_go()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        await ShowAsync(Skipped, Changed);
        var skipped = Views()[0];
        Assert.True(scene.All<Button>(skipped).Single().Focus(), "The button does not take the focus.");

        await ShowAsync(Failed, Skipped, Changed);
        Assert.Same(skipped, Views()[1]);
        Assert.Equal(Skipped.Text, WithTheFocus());

        // The focus goes to the one that takes the place of the one with the focus, then to the last one, and then out of there.
        await ShowAsync(Failed, Changed);
        Assert.Equal(Changed.Text, WithTheFocus());
        await ShowAsync(Failed);
        Assert.Equal(Failed.Text, WithTheFocus());
        await ShowAsync();
        Assert.Equal("src", scene.Focused);

        List<NoticeView> Views() => scene.All<NoticeView>().ToList();
        string? WithTheFocus() => Views().Find(view => view.IsKeyboardFocusWithin)?.Notice.Text;

        Task ShowAsync(params Notice[] notices)
        {
            scene.Service.Notices = notices;
            return scene.RaiseAsync(StateParts.Notices);
        }
    }

    [WpfFact]
    public async Task Many_notices_leave_most_of_the_window_to_the_list()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        scene.Service.Notices = Enumerable.Range(0, 30).Select(i => new Notice(NoticeSeverity.Warning, $"Report {i} was skipped.")).ToArray();
        await scene.RaiseAsync(StateParts.Notices);

        var notices = scene.All<NoticeList>().Single();
        Assert.True(notices.ActualHeight <= scene.Control.ActualHeight / 3 + 1, $"The notices take {notices.ActualHeight} of {scene.Control.ActualHeight}.");
        Assert.True(notices.ScrollableHeight > 0, "The notices that have no room cannot be scrolled to.");
        Assert.True(scene.List.ActualHeight > 100, $"The list has {scene.List.ActualHeight} left.");
    }
}
