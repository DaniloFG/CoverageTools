using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class RunAllTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    [Fact]
    public void The_menu_runs_every_project_and_the_window_has_what_their_reports_say_of_each_file() => App.Check(() =>
    {
        string[] rows =
        [
            "src",
            "src/Shop.Orders",
            "src/Shop.Orders/Cart.cs",
            "src/Shop.Orders/CartLine.cs",
            "src/Shop.Orders/Customer.cs",
            "src/Shop.Orders/Discounts.cs",
            "src/Shop.Orders/Invoice.cs",
            "src/Shop.Shipping",
            "src/Shop.Shipping/ShippingRates.cs",
            "src/Shop.Shipping/Tracking.cs",
            "web",
            "web/src",
            "web/src/cart.js",
            "web/src/money.js",
            "web/test",
            "web/test/cart.test.js",
        ];

        // No file of the reports is left out: all of them are two folders deep.
        Assert.Equal(Expected.Files.OrderBy(file => file, StringComparer.Ordinal), rows.Where(row => row.Split('/').Length == 3));
        Window.Clear();
        Assert.Equal("Coverage", Window.Caption);

        var output = Runs.Run(() => ChooseInMenu("Run All Coverage"), [.. Shop.Projects]);

        Eventually.Equal(Expected.Total(), () => Window.Total);
        Eventually.Equal(Rows("", rows), Window.ReadRows);
        Eventually.Equal(Expected.Caption, () => Window.Caption);
        Assert.Null(Window.Notice);

        // The command of each tool, and what it wrote.
        HarnessLog.Write($"the output:{Environment.NewLine}{output}");
        Assert.Matches(@"(?m)^> dotnet test .*Shop\.Orders\.Tests\.csproj .*XPlat Code Coverage", output);
        Assert.Matches(@"(?m)^Passed! .*Failed: +0, Passed: +6, .*Shop\.Orders\.Tests\.dll", output);
        Assert.Matches(@"(?m)^> dotnet run --project .*Shop\.Shipping\.Tests\.csproj .*--coverage", output);
        Assert.Matches(@"(?m)^Test run summary: Passed! .*Shop\.Shipping\.Tests\.dll", output);
        Assert.Matches(@"(?m)^> node --test --experimental-test-coverage", output);
        Assert.Matches(@"(?m)^.* pass 2\r?$", output);

        PhotographForPage("page-window", () =>
        {
            Window.SetHeight(380);
            App.OpenDocument(Shop.PathOf("src/Shop.Orders/Discounts.cs"), line: 14);
            Eventually.Equal(Expected.Margin("src/Shop.Orders/Discounts.cs"), () => Editor.MarginText);
        });
    });
}
