using System.Drawing;
using System.Windows.Forms;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>The real mouse and keyboard. What they do goes to whatever window is in front.</summary>
internal static class Input
{
    public static void Click(Point place, MouseButtons button, int times = 1)
    {
        var (down, up) = button == MouseButtons.Right
            ? (NativeMethods.MouseRightDown, NativeMethods.MouseRightUp)
            : (NativeMethods.MouseLeftDown, NativeMethods.MouseLeftUp);
        NativeMethods.SetCursorPos(place.X, place.Y);
        for (var click = 0; click < times; click++)
        {
            NativeMethods.MouseEvent(down, 0, 0, 0, UIntPtr.Zero);
            NativeMethods.MouseEvent(up, 0, 0, 0, UIntPtr.Zero);
        }
    }

    public static void Press(Keys key)
    {
        NativeMethods.KeyboardEvent((byte)key, 0, 0, UIntPtr.Zero);
        NativeMethods.KeyboardEvent((byte)key, 0, NativeMethods.KeyUp, UIntPtr.Zero);
    }
}
