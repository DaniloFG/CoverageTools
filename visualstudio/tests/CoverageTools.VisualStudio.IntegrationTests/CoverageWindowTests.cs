using System.Windows.Forms;
using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class CoverageWindowTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    [Fact]
    public void The_filter_leaves_the_files_with_that_path_and_the_total_is_theirs() => App.Check(() =>
    {
        EnsureCoverage();
        var all = Window.ReadRows();

        Window.Filter("cart");

        Eventually.Equal(
            [
                Row("src/Shop.Orders", "src/Shop.Orders", "cart"),
                .. Rows(
                    "cart",
                    "src/Shop.Orders/Cart.cs",
                    "src/Shop.Orders/CartLine.cs",
                    "web",
                    "web/src",
                    "web/src/cart.js",
                    "web/test",
                    "web/test/cart.test.js"),
            ],
            Window.ReadRows);
        Assert.Equal(Expected.Total("cart"), Window.Total);
        Assert.Equal(Expected.Caption, Window.Caption);

        Window.PressInFilter(Keys.Escape);
        Eventually.Equal(all, Window.ReadRows);
        Assert.Equal(Expected.Total(), Window.Total);

        Window.Filter("nothing is called this");
        Eventually.Equal("No files match the filter.", () => Window.EmptyText);
        Window.Click("Clear Filter");
        Eventually.Equal(all, Window.ReadRows);
    });

    [Fact]
    public void The_headings_sort_the_files_of_each_folder() => App.Check(() =>
    {
        EnsureCoverage();
        var byName = Window.ReadRows();
        Assert.Equal("sorted ascending", Window.OrderOf("Name"));
        try
        {
            AssertSortsByCoverage();
        }
        finally
        {
            if (Window.OrderOf("Name") != "sorted ascending")
            {
                Window.SortBy("Name");
            }
        }

        Eventually.Equal(byName, Window.ReadRows);
        Assert.Equal(("sorted ascending", ""), (Window.OrderOf("Name"), Window.OrderOf("Coverage")));
    });

    private void AssertSortsByCoverage()
    {
        Window.SortBy("Coverage");
        Eventually.Equal(
            Rows(
                "",
                "web",
                "web/src",
                "web/src/money.js",
                "web/src/cart.js",
                "web/test",
                "web/test/cart.test.js",
                "src",
                "src/Shop.Shipping",
                "src/Shop.Shipping/Tracking.cs",
                "src/Shop.Shipping/ShippingRates.cs",
                "src/Shop.Orders",
                "src/Shop.Orders/Discounts.cs",
                "src/Shop.Orders/Invoice.cs",
                "src/Shop.Orders/Cart.cs",
                "src/Shop.Orders/CartLine.cs",
                "src/Shop.Orders/Customer.cs"),
            Window.ReadRows);
        Assert.Equal(("", "sorted ascending"), (Window.OrderOf("Name"), Window.OrderOf("Coverage")));

        Window.SortBy("Coverage");

        // Those with the same coverage stay by name.
        Eventually.Equal(
            Rows(
                "",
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
                "web/test",
                "web/test/cart.test.js",
                "web/src",
                "web/src/cart.js",
                "web/src/money.js"),
            Window.ReadRows);
        Assert.Equal("sorted descending", Window.OrderOf("Coverage"));
    }

    [Fact]
    public void The_keyboard_goes_through_the_rows_and_Enter_opens_a_file_at_its_first_uncovered_line() => App.Check(() =>
    {
        const string File = "src/Shop.Orders/Discounts.cs";
        EnsureCoverage();
        Window.SetHeight(480);
        var all = Window.ReadRows();

        Press("src/Shop.Orders", Keys.Home);
        Eventually.Equal(all[0].Text, () => Window.FocusedRow);
        Press("src", Keys.Down, Keys.Down, Keys.Down);
        Eventually.Equal(Row("CartLine.cs", "src/Shop.Orders/CartLine.cs").Text, () => Window.FocusedRow);
        Press("src/Shop.Orders/CartLine.cs", Keys.Up);
        Eventually.Equal(Row("Cart.cs", "src/Shop.Orders/Cart.cs").Text, () => Window.FocusedRow);

        // From a file to its folder, which it closes and opens again.
        var closed = all.Where(row => !row.Path.StartsWith(Shop.PathOf("src/Shop.Orders") + "\\", StringComparison.Ordinal)).ToArray();
        Press("src/Shop.Orders/Cart.cs", Keys.Left, Keys.Left);
        Eventually.Equal(closed, Window.ReadRows);
        Press("src/Shop.Orders", Keys.Right);
        Eventually.Equal(all, Window.ReadRows);

        // The start of a name goes to it.
        Press("src/Shop.Orders", Keys.D, Keys.I, Keys.S);
        Eventually.Equal(Row("Discounts.cs", File).Text, () => Window.FocusedRow);
        Press(File, Keys.Enter);
        var firstUncovered = Expected.Marks(File).First(line => line.Value.Mark == Mark.NotCovered).Key;
        Eventually.Equal((Shop.PathOf(File), firstUncovered), () => (Editor.Caret.Path, Editor.Caret.Line));

        void Press(string row, params Keys[] keys) => Window.FindRow(Shop.PathOf(row)).Press(keys);
    });

    [Fact]
    public void Clearing_the_coverage_empties_the_window_and_the_editor() => App.Check(() =>
    {
        EnsureCoverage();
        App.OpenDocument(Shop.PathOf("src/Shop.Orders/Invoice.cs"));
        Eventually.Equal(Expected.Margin("src/Shop.Orders/Invoice.cs"), () => Editor.MarginText);

        App.ExecuteCommand(Ids.CommandSet, CommandIds.Clear);

        Eventually.Equal(CoverageWindow.NoCoverage, () => Window.EmptyText);
        Eventually.Equal("Coverage", () => Window.Caption);
        Eventually.True("the stripe to go away", () => !Editor.HasMargin);
        Eventually.True("the command that clears to be off", () => !App.IsCommandAvailable(Ids.CommandSet, CommandIds.Clear));
    });
}
