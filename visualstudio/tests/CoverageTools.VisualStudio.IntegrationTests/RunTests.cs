using System.IO;
using System.Windows.Automation;
using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class RunTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    [Fact]
    public void Stopping_ends_the_run_and_every_process_of_it_and_the_coverage_stays() => App.Check(() =>
    {
        EnsureCoverage();
        var before = App.Processes;
        CoverageRuns.RunOutput output;
        using (var slow = new SlowTest(Shop))
        {
            output = Runs.Follow(() => App.ExecuteCommand(Ids.CommandSet, CommandIds.RunAll));
            var test = slow.WaitForStart();
            Assert.Contains(test, ProcessesOfTheRun().Select(process => process.Id));

            App.ExecuteCommand(Ids.CommandSet, CommandIds.Stop);
            output.WaitForEnd([Shop.Orders]);
        }

        Assert.Equal([Shop.Orders], output.Started);
        Assert.Equal([$"{Shop.Orders}: cancelled"], output.Finished);
        Eventually.Equal([], ProcessesOfTheRun);
        Assert.Null(Window.Notice);

        // The window goes on as if nothing had been asked for, and so do the runs.
        Assert.Equal(Expected.Total(), Window.Total);
        Window.Filter("cart");
        Eventually.Equal(Expected.Total("cart"), () => Window.Total);
        Window.Filter("");
        Runs.Run(() => App.ExecuteCommand(Ids.CommandSet, CommandIds.RunAll), [.. Shop.Projects]);
        Eventually.Equal(Expected.Total(), () => Window.Total);

        // Visual Studio itself starts others meanwhile.
        IReadOnlyList<RunningProcess> ProcessesOfTheRun() => App.Processes
            .Where(process => before.All(other => other.Id != process.Id))
            .Where(process => new[] { Shop.Directory, "vstest", "testhost", "datacollector", "coverage-tools-" }
                .Any(sign => process.CommandLine.IndexOf(sign, StringComparison.OrdinalIgnoreCase) >= 0))
            .ToArray();
    });

    [Fact]
    public void A_project_that_does_not_compile_is_told_of_in_the_window_and_in_no_dialog() => App.Check(() =>
    {
        EnsureCoverage();
        var broken = Shop.PathOf($"tests/{Shop.Orders}/Broken.cs");
        File.WriteAllText(broken, "This is not C#.");
        try
        {
            var output = Runs.Follow(() => App.ExecuteCommand(Ids.CommandSet, CommandIds.RunAll));
            output.WaitForEnd(Shop.Projects);

            Assert.Equal([$"{Shop.Orders}: no-report", $"{Shop.Shipping}: ok", $"{Shop.Web}: ok"], output.Finished);
            Assert.Matches(@"(?m)^.*Broken\.cs\(1,\d+\): error CS\d+: ", output.Text);
            Eventually.Equal($"Coverage failed for 1 project(s): {Shop.Orders}. See the output for details.", () => Window.Notice);
            var reason = $"Coverage failed for {Shop.Orders} (no-report): No coverage report was produced. "
                + "Check that the test project builds and that its tests run with \"dotnet test\".";
            Eventually.True("the reason in the output", () => output.Text.Contains(reason));
            App.Screenshot("window-notice");
            Assert.True(AutomationElement.FromHandle(App.MainWindow).Current.IsEnabled);
            Assert.DoesNotContain(App.Windows(), window => window.Handle != App.MainWindow && window.IsLarge && window.Title.Length > 0);

            // What the run before it found is still there.
            Assert.Equal(Expected.Total(), Window.Total);

            Window.ShowOutput();
            Eventually.Equal((true, "Coverage Tools"), () => App.Dte(dte =>
                (dte.Windows.Item(EnvDTE.Constants.vsWindowKindOutput).Visible, dte.ToolWindows.OutputWindow.ActivePane.Name)));

            Window.Open();
            Window.Dismiss();
            Eventually.True("the notice to go away", () => Window.Notice is null);
        }
        finally
        {
            File.Delete(broken);
        }
    });
}
