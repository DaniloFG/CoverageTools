using System.ComponentModel.Composition.Hosting;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using CoverageTools.Core;
using CoverageTools.Core.Adapters;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using CoverageTools.VisualStudio.Services;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio.PlatformUI;

namespace CoverageTools.VisualStudio.Tests.ToolWindow;

/// <summary>What is in the dialog of the project picker, in a plain window: only Visual Studio opens the dialog itself.</summary>
[Collection(WindowCollection.Name)]
public class ProjectPickerViewTests
{
    private static readonly Project A = WindowScene.NewProject("/w/one", "a");
    private static readonly Project B = WindowScene.NewProject("/w/one", "b");
    private static readonly Project C = WindowScene.NewProject("/w/two", "c");

    [WpfFact]
    public async Task Each_project_has_a_tick_and_those_of_the_last_run_come_ticked()
    {
        using var scene = await OpenAsync([A, B, C], remembered: [B.Key]);
        scene.Photograph("picker");

        Assert.Equal(["a: False", "b: True", "c: False"], Ticks(scene));
        Assert.Equal("b", scene.Focused);
        Assert.Equal(
            ["Tick the test projects to run coverage for", "one", "two"],
            scene.All<TextBlock>().Where(text => text.Parent is Panel).Select(text => text.Text));
    }

    [WpfFact]
    public async Task The_keys_go_from_one_project_to_another_and_Space_ticks()
    {
        using var scene = await OpenAsync([A, B, C]);
        var path = new List<string> { scene.Focused };
        foreach (var key in new[] { Key.Down, Key.Down, Key.Down, Key.Up, Key.Home, Key.End, Key.PageUp, Key.PageDown })
        {
            await scene.PressAsync(key);
            path.Add($"{key}: {scene.Focused}");
        }
        Assert.Equal(["a", "Down: b", "Down: c", "Down: c", "Up: b", "Home: a", "End: c", $"{Key.PageUp}: a", $"{Key.PageDown}: c"], path);

        await scene.PressAsync(Key.Space);
        await scene.TypeAsync("a");
        await scene.PressAsync(Key.Space);
        Assert.Equal(["a: True", "b: False", "c: True"], Ticks(scene));

        await scene.PressAsync(Key.Space);
        Assert.Equal(["a: False", "b: False", "c: True"], Ticks(scene));
        Assert.Equal(0, scene.TimesChosen);
    }

    [WpfFact]
    public async Task Enter_runs_what_is_ticked()
    {
        using var scene = await OpenAsync([A, B, C], remembered: [C.Key]);
        await scene.PressAsync(Key.Home, Key.Space, Key.Enter);

        Assert.Equal(1, scene.TimesChosen);
        Assert.Equal([A.Key, C.Key], scene.Model.Choice!.ProjectKeys);
    }

    [WpfFact]
    public async Task With_nothing_ticked_there_is_nothing_to_run()
    {
        using var scene = await OpenAsync([A, B, C], remembered: [B.Key]);
        var run = scene.Find(AutomationIds.PickerRun);
        Assert.True(run.IsEnabled, "With a project ticked, it cannot be run.");

        await scene.PressAsync(Key.Space, Key.Enter);

        Assert.False(run.IsEnabled, "With no project ticked, there is something to run.");
        Assert.Equal((0, null), (scene.TimesChosen, scene.Model.Choice));
    }

    [WpfFact]
    public async Task One_button_runs_all_and_another_switches_the_mode_and_stays()
    {
        using var scene = await OpenAsync([A, B, C]);
        var mode = (Button)scene.Find(AutomationIds.PickerMode);
        Assert.Equal("Switch to projects in parallel (faster, uses more CPU and memory)", mode.Content);

        await scene.InvokeAsync(mode);
        Assert.Equal("Switch to one project at a time (lighter on CPU and memory)", mode.Content);
        Assert.Equal(0, scene.TimesChosen);

        await scene.InvokeAsync(scene.Find(AutomationIds.PickerRunAll));
        Assert.Equal(1, scene.TimesChosen);
        Assert.Equal([A.Key, B.Key, C.Key], scene.Model.Choice!.ProjectKeys);
        Assert.Equal(RunMode.Parallel, scene.Model.Choice.Mode);
    }

    [WpfFact]
    public async Task Esc_presses_the_button_that_closes_the_dialog()
    {
        using var scene = await OpenAsync([A, B, C], remembered: [B.Key]);
        var cancel = scene.All<Button>().Single(button => button.IsCancel);
        var clicks = 0;
        cancel.Click += (_, _) => clicks++;

        await scene.PressAsync(Key.Escape);

        Assert.Equal(("Cancel", 1), (cancel.Content, clicks));
        Assert.Equal((0, null), (scene.TimesChosen, scene.Model.Choice));
    }

    [WpfFact]
    public async Task Tab_goes_from_the_projects_to_the_buttons_and_back_to_the_same_project()
    {
        using var scene = await OpenAsync([A, B, C], remembered: [B.Key]);
        string[] stops = ["b", AutomationIds.PickerMode, AutomationIds.PickerRunAll, AutomationIds.PickerRun, "Cancel", "b"];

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
    public async Task Everything_has_its_id_its_type_and_its_name()
    {
        using var scene = await OpenAsync([A, B, C]);
        var peers = Scene.PeersIn(scene.View)
            .Where(peer => peer.GetAutomationId().StartsWith("CoverageTools.", StringComparison.Ordinal)
                || peer.GetAutomationControlType() is AutomationControlType.CheckBox or AutomationControlType.Button)
            .ToList();

        Assert.Equal(
        [
            $"{AutomationIds.PickerProjects}: Pane \"Tick the test projects to run coverage for\"",
            ": CheckBox \"a\"",
            ": CheckBox \"b\"",
            ": CheckBox \"c\"",
            $"{AutomationIds.PickerMode}: Button \"Switch to projects in parallel (faster, uses more CPU and memory)\"",
            $"{AutomationIds.PickerRunAll}: Button \"Run all 3 projects\"",
            $"{AutomationIds.PickerRun}: Button \"Run\"",
            ": Button \"Cancel\"",
        ], peers.Select(peer => $"{peer.GetAutomationId()}: {peer.GetAutomationControlType()} \"{peer.GetName()}\""));
        Assert.Equal("a \u00b7 Jest", peers[1].GetHelpText());
        Assert.NotNull(peers[1].GetPattern(PatternInterface.Toggle));
    }

    [WpfFact]
    public async Task However_many_projects_there_are_the_buttons_are_in_sight_and_so_is_the_one_with_the_focus()
    {
        using var scene = await OpenAsync(Enumerable.Range(0, 200).Select(i => WindowScene.NewProject("/w/one", $"project{i:D3}")).ToArray());
        await scene.PressAsync(Key.End);

        Assert.Equal("project199", scene.Focused);
        var list = scene.Find(AutomationIds.PickerProjects);
        AssertInSight((FrameworkElement)Keyboard.FocusedElement, list);
        Assert.All(scene.All<Button>().Where(button => button.Content is string), button => AssertInSight(button, scene.View));

        static void AssertInSight(FrameworkElement element, FrameworkElement place)
        {
            var top = element.TranslatePoint(default, place).Y;
            var bottom = top + element.ActualHeight;
            Assert.True(
                top >= -1 && bottom <= place.ActualHeight + 1, $"A {element.GetType().Name} is from {top} to {bottom} in a height of {place.ActualHeight}.");
        }
    }

    [Fact]
    public void Visual_Studio_finds_the_picker()
    {
        using var catalog = new TypeCatalog(typeof(ProjectPicker));
        using var container = new CompositionContainer(catalog);

        Assert.IsType<ProjectPicker>(container.GetExportedValue<IProjectPicker>());
    }

    private static IEnumerable<string> Ticks(Scene scene) =>
        scene.All<CheckBox>().Select(tick => $"{AutomationProperties.GetName(tick)}: {tick.IsChecked}");

    private static async Task<PickerScene> OpenAsync(IReadOnlyList<Project> projects, IReadOnlyCollection<string>? remembered = null)
    {
        var request = new ProjectPickerRequest(projects, [new("one", "/w/one"), new("two", "/w/two")], remembered ?? [], RunMode.Sequential);
        var model = new ProjectPickerModel(request, PathRules.Posix);
        var scene = new PickerScene(new ProjectPickerView(model, new StoppedClock()), model);
        scene.Window.Show();
        await scene.SettleAsync();
        return scene;
    }

    private sealed class PickerScene : Scene
    {
        public PickerScene(ProjectPickerView view, ProjectPickerModel model)
            : base(view, FakeTheme.Dark(), width: 560, height: 300)
        {
            (View, Model) = (view, model);
            view.Chosen += (_, _) => TimesChosen++;
            // As the dialog has them.
            view.Themed(Control.BackgroundProperty, ThemedDialogColors.WindowPanelBrushKey);
            view.Themed(Control.ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
        }

        public ProjectPickerView View { get; }

        public ProjectPickerModel Model { get; }

        /// <summary>How many times the dialog was told to close.</summary>
        public int TimesChosen { get; private set; }
    }
}
