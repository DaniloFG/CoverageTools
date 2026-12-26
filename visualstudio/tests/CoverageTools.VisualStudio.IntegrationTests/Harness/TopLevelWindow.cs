using System.Drawing;
using System.Text;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>A visible window of the desktop, of any program.</summary>
public sealed class TopLevelWindow
{
    private TopLevelWindow(IntPtr handle, int processId)
    {
        var text = new StringBuilder(512);
        Handle = handle;
        ProcessId = processId;
        NativeMethods.GetWindowText(handle, text, text.Capacity);
        Title = text.ToString();
        NativeMethods.GetClassName(handle, text.Clear(), text.Capacity);
        ClassName = text.ToString();
        Owner = NativeMethods.GetWindow(handle, NativeMethods.OwnerWindow);
        IsEnabled = NativeMethods.IsWindowEnabled(handle);
        IsForeground = handle == NativeMethods.GetForegroundWindow();
        Bounds = NativeMethods.GetWindowRect(handle, out var bounds)
            ? Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom)
            : Rectangle.Empty;
    }

    public IntPtr Handle { get; }

    public int ProcessId { get; }

    public string Title { get; }

    public string ClassName { get; }

    public Rectangle Bounds { get; }

    /// <summary>The window that this one stays in front of; zero for none.</summary>
    public IntPtr Owner { get; }

    /// <summary>False for the ones a pixel wide that programs keep to draw a border or to receive messages.</summary>
    public bool IsLarge => Bounds.Width > 2 && Bounds.Height > 2;

    /// <summary>False while a modal dialog of the same program is open.</summary>
    public bool IsEnabled { get; }

    public bool IsForeground { get; }

    /// <summary>The visible windows, from the one in front to the one behind them all.</summary>
    /// <param name="processId">Only of this process; null for every process.</param>
    public static IReadOnlyList<TopLevelWindow> FindAll(int? processId = null)
    {
        var found = new List<TopLevelWindow>();
        NativeMethods.EnumWindows(
            (window, state) =>
            {
                NativeMethods.GetWindowThreadProcessId(window, out var owner);
                if (NativeMethods.IsWindowVisible(window) && (processId is null || owner == processId))
                {
                    found.Add(new TopLevelWindow(window, owner));
                }

                return true;
            },
            IntPtr.Zero);
        return found;
    }

    /// <summary>The window that the mouse acts on at a point of the screen. One that a modal dialog disables is not there for it.</summary>
    public static TopLevelWindow? At(Point point)
    {
        var window = NativeMethods.GetAncestor(NativeMethods.WindowFromPoint(point), NativeMethods.RootWindow);
        if (window == IntPtr.Zero)
        {
            return null;
        }

        NativeMethods.GetWindowThreadProcessId(window, out var owner);
        return new TopLevelWindow(window, owner);
    }

    public override string ToString() =>
        $"0x{Handle.ToInt64():x} {ProcessTree.Describe(ProcessId)} \"{Title}\" [{ClassName}] {Bounds.Width}x{Bounds.Height} at {Bounds.X},{Bounds.Y}"
        + (Owner == IntPtr.Zero ? "" : $" owned by 0x{Owner.ToInt64():x}") + (IsEnabled ? "" : " disabled") + (IsForeground ? " foreground" : "");
}
