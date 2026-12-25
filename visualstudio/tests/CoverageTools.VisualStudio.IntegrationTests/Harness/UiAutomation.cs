using System.Diagnostics;
using System.Drawing;
using System.Windows.Automation;
using System.Windows.Forms;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>Reads and operates controls from outside their process, the way an assistive technology does.</summary>
public static class UiAutomation
{
    private static readonly TimeSpan ReachLimit = TimeSpan.FromSeconds(90);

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

    /// <summary>Where the element is on the screen; empty when it is not there.</summary>
    public static Rectangle Bounds(this AutomationElement element) => element.Current.BoundingRectangle is { IsEmpty: false } bounds
        ? Rectangle.FromLTRB((int)bounds.Left, (int)bounds.Top, (int)bounds.Right, (int)bounds.Bottom)
        : Rectangle.Empty;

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
    public static void RightClick(this AutomationElement element) => Input.Click(Reach(element), MouseButtons.Right);

    /// <summary>Clicks with the real mouse while the Ctrl key is down: that selects an item of a list together with those that are selected.</summary>
    public static void ControlClick(this AutomationElement element) => Input.Click(Reach(element), MouseButtons.Left, held: Keys.ControlKey);

    /// <summary>Clicks twice with the real mouse.</summary>
    public static void DoubleClick(this AutomationElement element) => Input.Click(Reach(element), MouseButtons.Left, times: 2);

    /// <summary>Clicks twice with the real mouse on a place of the screen, where the element has to be in sight.</summary>
    public static void DoubleClick(this AutomationElement element, Point place) => Input.Click(Reach(element, () => place), MouseButtons.Left, times: 2);

    /// <summary>Rests the real mouse on the element.</summary>
    public static void Hover(this AutomationElement element) => element.HoverAt(Reach(element));

    /// <summary>Rests the real mouse on a place of the screen, where the element has to be in sight: what opens then is a tip.</summary>
    public static void HoverAt(this AutomationElement element, Point place)
    {
        // Only a mouse that moves is noticed, and it may be there already.
        Input.MoveTo(new Point(place.X, place.Y - 1));
        Input.MoveTo(Reach(element, () => place));
    }

    /// <summary>Gives the element the focus, and then presses the keys, one after the other, on the real keyboard.</summary>
    public static void Press(this AutomationElement element, params Keys[] keys)
    {
        Wait.Until(
            $"the keyboard to reach {Describe(element)}",
            () =>
            {
                element.SetFocus();
                return element.Current.HasKeyboardFocus
                    && TopLevelWindow.FindAll(element.Current.ProcessId).Any(window => window.IsForeground);
            },
            ReachLimit,
            () => $"In front: {TopLevelWindow.FindAll().FirstOrDefault(window => window.IsForeground)?.ToString() ?? "nothing"}.");
        foreach (var key in keys)
        {
            Input.Press(key);
        }
    }

    /// <summary>Replaces the content of a text box.</summary>
    public static void SetText(this AutomationElement element, string text)
    {
        if (!element.TryGetCurrentPattern(ValuePattern.Pattern, out var value))
        {
            throw new InvalidOperationException($"It takes no text: {Describe(element)}");
        }

        ((ValuePattern)value).SetValue(text);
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

    private static Point Reach(AutomationElement element) => Reach(element, () =>
    {
        // An item of a tree can be as wide as the tree and as tall as all that is below it: its text is what is sure to answer.
        var target = element.FindFirst(TreeScope.Subtree, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)) ?? element;
        var bounds = target.Current.BoundingRectangle;
        return bounds.IsEmpty ? null : new Point((int)(bounds.Left + (bounds.Width / 2)), (int)(bounds.Top + (bounds.Height / 2)));
    });

    // The mouse acts on whatever is in front, and not at all on a window that a dialog disables: both pass, or explain the failure.
    private static Point Reach(AutomationElement element, Func<Point?> find)
    {
        var place = Point.Empty;
        Wait.Until(
            $"the mouse to reach {Describe(element)}",
            () =>
            {
                if (find() is not { } found)
                {
                    return false;
                }

                place = found;
                return TopLevelWindow.At(place)?.Handle == WindowOf(element);
            },
            ReachLimit,
            () => $"At {place.X},{place.Y} it would reach {TopLevelWindow.At(place)?.ToString() ?? "nothing"}.");
        return place;
    }

    // Most elements of WPF have no window of their own: the nearest one above them that has is in the window they are drawn in.
    private static IntPtr WindowOf(AutomationElement element)
    {
        var holder = element;
        while (holder.Current.NativeWindowHandle == 0)
        {
            holder = TreeWalker.RawViewWalker.GetParent(holder) ?? throw new ElementNotAvailableException($"In no window: {Describe(element)}");
        }

        return NativeMethods.GetAncestor(new IntPtr(holder.Current.NativeWindowHandle), NativeMethods.RootWindow);
    }
}
