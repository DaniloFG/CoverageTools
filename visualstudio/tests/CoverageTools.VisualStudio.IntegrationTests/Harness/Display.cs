using System.Drawing;
using System.Runtime.InteropServices;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>The size of the screen: build machines come with one too small for Visual Studio to be read.</summary>
public static class Display
{
    /// <summary>Changes the screen to the size asked for or, if the screen has no such mode, to the largest one below it.</summary>
    public static Size Resize(Size wanted)
    {
        var best = Modes()
            .Where(size => size.Width <= wanted.Width && size.Height <= wanted.Height)
            .OrderByDescending(size => size.Width * size.Height)
            .FirstOrDefault();
        var mode = NewMode();
        NativeMethods.EnumDisplaySettings(null, NativeMethods.CurrentSettings, ref mode);
        var current = new Size(mode.Width, mode.Height);
        if (best.IsEmpty || best == current)
        {
            return current;
        }

        mode.Width = best.Width;
        mode.Height = best.Height;
        mode.Fields = NativeMethods.FieldsWidthAndHeight;
        var result = NativeMethods.ChangeDisplaySettings(ref mode, 0);
        HarnessLog.Write($"screen from {current.Width}x{current.Height} to {best.Width}x{best.Height}: {(result == 0 ? "done" : $"refused with {result}")}");
        return result == 0 ? best : current;
    }

    private static HashSet<Size> Modes()
    {
        var modes = new HashSet<Size>();
        var mode = NewMode();
        for (var index = 0; NativeMethods.EnumDisplaySettings(null, index, ref mode); index++)
        {
            modes.Add(new Size(mode.Width, mode.Height));
        }

        return modes;
    }

    private static NativeMethods.DisplayMode NewMode() => new() { Size = (short)Marshal.SizeOf<NativeMethods.DisplayMode>() };
}
