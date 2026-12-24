using System.Windows.Automation;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class ExtensionTests(ExtensionFixture fixture)
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
    private readonly VisualStudioApp app = fixture.App;

    [Fact]
    public void The_package_loads_by_itself_and_without_an_error() => app.Check(() =>
    {
        // Not just "CoverageTools", which is in the paths of the hive and of the solution too.
        string[] ours = [Ids.PackageString, "CoverageTools.VisualStudio", "CoverageTools.Core"];

        app.WaitForPackage(new Guid(Ids.PackageString), TimeSpan.FromMinutes(3));

        Assert.DoesNotContain(
            app.ReadActivityLog().Errors.Select(error => error.ToString()),
            error => ours.Any(name => error.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0));
        Assert.Empty(app.Hive.ReadCompositionErrors("CoverageTools.VisualStudio"));
    });

    [Fact]
    public void The_menu_has_the_commands() => app.Check(() =>
    {
        app.FindElement(ControlType.MenuItem, "Extensions").Click();
        app.FindElement(ControlType.MenuItem, "Coverage Tools").Click();

        string[] commands =
        [
            "Run All Coverage", "Run Coverage...", "Stop Coverage", "Clear Coverage", "Coverage Window", "Show Coverage in the Editor",
            "Go to Next Uncovered Line", "Go to Previous Uncovered Line",
        ];
        foreach (var command in commands) app.FindElement(ControlType.MenuItem, command);
        AssertReadable(app.Screenshot("menu"));

        app.FindElement(ControlType.MenuItem, "Coverage Window").Click();
        app.FindElement(AutomationIds.EmptyText);
    });

    [Fact]
    public void The_window_says_that_there_is_no_coverage_yet() => app.Check(() =>
    {
        const string Expected = "There is no coverage to show yet.";
        var last = "";

        app.ExecuteCommand(Ids.CommandSet, CommandIds.ShowWindow);

        // Until the test projects are found it says that it is looking for them.
        Wait.Until($"\"{Expected}\"", () => (last = app.FindElement(AutomationIds.EmptyText).Text()) == Expected, Limit, () => $"It says \"{last}\".");
        AssertReadable(app.Screenshot("window"));
        Assert.Null(AutomationElement.FromHandle(app.MainWindow).Find(AutomationIds.Notice)?.Text());
    });

    private static void AssertReadable(Photo photo)
    {
        Assert.InRange(photo.Size.Width, 1600, 1920);
        Assert.InRange(photo.Colors, 30, int.MaxValue);
    }
}
