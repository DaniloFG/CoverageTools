using System.IO;
using System.Windows.Automation;
using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class PickerTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    private const string MoneyTests = """
        import assert from 'node:assert';
        import { test } from 'node:test';
        import { parse } from '../src/money.js';

        test('reads an amount', () => {
          assert.strictEqual(parse('$ 12.50'), 12.5);
        });

        """;

    [Fact]
    public void Only_the_ticked_projects_run_and_the_coverage_of_the_others_stays() => App.Check(() =>
    {
        EnsureCoverage();
        var before = Window.ReadRows();
        var tests = Shop.PathOf("web/test/money.test.js");
        var picker = new ProjectPicker(App);
        File.WriteAllText(tests, MoneyTests);
        try
        {
            var expected = Expected.With(ShopReports.RunWeb(Shop.Directory));
            Assert.NotEqual(Expected.Caption, expected.Caption);

            Runs.Run(
                () =>
                {
                    ChooseInMenu("Run Coverage...");
                    Eventually.Equal(Shop.Projects, () => picker.Projects.Select(row => row.Project).ToArray());
                    foreach (var (project, isTicked) in picker.Projects)
                    {
                        if (isTicked != (project == Shop.Web)) picker.Tick(project);
                    }

                    Eventually.True("the button to run", () => picker.CanRun);
                    picker.Run();
                },
                Shop.Web);

            Eventually.Equal(expected.Total(), () => Window.Total);
            var after = Window.ReadRows();
            Assert.Equal(expected.Row("money.js", "web/src/money.js"), after.Single(row => row.Path == Shop.PathOf("web/src/money.js")).Text);
            Assert.Equal(before.Where(IsOfTheOthers), after.Where(IsOfTheOthers));

            // The next time it proposes the same.
            ChooseInMenu("Run Coverage...");
            Eventually.Equal([(Shop.Orders, false), (Shop.Shipping, false), (Shop.Web, true)], () => picker.Projects);
            picker.Tick(Shop.Orders);
            App.Screenshot("page-picker");
            picker.Cancel();
            Eventually.True("the dialog to close", () => AutomationElement.FromHandle(App.MainWindow).Current.IsEnabled);
            Assert.False(Runs.IsRunning);
            Assert.Equal(expected.Total(), Window.Total);
        }
        finally
        {
            foreach (var closed in App.CloseDialogs()) HarnessLog.Write($"closed {closed}");
            File.Delete(tests);
            Window.Clear();
        }

        bool IsOfTheOthers(CoverageRow row) => row.Path.StartsWith(Shop.PathOf("src"), StringComparison.Ordinal);
    });
}
