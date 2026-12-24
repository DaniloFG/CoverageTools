using System.IO;
using System.Windows.Automation;
using System.Windows.Forms;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.Probe.Tests;

[Collection(ProbeCollection.Name)]
public sealed class ProbeTests(ProbeFixture fixture)
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
    private readonly VisualStudioApp app = fixture.App;

    [Fact]
    public void ThePackageLoadsByItself() => app.Check(() =>
    {
        app.WaitForPackage(new Guid(ProbeIds.PackageString), TimeSpan.FromMinutes(3));

        var output = app.WaitForOutput(ProbeIds.OutputPaneName, "Folder: ", Limit);

        Assert.Contains("Package loaded, in the background: True.", output);

        // The location of the assembly of an extension comes in lower case.
        Assert.Contains($"Folder: {fixture.ExtensionDirectory}", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(app.ReadActivityLog().Errors, error => error.ToString().Contains(ProbeIds.ExtensionId));
    });

    [Fact]
    public void AMenuCommandWritesToTheOutputPane() => app.Check(() =>
    {
        app.ExecuteCommand("CoverageToolsProbe.Write");
        app.ExecuteCommand(ProbeIds.CommandSet, ProbeIds.WriteCommand);

        app.WaitForOutput(ProbeIds.OutputPaneName, $"Command from the menu.{Environment.NewLine}Command from the menu.", Limit);
    });

    [Fact]
    public void TheMenuIsUnderExtensions() => app.Check(() =>
    {
        app.FindElement(ControlType.MenuItem, "Extensions").Click();
        app.FindElement(ControlType.MenuItem, "Coverage Tools Probe").Click();
        app.FindElement(ControlType.MenuItem, "Write to Output");
        AssertReadable(app.Screenshot("menu"));

        app.FindElement(ControlType.MenuItem, "Write to Output").Click();
        app.WaitForOutput(ProbeIds.OutputPaneName, "Command from the menu.", Limit);
    });

    [Fact]
    public void TheWindowOpensAndAnswersAClick() => app.Check(() =>
    {
        ShowWindow();

        Assert.Equal("Total 87.5 %", app.FindElement(ProbeIds.MessageElement).Text());
        Assert.NotNull(app.FindElement(ProbeIds.TreeElement).Find(ControlType.TreeItem, "Calculator.cs, 100 %"));
        app.FindElement(ProbeIds.ButtonElement).Click();

        WaitForText(ProbeIds.CountElement, "Clicked 1 times");
        AssertReadable(app.Screenshot("window"));
    });

    [Fact]
    public void TheWindowTakesTheMouseAndTheKeyboard() => app.Check(() =>
    {
        ShowWindow();
        var file = app.FindElement(ControlType.TreeItem, "Calculator.cs, 100 %");

        file.DoubleClick();
        WaitForText(ProbeIds.LastElement, "Double click: Calculator.cs, 100 %");

        file.Press(Keys.Down, Keys.Enter);
        WaitForText(ProbeIds.LastElement, "Enter: Unused.cs, 0 %");

        app.FindElement(ProbeIds.FilterElement).SetText("calc");
        WaitForText(ProbeIds.LastElement, "Filter: calc");
    });

    [Fact]
    public void ACommandRunsOnWhatIsSelectedInSolutionExplorer() => app.Check(() =>
    {
        RunOn("Sample.sln");
        RunOn(@"Sample\Sample.csproj", "Sample");
        RunOn(@"Sample\Shapes\", "Sample", "Shapes");
        RunOn(@"Sample\Calculator.cs", "Sample", "Calculator.cs");

        app.SelectInSolutionExplorer("Sample", "Dependencies");
        Assert.False(app.IsCommandAvailable(ProbeIds.CommandSet, ProbeIds.ItemCommand));
        HarnessLog.Write(app.WaitForOutput(ProbeIds.OutputPaneName, "Nothing on the disk is selected: ", Limit));

        void RunOn(string path, params string[] names)
        {
            app.SelectInSolutionExplorer(names);
            Assert.True(app.IsCommandAvailable(ProbeIds.CommandSet, ProbeIds.ItemCommand), $"There is no command on {path}.");

            app.ExecuteCommand(ProbeIds.CommandSet, ProbeIds.ItemCommand);

            app.WaitForOutput(ProbeIds.OutputPaneName, $@"Command on the item {fixture.SolutionDirectory}\{path}{Environment.NewLine}", Limit);
        }
    });

    [Fact]
    public void TheCommandIsInTheContextMenuOfAFile() => app.Check(() =>
    {
        app.SelectInSolutionExplorer("Sample", "Shapes", "Square.cs");
        app.FindElement(ControlType.TreeItem, "Square.cs").RightClick();
        app.FindElement(ControlType.MenuItem, ProbeIds.ItemCommandText);
        AssertReadable(app.Screenshot("context-menu"));

        app.FindElement(ControlType.MenuItem, ProbeIds.ItemCommandText).Click();

        app.WaitForOutput(ProbeIds.OutputPaneName, $@"Command on the item {fixture.SolutionDirectory}\Sample\Shapes\Square.cs{Environment.NewLine}", Limit);
    });

    [Fact]
    public void TheMarginIsBesideTheLinesOfAFile() => app.Check(() =>
    {
        var file = Path.Combine(fixture.SolutionDirectory, "Sample", "Calculator.cs");
        app.OpenDocument(file, line: 5);

        var margin = app.FindElement(ProbeIds.MarginElement);

        Assert.StartsWith("Marks on ", margin.Text());
        Assert.InRange(margin.Current.BoundingRectangle.Height, 200, 2000);
        AssertReadable(app.Screenshot("editor"));
    });

    [Theory]
    [InlineData(@"tools\deep\marker.txt")]
    [InlineData(@"c8\package.json")]
    [InlineData(@"c8\lib\index.js")]
    [InlineData(@"c8\bin\c8.js")]
    public void LooseContentIsInstalled(string path) => Assert.True(File.Exists(Path.Combine(fixture.ExtensionDirectory, path)));

    private void ShowWindow()
    {
        app.ExecuteCommand(ProbeIds.CommandSet, ProbeIds.ShowWindowCommand);
        app.WaitForOutput(ProbeIds.OutputPaneName, "Window shown.", Limit);
    }

    private void WaitForText(string automationId, string text)
    {
        var last = "";
        Wait.Until($"\"{text}\" in {automationId}", () => (last = app.FindElement(automationId).Text()) == text, Limit, () => $"It says \"{last}\".");
    }

    private static void AssertReadable(Photo photo)
    {
        Assert.InRange(photo.Size.Width, 1600, 1920);
        Assert.InRange(photo.Colors, 30, int.MaxValue);
    }
}
