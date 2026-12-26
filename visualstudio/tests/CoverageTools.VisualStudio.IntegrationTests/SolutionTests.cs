using System.IO;
using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class SolutionTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    [Fact]
    public void The_report_of_a_run_in_a_terminal_appears_by_itself() => App.Check(() =>
    {
        Window.Clear();
        string? results = null;
        try
        {
            var expected = new Expected(Shop, ShopReports.RunOrders(Shop.Directory, out results));

            Eventually.Equal(expected.Caption, () => Window.Caption);
            Eventually.Equal(expected.Total(), () => Window.Total);
            Assert.False(Runs.IsRunning);
            Assert.Null(Window.Notice);
        }
        finally
        {
            if (Directory.Exists(results)) Directory.Delete(results!, recursive: true);
            Window.Clear();
        }
    });

    [Fact]
    public void A_solution_that_is_closed_takes_its_coverage_along_and_keeps_what_was_picked() => App.Check(() =>
    {
        var picker = new ProjectPicker(App);
        EnsureCoverage();
        Runs.Run(() => Pick(Shop.Web), Shop.Web);
        try
        {
            App.CloseSolution();

            Eventually.Equal("Open a solution or a folder to see its coverage.", () => Window.EmptyText);
            Assert.Equal("Coverage", Window.Caption);
            Eventually.True("the command that runs all to be off", () => !App.IsCommandAvailable(Ids.CommandSet, CommandIds.RunAll));
        }
        finally
        {
            App.OpenSolution(Shop.PathOf("Shop.sln"));
        }

        Eventually.Equal(CoverageWindow.NoCoverage, () => Window.EmptyText);
        ChooseInMenu("Run Coverage...");
        Eventually.Equal([(Shop.Orders, false), (Shop.Shipping, false), (Shop.Web, true)], () => picker.Projects);
        picker.Cancel();
        EnsureCoverage();
    });
}
