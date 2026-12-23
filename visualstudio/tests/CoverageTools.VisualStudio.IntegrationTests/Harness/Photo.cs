using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>A picture of the screen or of one window, saved in the results folder.</summary>
public sealed class Photo
{
    private Photo(string path, Bitmap bitmap)
    {
        Path = path;
        Size = bitmap.Size;
        Colors = CountColors(bitmap);
        HarnessLog.Write($"photo {System.IO.Path.GetFileName(path)}: {Size.Width}x{Size.Height}, {Colors} colours");
    }

    public string Path { get; }

    public Size Size { get; }

    /// <summary>How many different colours a grid of samples finds: a picture of nothing has one or two.</summary>
    public int Colors { get; }

    /// <summary>The whole screen, whatever is on it.</summary>
    public static Photo OfScreen(string name)
    {
        var bounds = System.Windows.Forms.SystemInformation.VirtualScreen;
        return Save(name, Copy(bounds));
    }

    /// <summary>One window, as it is on the screen: with the menus and tips that are over it.</summary>
    public static Photo OfWindow(string name, IntPtr window)
    {
        var bounds = VisibleBounds(window);
        Bitmap bitmap;
        try
        {
            bitmap = Copy(bounds);
        }
        catch (Win32Exception)
        {
            // Without a desktop to copy from, for example under a locked screen, the window can still draw itself.
            bitmap = Draw(window, bounds.Size);
        }

        return Save(name, bitmap);
    }

    // A maximized window is a few pixels larger than the screen, and every window has an invisible frame around it.
    private static Rectangle VisibleBounds(IntPtr window)
    {
        if (NativeMethods.DwmGetWindowAttribute(window, NativeMethods.DwmExtendedFrameBounds, out var frame, Marshal.SizeOf<NativeMethods.NativeRect>()) != 0
            && !NativeMethods.GetWindowRect(window, out frame))
        {
            throw new InvalidOperationException("There is no such window to photograph.");
        }

        var bounds = Rectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);
        bounds.Intersect(System.Windows.Forms.SystemInformation.VirtualScreen);
        return bounds.Width > 0 && bounds.Height > 0 ? bounds : throw new InvalidOperationException("The window is not on the screen.");
    }

    private static Bitmap Copy(Rectangle bounds)
    {
        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    private static Bitmap Draw(IntPtr window, Size size)
    {
        var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        var context = graphics.GetHdc();
        try
        {
            NativeMethods.PrintWindow(window, context, NativeMethods.RenderFullContent);
        }
        finally
        {
            graphics.ReleaseHdc(context);
        }

        return bitmap;
    }

    private static Photo Save(string name, Bitmap bitmap)
    {
        using (bitmap)
        {
            var safe = string.Concat(name.Select(letter => char.IsLetterOrDigit(letter) || letter is '-' or '.' ? letter : '_'));
            var path = System.IO.Path.Combine(HarnessSettings.ResultsDirectory, $"{safe}.png");
            bitmap.Save(path, ImageFormat.Png);
            return new Photo(path, bitmap);
        }
    }

    private static int CountColors(Bitmap bitmap)
    {
        const int Steps = 100;
        var colors = new HashSet<int>();
        for (var row = 0; row < Steps; row++)
        {
            for (var column = 0; column < Steps; column++)
            {
                colors.Add(bitmap.GetPixel(column * bitmap.Width / Steps, row * bitmap.Height / Steps).ToArgb());
            }
        }

        return colors.Count;
    }
}
