using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class OptionsTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    private const string Discounts = "src/Shop.Orders/Discounts.cs";

    [Fact]
    public void The_page_opens_in_the_options_of_Visual_Studio() => App.Check(() =>
    {
        EnsureCoverage();
        App.OpenDocument(Shop.PathOf(Discounts));
        Eventually.Equal(Expected.Margin(Discounts), () => Editor.MarginText);
        var page = new OptionsPage(App);
        Tell("before");
        foreach (var name in new[] { "once", "twice" })
        {
            try
            {
                page.Open();
                Thread.Sleep(TimeSpan.FromSeconds(8));
                page.Describe($"explore-{name}-open");
                page.Toggle("Show Background");
                Photo.OfScreen($"explore-{name}-toggled");
                if (App.Windows().Any(window => window.Title == "Options"))
                {
                    App.FindElement(System.Windows.Automation.ControlType.Button, "OK").Click();
                }
                else
                {
                    Tell("with the page open");
                    App.OpenDocument(Shop.PathOf(Discounts));
                }

                Thread.Sleep(TimeSpan.FromSeconds(3));
                Tell("after");
                Photo.OfScreen($"explore-{name}-closed");
            }
            catch (Exception error)
            {
                HarnessLog.Write($"explored until {error}");
                page.Describe($"explore-{name}-failed");
                foreach (var closed in App.CloseDialogs())
                {
                    HarnessLog.Write($"closed {closed}");
                }
            }
        }

        App.Dte(dte =>
        {
            foreach (var window in dte.Windows.Cast<EnvDTE.Window>().Where(window => window.Caption == "Options").ToArray())
            {
                HarnessLog.Write($"closing the window {window.Caption} of kind {window.Kind}");
                window.Close();
            }
        });

        void Tell(string when)
        {
            try
            {
                App.OpenDocument(Shop.PathOf(Discounts));
                var lines = Editor.FindLines();
                var colors = new[] { 8, 9, 10, 13, 14, 31 }.Where(lines.ContainsKey).Select(line => $"{line}: {Editor.ReadBackground(lines[line])}");
                HarnessLog.Write($"{when}: {string.Join(", ", colors)}");
            }
            catch (Exception error)
            {
                HarnessLog.Write($"{when}: {error.Message}");
            }
        }
    });
}
