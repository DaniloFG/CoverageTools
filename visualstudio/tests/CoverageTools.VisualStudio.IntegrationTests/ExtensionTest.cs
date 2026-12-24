using System.Drawing;
using System.Windows.Automation;
using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

/// <summary>What the tests of the extension have in common. They share one Visual Studio, and run in no particular order.</summary>
[Collection(ExtensionCollection.Name)]
public abstract class ExtensionTest(ExtensionFixture fixture)
{
    // The first use of a fixture that reopens Visual Studio: one for each test.
    protected VisualStudioApp App { get; } = fixture.App;

    protected Shop Shop => fixture.Shop;

    protected Expected Expected => fixture.Expected;

    protected CoverageWindow Window => new(App);

    protected CoverageRuns Runs => new(App);

    protected CodeEditor Editor => new(App);

    /// <summary>Has the coverage of every project in the window, with nothing filtered: from a run, unless it is there already.</summary>
    protected void EnsureCoverage()
    {
        Window.Open();
        if (Window.Caption != Expected.Caption)
        {
            Runs.Run(() => App.ExecuteCommand(Ids.CommandSet, CommandIds.RunAll), [.. Shop.Projects]);
        }

        Eventually.Equal(Expected.Caption, () => Window.Caption);
        Window.Filter("");
        Eventually.Equal(Expected.Total(), () => Window.Total);
    }

    /// <summary>Opens a file that has marks, with all the room there is: every line of it is in sight.</summary>
    /// <param name="file">From the folder of the solution.</param>
    protected void OpenMarked(string file)
    {
        EnsureCoverage();
        Window.Close();
        App.OpenDocument(Shop.PathOf(file));
        Eventually.Equal(Expected.Margin(file), () => Editor.MarginText);
    }

    /// <summary>The lines of a file that are marked, and how.</summary>
    /// <param name="file">From the folder of the solution.</param>
    /// <param name="moved">How many lines were inserted above them.</param>
    protected IReadOnlyList<(int Line, Mark Mark)> MarksOf(string file, int moved = 0) =>
        Expected.Marks(file).OrderBy(line => line.Key).Select(line => (line.Key + moved, line.Value.Mark)).ToArray();

    /// <summary>Photographs Visual Studio for the page of the extension, where the photo is some 800 pixels wide.</summary>
    /// <param name="name">The name of the file, without extension.</param>
    /// <param name="arrange">Puts in sight what the photo is of, once the window has its size.</param>
    /// <param name="height">That of the window.</param>
    protected void PhotographForPage(string name, Action arrange, int height = 800) => App.Screenshot(name, new Size(1280, height), arrange);

    /// <summary>Visual Studio has written of no error of the extension.</summary>
    protected void AssertNoErrors()
    {
        // Not just "CoverageTools", which is in the paths of the hive too.
        string[] ours = [Ids.PackageString, "CoverageTools.VisualStudio", "CoverageTools.Core", "[Coverage Tools]"];
        Assert.DoesNotContain(
            App.ReadActivityLog().Errors.Select(error => error.ToString()),
            error => ours.Any(name => error.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0));
    }

    /// <summary>Opens Extensions > Coverage Tools.</summary>
    protected void OpenMenu()
    {
        App.FindElement(ControlType.MenuItem, "Extensions").Click();
        App.FindElement(ControlType.MenuItem, "Coverage Tools").Click();
    }

    /// <summary>Chooses a command in that menu.</summary>
    protected void ChooseInMenu(string command)
    {
        OpenMenu();
        App.FindElement(ControlType.MenuItem, command).Click();
    }

    /// <summary>Runs one project, by its tick in the dialog.</summary>
    protected void Pick(string project)
    {
        var picker = new ProjectPicker(App);
        ChooseInMenu("Run Coverage...");
        Eventually.Equal(Shop.Projects, () => picker.Projects.Select(row => row.Project).ToArray());
        foreach (var (name, isTicked) in picker.Projects)
        {
            if (isTicked != (name == project)) picker.Tick(name);
        }

        Eventually.True("the button to run", () => picker.CanRun);
        picker.Run();
    }

    /// <summary>The rows with these paths, each called what its path ends with.</summary>
    /// <param name="filter">What is in the filter box.</param>
    /// <param name="paths">From the folder of the solution.</param>
    protected IReadOnlyList<CoverageRow> Rows(string filter, params string[] paths) =>
        paths.Select(path => Row(path.Substring(path.LastIndexOf('/') + 1), path, filter)).ToArray();

    protected CoverageRow Row(string name, string path, string filter = "") => new(Shop.PathOf(path), Expected.Row(name, path, filter));
}
