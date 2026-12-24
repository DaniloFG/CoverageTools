using System.Drawing;
using System.Windows.Automation;
using System.Windows.Forms;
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
        var category = app.FindElement(ControlType.TreeItem, "Coverage Tools", Limit);
        HarnessLog.Write($"the category: {About(category)}");
        if (category.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expansion)
            && ((ExpandCollapsePattern)expansion).Current.ExpandCollapseState != ExpandCollapseState.LeafNode)
        {
            ((ExpandCollapsePattern)expansion).Expand();
            Wait.For("the page \"General\"", () => category.Find(ControlType.TreeItem, "General"), Limit).Click();
        }
        else
        {
            category.Click();
        }
    }

    /// <summary>Changes an option that is on or off, as two clicks on it do.</summary>
    public void Toggle(string option)
    {
        var row = app.FindElement($"the option \"{option}\"", new PropertyCondition(AutomationElement.NameProperty, option), Limit);
        HarnessLog.Write($"the option: {About(row)} = \"{row.Text()}\"");
        var bounds = row.Current.BoundingRectangle;

        // On its name: between that and the value there is an edge that moves.
        row.DoubleClick(new Point((int)bounds.Left + 60, (int)(bounds.Top + (bounds.Height / 2))));
        Thread.Sleep(TimeSpan.FromSeconds(1));
        HarnessLog.Write($"the option after two clicks: \"{row.Text()}\"");
    }

    /// <summary>What there is to work with, in every window.</summary>
    public void Describe(string photo)
    {
        Photo.OfScreen(photo);
        foreach (var window in app.Windows().Where(window => window.IsLarge))
        {
            var root = AutomationElement.FromHandle(window.Handle);
            var part = root.Find("SettingsWindowControl") ?? root;
            HarnessLog.Write($"{window}{Environment.NewLine}{string.Join(Environment.NewLine, part.DescribeTree(maximumLines: 500))}");
        }
    }

    private static string About(AutomationElement element) =>
        $"{element.Describe()} with {string.Join(", ", element.GetSupportedPatterns().Select(pattern => pattern.ProgrammaticName))}";
}
