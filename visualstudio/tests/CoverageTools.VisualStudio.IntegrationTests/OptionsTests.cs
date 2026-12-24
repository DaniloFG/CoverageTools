using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class OptionsTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    [Fact]
    public void The_page_opens_in_the_options_of_Visual_Studio() => App.Check(() =>
    {
        EnsureCoverage();
        App.OpenDocument(Shop.PathOf("src/Shop.Orders/Discounts.cs"));
        try
        {
            new OptionsPage(App).Open();
        }
        finally
        {
            foreach (var closed in App.CloseDialogs())
            {
                Harness.HarnessLog.Write($"closed {closed}");
            }
        }
    });
}
