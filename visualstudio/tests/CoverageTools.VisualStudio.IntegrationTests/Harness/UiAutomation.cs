using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>Reads and operates controls from outside their process, the way an assistive technology does.</summary>
public static class UiAutomation
{
    /// <summary>The element with the AutomationId, at or below this one; null when there is none.</summary>
    public static AutomationElement? Find(this AutomationElement root, string automationId) =>
        root.FindFirst(TreeScope.Subtree, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));

    /// <summary>The first element of a type with this name, at or below this one; null when there is none.</summary>
    public static AutomationElement? Find(this AutomationElement root, ControlType type, string name) =>
        root.FindFirst(TreeScope.Subtree, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, type),
            new PropertyCondition(AutomationElement.NameProperty, name)));

    /// <summary>What a control shows: the content of a text box, the name of anything else.</summary>
    public static string Text(this AutomationElement element) =>
        element.TryGetCurrentPattern(ValuePattern.Pattern, out var value) ? ((ValuePattern)value).Current.Value : element.Current.Name;

    /// <summary>Does what a click does, without the mouse: presses, switches, selects or expands.</summary>
    public static void Click(this AutomationElement element)
    {
        if (element.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke))
        {
            ((InvokePattern)invoke).Invoke();
        }
        else if (element.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle))
        {
            ((TogglePattern)toggle).Toggle();
        }
        else if (element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selection))
        {
            ((SelectionItemPattern)selection).Select();
        }
        else if (element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expansion))
        {
            ((ExpandCollapsePattern)expansion).Expand();
        }
        else
        {
            throw new InvalidOperationException($"There is nothing to click on: {Describe(element)}");
        }
    }

    /// <summary>Clicks with the right button of the real mouse: a context menu opens where the pointer is.</summary>
    public static void RightClick(this AutomationElement element)
    {
        var bounds = element.Current.BoundingRectangle;
        if (bounds.IsEmpty)
        {
            throw new InvalidOperationException($"It is not on the screen: {Describe(element)}");
        }

        NativeMethods.SetCursorPos((int)(bounds.Left + (bounds.Width / 2)), (int)(bounds.Top + (bounds.Height / 2)));
        NativeMethods.MouseEvent(NativeMethods.MouseRightDown, 0, 0, 0, UIntPtr.Zero);
        NativeMethods.MouseEvent(NativeMethods.MouseRightUp, 0, 0, 0, UIntPtr.Zero);
    }

    /// <summary>One line with what identifies an element.</summary>
    public static string Describe(this AutomationElement element)
    {
        var current = element.Current;
        var type = current.ControlType.ProgrammaticName.Replace("ControlType.", "");
        var bounds = current.BoundingRectangle;
        var place = bounds.IsEmpty ? "off screen" : $"{bounds.Width:0}x{bounds.Height:0} at {bounds.X:0},{bounds.Y:0}";
        return $"{type} id='{current.AutomationId}' class='{current.ClassName}' name='{current.Name}' {place}";
    }

    /// <summary>The element and what is below it, one per line: to find out what a test can look for.</summary>
    public static IEnumerable<string> DescribeTree(this AutomationElement root, int maximumLines = 200, int maximumDepth = 30)
    {
        var clock = Stopwatch.StartNew();
        var pending = new Stack<(AutomationElement Element, int Depth)>();
        pending.Push((root, 0));
        for (var lines = 0; pending.Count > 0 && lines < maximumLines && clock.Elapsed < TimeSpan.FromSeconds(30); lines++)
        {
            var (element, depth) = pending.Pop();
            string line;
            var children = new List<AutomationElement>();
            try
            {
                line = Describe(element);
                for (var child = depth < maximumDepth ? TreeWalker.ControlViewWalker.GetFirstChild(element) : null;
                    child is not null;
                    child = TreeWalker.ControlViewWalker.GetNextSibling(child))
                {
                    children.Add(child);
                }
            }
            catch (ElementNotAvailableException)
            {
                line = "(gone)";
            }

            children.Reverse();
            children.ForEach(child => pending.Push((child, depth + 1)));
            yield return new string(' ', depth * 2) + line;
        }
    }
}
