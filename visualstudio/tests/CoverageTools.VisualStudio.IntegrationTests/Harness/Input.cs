using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>The real mouse and keyboard. What they do goes to whatever window is in front.</summary>
internal static class Input
{
    /// <param name="held">A key that is down meanwhile.</param>
    public static void Click(Point place, MouseButtons button, int times = 1, Keys held = Keys.None)
    {
        var (down, up) = button == MouseButtons.Right
            ? (NativeMethods.MouseRightDown, NativeMethods.MouseRightUp)
            : (NativeMethods.MouseLeftDown, NativeMethods.MouseLeftUp);
        MoveTo(place);
        if (held != Keys.None)
        {
            NativeMethods.KeyboardEvent((byte)held, 0, 0, UIntPtr.Zero);
        }

        for (var click = 0; click < times; click++)
        {
            NativeMethods.MouseEvent(down, 0, 0, 0, UIntPtr.Zero);
            NativeMethods.MouseEvent(up, 0, 0, 0, UIntPtr.Zero);
        }

        if (held != Keys.None)
        {
            NativeMethods.KeyboardEvent((byte)held, 0, NativeMethods.KeyUp, UIntPtr.Zero);
        }
    }

    public static void MoveTo(Point place) => NativeMethods.SetCursorPos(place.X, place.Y);

    /// <summary>Drags with the left button, slowly enough for the program to follow.</summary>
    public static void Drag(Point from, Point to)
    {
        const int Steps = 10;
        var pause = TimeSpan.FromMilliseconds(50);
        MoveTo(from);
        Thread.Sleep(pause);
        NativeMethods.MouseEvent(NativeMethods.MouseLeftDown, 0, 0, 0, UIntPtr.Zero);
        for (var step = 1; step <= Steps; step++)
        {
            Thread.Sleep(pause);
            MoveTo(new Point(from.X + ((to.X - from.X) * step / Steps), from.Y + ((to.Y - from.Y) * step / Steps)));
        }

        Thread.Sleep(pause);
        NativeMethods.MouseEvent(NativeMethods.MouseLeftUp, 0, 0, 0, UIntPtr.Zero);
    }

    public static void Press(Keys key)
    {
        NativeMethods.KeyboardEvent((byte)key, 0, 0, UIntPtr.Zero);
        NativeMethods.KeyboardEvent((byte)key, 0, NativeMethods.KeyUp, UIntPtr.Zero);
    }
}
