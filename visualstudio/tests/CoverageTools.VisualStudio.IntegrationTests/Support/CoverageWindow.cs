using System.Diagnostics;
using System.Drawing;
using System.Windows.Automation;
using System.Windows.Forms;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>The Coverage window, read and used as its user does.</summary>
public sealed class CoverageWindow(VisualStudioApp app)
{
    public const string NoCoverage = "There is no coverage to show yet.";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public string Caption => app.Dte(dte => dte.Windows.Item(Ids.ToolWindow.ToString("B")).Caption);

    /// <summary>The sum of the files that the filter lets through.</summary>
    public string Total => FindInSight(AutomationIds.Total).Text();

    /// <summary>What is said in place of the list.</summary>
    public string EmptyText => FindInSight(AutomationIds.EmptyText).Text();

    /// <summary>The text of the notice above the list; null when there is none.</summary>
    public string? Notice => Content.Find(AutomationIds.Notice)?.Text();

    /// <summary>What the row with the keyboard says; null when no row has it.</summary>
    public string? FocusedRow => AutomationElement.FocusedElement is { } focused && focused.Current.ControlType == ControlType.ListItem ? focused.Current.Name : null;

    private AutomationElement Content =>
        app.FindElement("the Coverage window", new PropertyCondition(AutomationElement.ClassNameProperty, "CoverageControl"));

    public void Open()
    {
        app.ExecuteCommand(Ids.CommandSet, CommandIds.ShowWindow);
        _ = Content;
    }

    public void Close() => app.Dte(dte => dte.Windows.Item(Ids.ToolWindow.ToString("B")).Close());

    /// <summary>Forgets all the coverage, and waits until the window says that there is none.</summary>
    public void Clear()
    {
        Open();

        // The command is not offered where there is nothing to forget.
        if (app.IsCommandAvailable(Ids.CommandSet, CommandIds.Clear))
        {
            app.ExecuteCommand(Ids.CommandSet, CommandIds.Clear);
        }

        // For as long as the test projects are looked for, it says that it does that.
        Eventually.Equal(NoCoverage, () => EmptyText);
    }

    public void Filter(string text) => app.FindElement(AutomationIds.Filter).SetText(text);

    /// <summary>Presses a key in the filter box.</summary>
    public void PressInFilter(Keys key) => app.FindElement(AutomationIds.Filter).Press(key);

    public void SortBy(string column) => Heading(column).Click();

    /// <summary>What the heading of a column says of the order: that it is sorted by it, and how.</summary>
    public string OrderOf(string column) => Heading(column).Current.ItemStatus;

    /// <summary>The rows from the top of the list to its end. Those out of sight are read as the list scrolls to them.</summary>
    public IReadOnlyList<CoverageRow> ReadRows()
    {
        var list = app.FindElement(AutomationIds.Rows);
        var inSight = list.Current.BoundingRectangle;
        var rows = new List<CoverageRow>();
        ScrollTo(list, 0);
        for (var isAtEnd = false; !isAtEnd;)
        {
            var request = new CacheRequest();
            request.Add(AutomationElement.NameProperty);
            request.Add(AutomationElement.HelpTextProperty);
            request.Add(AutomationElement.BoundingRectangleProperty);
            using (request.Activate())
            {
                // The row with the keyboard is there wherever the list has scrolled to, and in no particular place among the others.
                rows.AddRange(list.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
                    .Cast<AutomationElement>()
                    .Select(item => (Row: new CoverageRow(item.Cached.HelpText, item.Cached.Name), Middle: MiddleOf(item.Cached.BoundingRectangle)))
                    .Where(item => item.Middle > inSight.Top && item.Middle < inSight.Bottom)
                    .OrderBy(item => item.Middle)
                    .Select(item => item.Row)
                    .Where(row => !rows.Contains(row))
                    .ToArray());
            }

            var scroll = ScrollOf(list);
            isAtEnd = scroll is not { VerticallyScrollable: true, VerticalScrollPercent: < 100 };
            if (!isAtEnd)
            {
                ScrollTo(list, Math.Min(100, scroll!.Value.VerticalScrollPercent + scroll.Value.VerticalViewSize));
            }
        }

        return rows;
    }

    /// <summary>The row of a file or folder, which has to be in sight.</summary>
    /// <param name="path">Its full path.</param>
    public AutomationElement FindRow(string path) => app.FindElement($"the row of {path}", new AndCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
        new PropertyCondition(AutomationElement.HelpTextProperty, path)));

    /// <summary>Opens the output from the notice.</summary>
    public void ShowOutput() => app.FindElement(AutomationIds.ShowOutput).Click();

    /// <summary>Dismisses the notice.</summary>
    public void Dismiss() => app.FindElement(AutomationIds.Dismiss).Click();

    /// <summary>Clicks a button of the window by its text.</summary>
    public void Click(string button) => (Content.Find(ControlType.Button, button)
        ?? throw new InvalidOperationException($"The window has no button \"{button}\".")).Click();

    /// <summary>
    /// Makes the window about as tall as asked, by the edge that it shares with the editor: Visual Studio opens it at the bottom, with room for few rows, and
    /// takes no height for a window that is docked.
    /// </summary>
    public void Enlarge(int height)
    {
        Open();

        // The outermost of what it is in that starts with its title, and not above it.
        var content = Content.Current.BoundingRectangle;
        var frame = content;
        for (var holder = TreeWalker.RawViewWalker.GetParent(Content);
            holder.Current.BoundingRectangle is var bounds && (bounds.IsEmpty || bounds.Top > content.Top - 100);
            holder = TreeWalker.RawViewWalker.GetParent(holder))
        {
            frame = bounds.IsEmpty ? frame : bounds;
        }

        for (var above = 1; !IsAbout(height); above += 2)
        {
            if (above > 11)
            {
                throw new InvalidOperationException($"No edge above {frame} makes the window larger than {Height} px.");
            }

            var edge = new Point((int)(frame.Left + (frame.Width / 3)), (int)frame.Top - above);
            Input.Drag(edge, new Point(edge.X, edge.Y - (height - Height)));
            var clock = Stopwatch.StartNew();
            while (!IsAbout(height) && clock.Elapsed < TimeSpan.FromSeconds(2))
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(100));
            }

            HarnessLog.Write($"dragged the edge at {edge}, and the window has {Height} px");
        }
    }

    private int Height => (int)Content.Current.BoundingRectangle.Height;

    private bool IsAbout(int height) => Height >= height * 9 / 10;

    private static double MiddleOf(System.Windows.Rect bounds) => bounds.Top + (bounds.Height / 2);

    private static ScrollPattern.ScrollPatternInformation? ScrollOf(AutomationElement list) =>
        list.TryGetCurrentPattern(ScrollPattern.Pattern, out var scroll) ? ((ScrollPattern)scroll).Current : null;

    private static void ScrollTo(AutomationElement list, double percent)
    {
        if (ScrollOf(list) is not { VerticallyScrollable: true })
        {
            return;
        }

        ((ScrollPattern)list.GetCurrentPattern(ScrollPattern.Pattern)).SetScrollPercent(ScrollPattern.NoScroll, percent);

        // By whole rows: it stops near what was asked for.
        Wait.Until($"the list to scroll to {percent:0}%", () => Math.Abs(ScrollOf(list)!.Value.VerticalScrollPercent - percent) < 15, Limit);
    }

    // What is hidden may be there all the same, with what it said last.
    private AutomationElement FindInSight(string automationId) => app.FindElement($"\"{automationId}\" in sight", new AndCondition(
        new PropertyCondition(AutomationElement.AutomationIdProperty, automationId),
        new PropertyCondition(AutomationElement.IsOffscreenProperty, false)));

    private AutomationElement Heading(string column) => Wait.For($"the heading \"{column}\"", () => Content.Find(ControlType.Button, column), Limit);
}

/// <param name="Path">The full path of the file or folder.</param>
/// <param name="Text">What the row says.</param>
public sealed record CoverageRow(string Path, string Text);
