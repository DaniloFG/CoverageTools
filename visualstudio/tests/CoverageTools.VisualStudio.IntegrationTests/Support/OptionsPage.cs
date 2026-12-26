using System.Drawing;
using System.Windows.Automation;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>
/// The page of the extension in Tools > Options. The options of Visual Studio 2022 are a dialog; those of 2026 are a
/// document, with a link to that dialog where a page of an extension would be.
/// </summary>
public sealed class OptionsPage(VisualStudioApp app)
{
    private const string Title = "Options";
    private const int HeightForEveryOption = 600;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    private TopLevelWindow? Dialog => app.Windows().FirstOrDefault(window => window.Title == Title);

    /// <summary>Opens the page through the menu, with room for every option.</summary>
    public void Open()
    {
        app.FindElement(ControlType.MenuItem, "Tools").Click();
        app.FindElement(ControlType.MenuItem, "Options...").Click();
        var category = app.FindElement(ControlType.TreeItem, "Coverage Tools", Limit);
        if (category.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expansion)
            && ((ExpandCollapsePattern)expansion).Current.ExpandCollapseState != ExpandCollapseState.LeafNode)
        {
            ((ExpandCollapsePattern)expansion).Expand();
            Wait.For("the page \"General\"", () => category.Find(ControlType.TreeItem, "General"), Limit).Click();
        }
        else
        {
            category.Click();
            app.FindElement(ControlType.Hyperlink, "General").Click();
        }

        // The dialog lays the page out for the size it has when the page comes, and not again for one that it got before.
        app.FindElement(ControlType.Table, "Properties Window", Limit);
        var dialog = Wait.For("the dialog of the options", () => Dialog, Limit);
        if (AutomationElement.FromHandle(dialog.Handle).TryGetCurrentPattern(TransformPattern.Pattern, out var transform)
            && ((TransformPattern)transform).Current.CanResize)
        {
            ((TransformPattern)transform).Resize(dialog.Bounds.Width, HeightForEveryOption);
        }
    }

    /// <summary>Switches an option that is on or off, as two clicks on it do.</summary>
    /// <returns>What it is now.</returns>
    public string Switch(string option)
    {
        var row = app.FindElement($"the option \"{option}\"", new PropertyCondition(AutomationElement.NameProperty, option), Limit);
        var before = row.Text();
        var bounds = row.Current.BoundingRectangle;

        // On its name, which is at the left: in the middle of the row there is an edge to drag.
        row.DoubleClick(new Point((int)bounds.Left + 60, (int)(bounds.Top + (bounds.Height / 2))));
        Wait.Until($"the option \"{option}\" to change", () => row.Text() != before, Limit);
        return row.Text();
    }

    /// <summary>Takes what was changed, as OK does.</summary>
    public void Accept()
    {
        app.FindElement(ControlType.Button, "OK").Click();
        Wait.Until("the dialog of the options to close", () => Dialog is null, Limit);

        // The document, where there is one, stays.
        app.Dte(dte =>
        {
            foreach (var window in dte.Windows.Cast<EnvDTE.Window>().Where(window => window.Caption == Title).ToArray())
            {
                window.Close();
            }
        });
    }
}
