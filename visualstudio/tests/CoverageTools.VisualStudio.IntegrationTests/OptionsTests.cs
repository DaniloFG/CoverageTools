using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class OptionsTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    private const string Discounts = "src/Shop.Orders/Discounts.cs";
    private const string Background = "Show Background";

    [Fact]
    public void An_option_that_is_changed_in_its_page_counts_at_once() => App.Check(() =>
    {
        OpenMarked(Discounts);
        Assert.Empty(Editor.ReadBackgrounds());
        var page = new OptionsPage(App);

        page.Open();
        Assert.Equal("True", page.Switch(Background));
        App.Screenshot("page-options");
        page.Accept();
        App.OpenDocument(Shop.PathOf(Discounts));
        Eventually.Equal(MarksOf(Discounts), Editor.ReadBackgrounds);

        page.Open();
        Assert.Equal("False", page.Switch(Background));
        page.Accept();
        App.OpenDocument(Shop.PathOf(Discounts));
        Eventually.Equal([], Editor.ReadBackgrounds);
    });
}
