using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.VisualStudio.Tests.ToolWindow;

/// <summary>What a screen reader, and the tests that drive a real Visual Studio, find in the window.</summary>
[Collection(WindowCollection.Name)]
public class CoverageAutomationTests
{
    [WpfFact]
    public async Task Everything_has_its_id_its_type_and_its_name()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        scene.Service.Notices = [new Notice(NoticeSeverity.Error, "The coverage run failed.", ShowOutput: true)];
        await scene.RaiseAsync(StateParts.Notices);

        Assert.Equal(
        [
            $"{AutomationIds.Notice}: Group \"The coverage run failed.\"",
            $"{AutomationIds.ShowOutput}: Button \"Show Output\"",
            $"{AutomationIds.Dismiss}: Button \"Dismiss\"",
            $"{AutomationIds.Total}: Text \"Total: 44.00%, 11/25 lines, 1/2 branches\"",
            $"{AutomationIds.Filter}: Edit \"Filter files by path\"",
            ": Button \"Name\"",
            ": Button \"Coverage\"",
            $"{AutomationIds.Rows}: List \"Coverage of folders and files\"",
        ], IdsAndButtonsIn(scene));
    }

    [WpfFact]
    public async Task Without_coverage_there_is_only_a_text_and_its_button()
    {
        using var scene = await WindowScene.OpenAsync([]);

        Assert.Equal(
            [$"{AutomationIds.EmptyText}: Text \"There is no coverage to show yet.\"", ": Button \"Run All Coverage\""], IdsAndButtonsIn(scene));
    }

    [WpfFact]
    public async Task A_row_is_read_with_its_numbers()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);

        Assert.Equal(
        [
            "src: 50.00%, 8/16 lines, 1/2 branches", "deep: 14.29%, 1/7 lines", "c.cs: 25.00%, 1/4 lines", "d.cs: 0.00%, 0/3 lines",
            "a.cs: 71.43%, 5/7 lines, 1/2 branches", "b.cs: 100.00%, 2/2 lines", "test: 75.00%, 3/4 lines", "e.cs: 75.00%, 3/4 lines",
            "z.cs: 0.00%, 0/5 lines",
        ], RowsIn(scene).Select(row => row.GetName()));
        Assert.Equal("/w/src/deep/c.cs", RowsIn(scene)[2].GetHelpText());
    }

    /// <summary>The mouse of a test goes to the first text in a row: anywhere else it could be on the arrow.</summary>
    [WpfFact]
    public async Task The_first_text_in_a_row_is_its_name()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);

        Assert.All(scene.ElementsInSight, element =>
        {
            var text = Scene.PeersIn(element).First(peer => peer.GetAutomationControlType() == AutomationControlType.Text);
            Assert.Equal(element.Node!.Name, text.GetName());
        });
    }

    [WpfFact]
    public async Task Folders_open_and_close_and_files_do_not()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        Assert.Equal(
            ["src Expanded", "deep Expanded", "c.cs", "d.cs", "a.cs", "b.cs", "test Expanded", "e.cs", "z.cs"], RowsIn(scene).Select(StateOf));

        FolderOf(RowsIn(scene)[0])!.Collapse();
        await scene.SettleAsync();
        Assert.Equal(["src Collapsed", "test Expanded", "e.cs", "z.cs"], RowsIn(scene).Select(StateOf));

        // It is closed already.
        FolderOf(RowsIn(scene)[0])!.Collapse();
        await scene.SettleAsync();
        Assert.Equal(4, scene.RowsInSight.Count);

        FolderOf(RowsIn(scene)[0])!.Expand();
        await scene.SettleAsync();
        Assert.Equal(9, scene.RowsInSight.Count);

        static string StateOf(AutomationPeer row) => $"{NameOf(row)} {FolderOf(row)?.ExpandCollapseState}".TrimEnd();
        static string NameOf(AutomationPeer row) => row.GetName().Split(':')[0];
        static IExpandCollapseProvider? FolderOf(AutomationPeer row) => (IExpandCollapseProvider?)row.GetPattern(PatternInterface.ExpandCollapse);
    }

    [WpfFact]
    public async Task A_row_can_be_selected()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);

        ((ISelectionItemProvider)RowsIn(scene)[4].GetPattern(PatternInterface.SelectionItem)).Select();
        await scene.SettleAsync();

        Assert.Equal(4, scene.List.SelectedIndex);
    }

    [WpfFact]
    public async Task The_filter_takes_a_text_at_once()
    {
        using var scene = await WindowScene.OpenAsync(WindowScene.Few);
        var filter = Scene.PeersIn(scene.Control).Single(peer => peer.GetAutomationId() == AutomationIds.Filter);

        ((IValueProvider)filter.GetPattern(PatternInterface.Value)).SetValue("c.cs");
        await scene.SettleAsync();

        Assert.Equal(["src/deep", "c.cs"], scene.RowsInSight);
    }

    private static List<AutomationPeer> RowsIn(WindowScene scene) =>
        Scene.PeersIn(scene.List).Where(peer => peer.GetAutomationControlType() == AutomationControlType.ListItem).ToList();

    private static IEnumerable<string> IdsAndButtonsIn(WindowScene scene) => Scene.PeersIn(scene.Control)
        .Where(peer => peer.GetAutomationId().StartsWith("CoverageTools.", StringComparison.Ordinal)
            || peer.GetAutomationControlType() == AutomationControlType.Button)
        .Select(peer => $"{peer.GetAutomationId()}: {peer.GetAutomationControlType()} \"{peer.GetName()}\"");
}
