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
        // Not just "CoverageTools", which is in the paths of the hive too.
        string[] ours = [Ids.PackageString, "CoverageTools.VisualStudio", "CoverageTools.Core"];

        App.WaitForPackage(new Guid(Ids.PackageString), TimeSpan.FromMinutes(3));

        Assert.DoesNotContain(
            App.ReadActivityLog().Errors.Select(error => error.ToString()),
            error => ours.Any(name => error.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0));
        Assert.Empty(App.Hive.ReadCompositionErrors("CoverageTools.VisualStudio"));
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
