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
        using (var slow = new SlowTest(Shop))
        {
            var output = Runs.Follow(() => App.ExecuteCommand(Ids.CommandSet, CommandIds.RunAll));
            var running = slow.WaitForStart(Runs, output);

            App.ExecuteCommand(Ids.CommandSet, CommandIds.Stop);

            // The ones that were waiting for their turn end too, without having started.
            output.WaitForEnd(Shop.Projects);
            Assert.Equal([Shop.Orders], output.Started);
            Assert.Equal(Shop.Projects.Select(project => $"{project}: cancelled"), output.Finished.OrderBy(end => end, StringComparer.Ordinal));
            Eventually.Equal([], () => App.Processes.Intersect(running).ToArray());
            Assert.Null(Window.Notice);
        }

        // The window goes on as if nothing had been asked for, and so do the runs.
        Assert.Equal(Expected.Total(), Window.Total);
        Window.Filter("cart");
        Eventually.Equal(Expected.Total("cart"), () => Window.Total);
        Window.Filter("");
        Runs.Run(() => App.ExecuteCommand(Ids.CommandSet, CommandIds.RunAll), [.. Shop.Projects]);
        Eventually.Equal(Expected.Total(), () => Window.Total);
    });

    [Fact]
    public void A_project_that_does_not_compile_is_told_of_in_the_window_and_in_no_dialog() => App.Check(() =>
    {
        EnsureCoverage();
        using var broken = new BrokenCode(Shop);
        var output = Runs.Follow(() => App.ExecuteCommand(Ids.CommandSet, CommandIds.RunAll));
        output.WaitForEnd(Shop.Projects);

        Assert.Equal([$"{Shop.Orders}: no-report", $"{Shop.Shipping}: ok", $"{Shop.Web}: ok"], output.Finished);
        Assert.Matches(@"(?m)^.*Broken\.cs\(1,\d+\): error CS\d+: ", output.Text);
        Eventually.Equal(BrokenCode.Notice, () => Window.Notice);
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
            (dte.Windows.Item(EnvDTE.Constants.vsWindowKindOutput).Visible, dte.ToolWindows.OutputWindow.ActivePane?.Name ?? "no pane")));

        Window.Open();
        Window.Dismiss();
        Eventually.True("the notice to go away", () => Window.Notice is null);
    });

    [Fact]
    public void What_was_written_and_not_saved_is_saved_before_a_run() => App.Check(() =>
    {
        // In a file of a project, and in one that only the solution has, whose tests run. The line that is there already gets longer: no other moves.
        (string Path, string Text)[] edits =
        [
            (Shop.PathOf($"tests/{Shop.Orders}/CartTests.cs"), "/* Written by hand. */ "),
            (Shop.PathOf("web/test/cart.test.js"), "console.log('Written by hand.'); "),
        ];
        var before = edits.Select(edit => File.ReadAllBytes(edit.Path)).ToArray();
        try
        {
            foreach (var (path, text) in edits)
            {
                App.OpenDocument(path);
                Editor.InsertAtTheTop(text);
            }

            Assert.Equal(edits.Select(edit => edit.Path), Editor.Unsaved.OrderBy(path => path, StringComparer.Ordinal));

            var output = Runs.Run(() => Pick(Shop.Web), Shop.Web);

            Assert.Matches(@"(?m)^Written by hand\.\r?$", output);
            Assert.Equal([], Editor.Unsaved);
            Assert.All(edits, edit => Assert.StartsWith(edit.Text, File.ReadAllText(edit.Path)));
        }
        finally
        {
            Editor.CloseAll();
            for (var i = 0; i < edits.Length; i++) File.WriteAllBytes(edits[i].Path, before[i]);
        }
    });

    [Fact]
    public void A_build_that_begins_during_a_run_is_told_of_in_the_window() => App.Check(() =>
    {
        using var slow = new SlowTest(Shop);
        var output = Runs.Follow(() => Pick(Shop.Orders));
        slow.WaitForStart(Runs, output);

        // Of a project that has nothing to do with the run, so both end well.
        Assert.Equal(0, App.Build("Shop.Shipping"));
        slow.LetGo();

        output.WaitForEnd([Shop.Orders]);
        Assert.Equal([$"{Shop.Orders}: ok"], output.Finished);
        const string Notice = "A build began during this run, and both can write to the same files. "
            + "If the run failed or its numbers look wrong, run coverage again.";
        Eventually.Equal(Notice, () => Window.Notice);
        App.Screenshot("window-build");
        Window.Dismiss();
    });
}
