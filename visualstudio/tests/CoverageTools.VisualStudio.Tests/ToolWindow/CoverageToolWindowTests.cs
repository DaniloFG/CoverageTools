using System.ComponentModel.Design;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CoverageTools.Core;
using CoverageTools.Core.Tests.Logic.ToolWindow;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Services;
using CoverageTools.VisualStudio.Tests.Support;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.OLE.Interop;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.Tests.ToolWindow;

/// <summary>What Visual Studio has to do with: the pane around the content.</summary>
[Collection(VisualStudioCollection.Name)]
public class CoverageToolWindowTests
{
    private const int Escape = 0x1B;

    private readonly FakeCoverageToolsService _service = new() { Folders = [new NamedFolder("w", @"C:\w")] };

    public CoverageToolWindowTests(GlobalServiceProvider services) => services.Reset();

    [Fact]
    public async Task The_title_follows_the_total_until_the_window_is_closed()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var pane = new CoverageToolWindow(_service);
        Assert.Equal("Coverage", pane.Caption);
        Assert.Equal(new CommandID(Ids.CommandSet, CommandIds.WindowToolbar), pane.ToolBar);

        await CoverAsync(pane, covered: 5);
        Assert.Equal("Coverage - 71.43%", pane.Caption);

        pane.Dispose();
        await CoverAsync(pane, covered: 7);
        Assert.Equal("Coverage - 71.43%", pane.Caption);
    }

    [Fact]
    public async Task Esc_clears_the_filter_the_user_is_in_and_is_otherwise_left_to_Visual_Studio()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        using var pane = new CoverageToolWindow(_service);
        await CoverAsync(pane, covered: 5);
        using var scene = new PaneScene(pane);
        await scene.SettleAsync();
        var filter = (TextBox)scene.Find(AutomationIds.Filter);

        filter.Text = "a";
        Assert.False(IsTaken(Escape), "It is taken from a user who is not in the filter.");
        Assert.Equal("a", filter.Text);

        await scene.FocusAsync(AutomationIds.Filter);
        Assert.False(IsTaken('A'), "A letter is taken.");
        Assert.True(IsTaken(Escape), "It is left to Visual Studio, which goes to the editor.");
        Assert.Equal("", filter.Text);
        Assert.False(IsTaken(Escape), "With nothing to clear, it does not go to the editor.");

        bool IsTaken(int key)
        {
            const uint keyDown = 0x100;
            MSG[] message = [new MSG { message = keyDown, wParam = (IntPtr)key }];
            return ErrorHandler.Succeeded(((IVsUIElementPane)pane).TranslateUIElementAccelerator(message));
        }
    }

    private Task CoverAsync(CoverageToolWindow pane, int covered)
    {
        _service.Coverage = new CoverageSnapshot(_service.Coverage.Version + 1, [Sample.File(@"C:\w\a.cs", covered, 7)], [], PathRules.Current);
        _service.Raise(StateParts.Coverage);
        return pane.ViewModel.UpToDate;
    }

    /// <summary>The content of the pane in a window, as Visual Studio has it.</summary>
    private sealed class PaneScene : Scene
    {
        public PaneScene(CoverageToolWindow pane)
            : base((FrameworkElement)pane.Content, new FakeTheme(Colors.White, Colors.Black), width: 400, height: 300) => Window.Show();
    }
}
