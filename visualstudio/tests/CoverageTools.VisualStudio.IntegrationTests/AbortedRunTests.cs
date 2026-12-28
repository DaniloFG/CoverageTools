using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

/// <summary>
/// What has to be seen before anything opens the Coverage window: Visual Studio makes it once, and keeps what came of that until it ends. Classes run in
/// the order of their names, so as a rule this one finds Visual Studio as it opened.
/// </summary>
[Collection(ExtensionCollection.Name)]
public sealed class AbortedRunTests(ExtensionFixture fixture) : ExtensionTest(WithoutWindow(fixture))
{
    [Fact]
    public void One_that_is_stopped_after_a_failure_shows_the_window_which_opens_again_once_closed() => App.Check(() =>
    {
        App.WaitForPackage(new Guid(Ids.PackageString), TimeSpan.FromMinutes(3));
        using var broken = new BrokenCode(Shop);
        using var slow = new SlowTest(Shop, Shop.Shipping);
        var output = Runs.Follow(() => App.ExecuteCommand(Ids.CommandSet, CommandIds.RunAll));
        slow.WaitForStart(Runs, output);

        App.ExecuteCommand(Ids.CommandSet, CommandIds.Stop);

        output.WaitForEnd(Shop.Projects);
        Assert.Equal(
            [$"{Shop.Orders}: no-report", $"{Shop.Shipping}: cancelled", $"{Shop.Web}: cancelled"],
            output.Finished.OrderBy(end => end, StringComparer.Ordinal));
        Eventually.Equal(BrokenCode.Notice, () => Window.Notice);

        Window.Close();
        ChooseInMenu("Coverage Window");
        Eventually.Equal(BrokenCode.Notice, () => Window.Notice);
        Assert.Equal(CoverageWindow.NoCoverage, Window.EmptyText);
        Window.Dismiss();
    });

    private static ExtensionFixture WithoutWindow(ExtensionFixture fixture)
    {
        var window = new CoverageWindow(fixture.App);
        if (window.WasMade)
        {
            // One that is in sight when Visual Studio ends is made again as soon as it opens.
            HarnessLog.Write("Visual Studio has made the Coverage window already: it is opened again");
            window.Close();
            fixture.App.Quit(TimeSpan.FromMinutes(1));
        }

        return fixture;
    }
}
