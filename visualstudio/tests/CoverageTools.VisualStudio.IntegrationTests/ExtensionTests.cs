using System.Globalization;
using System.IO;
using System.Windows.Automation;
using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class ExtensionTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    [Fact]
    public void The_package_loads_by_itself_and_without_an_error() => App.Check(() =>
    {
        App.WaitForPackage(new Guid(Ids.PackageString), TimeSpan.FromMinutes(3));

        AssertNoErrors();
        Assert.Empty(App.Hive.ReadCompositionErrors("CoverageTools.VisualStudio"));
    });

    [Fact]
    public void It_is_small_and_its_loading_hardly_takes_the_UI_thread() => App.Check(() =>
    {
        const string Loaded = "Loaded, with ";
        App.WaitForPackage(new Guid(Ids.PackageString), TimeSpan.FromMinutes(3));
        var entry = Assert.Single(App.ReadActivityLog().Entries, entry => entry.Source == "Coverage Tools" && entry.Description.StartsWith(Loaded));
        var time = entry.Description.Substring(Loaded.Length);
        var milliseconds = double.Parse(time.Split(' ')[0], CultureInfo.InvariantCulture);
        var megabytes = new FileInfo(HarnessSettings.VsixPath).Length / 1024.0 / 1024;
        HarnessLog.Write(FormattableString.Invariant($"measured: to load, {time} A .vsix of {megabytes:0.00} MB"));

        // It has 50 ms. The workflow finds this line by its words, and puts it on the page of the run.
        if (milliseconds > 50) HarnessLog.Write($"******** LOADING IS OVER ITS BUDGET OF 50 ms: {time}");

        // A person begins to notice at 100 ms. Twice that, as this machine may be slow, and busy with something else: more than that is not its doing.
        Assert.InRange(milliseconds, 0, 200);
        Assert.InRange(megabytes, 0, 5);
    });

    [Fact]
    public void The_menu_has_the_commands() => App.Check(() =>
    {
        EnsureCoverage();
        App.OpenDocument(Shop.PathOf("src/Shop.Orders/Discounts.cs"));
        Window.Close();
        OpenMenu();

        string[] commands =
        [
            "Run All Coverage", "Run Coverage...", "Stop Coverage", "Clear Coverage", "Coverage Window", "Show Coverage in the Editor",
            "Go to Next Uncovered Line", "Go to Previous Uncovered Line",
        ];
        foreach (var command in commands) App.FindElement(ControlType.MenuItem, command);
        AssertReadable(App.Screenshot("page-menu"));

        App.FindElement(ControlType.MenuItem, "Coverage Window").Click();
        Eventually.Equal(Expected.Total(), () => Window.Total);
    });

    [Fact]
    public void The_window_says_that_there_is_no_coverage_yet() => App.Check(() =>
    {
        Window.Clear();

        AssertReadable(App.Screenshot("window-empty"));
        Assert.Null(Window.Notice);
    });

    private static void AssertReadable(Photo photo)
    {
        Assert.InRange(photo.Size.Width, 1600, 1920);
        Assert.InRange(photo.Colors, 30, int.MaxValue);
    }
}
