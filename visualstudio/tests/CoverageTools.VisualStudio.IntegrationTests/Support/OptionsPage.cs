using System.Windows.Automation;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>The page of the extension in Tools > Options, which is a dialog in one version of Visual Studio and a document in another.</summary>
public sealed class OptionsPage(VisualStudioApp app)
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>Opens the options at the page, through the menu.</summary>
    public void Open()
    {
        app.FindElement(ControlType.MenuItem, "Tools").Click();
        app.FindElement(ControlType.MenuItem, "Options...").Click();
        try
        {
            var category = app.FindElement(ControlType.TreeItem, "Coverage Tools", Limit);
            HarnessLog.Write($"the category: {About(category)}");
            if (category.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expansion))
            {
                ((ExpandCollapsePattern)expansion).Expand();
            }

            var page = Wait.For("the page \"General\"", () => category.Find(ControlType.TreeItem, "General"), Limit);
            HarnessLog.Write($"the page in the tree: {About(page)}");
            page.Click();
            app.FindElement("the option \"Show Background\"", new PropertyCondition(AutomationElement.NameProperty, "Show Background"), Limit);
        }
        finally
        {
            Photo.OfScreen("page-options");
            foreach (var window in app.Windows().Where(window => window.IsLarge))
            {
                var tree = AutomationElement.FromHandle(window.Handle).DescribeTree(maximumLines: 500);
                HarnessLog.Write($"{window}{Environment.NewLine}{string.Join(Environment.NewLine, tree)}");
            }
        }
    }

    private static string About(AutomationElement element) =>
        $"{element.Describe()} with {string.Join(", ", element.GetSupportedPatterns().Select(pattern => pattern.ProgrammaticName))}";
}
