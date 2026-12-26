using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>A picture of the screen or of one window, saved in the results folder.</summary>
public sealed class Photo
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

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
    /// <param name="name">The name of the file, without extension.</param>
    /// <param name="window">Its handle.</param>
    /// <param name="patience">How long to wait for it to be still: a menu, for instance, fades in after it is open.</param>
    public static Photo OfWindow(string name, IntPtr window, TimeSpan patience = default)
    {
        var bounds = VisibleBounds(window);
        var clock = Stopwatch.StartNew();
        var bitmap = Take(window, bounds);
        for (var still = false; !still && clock.Elapsed < patience;)
        {
            Thread.Sleep(Interval);
            var next = Take(window, bounds);
            still = Pixels(next).SequenceEqual(Pixels(bitmap));
            bitmap.Dispose();
            bitmap = next;
        }

        return Save(name, bitmap);
    }

    /// <summary>The colours that are on the screen now, one for each place.</summary>
    public static IReadOnlyList<Color> ColorsAt(IReadOnlyCollection<Point> places)
    {
        var area = places.Aggregate(Rectangle.Empty, (all, place) => all.IsEmpty ? PixelAt(place) : Rectangle.Union(all, PixelAt(place)));
        using var bitmap = Copy(area);
        return places.Select(place => bitmap.GetPixel(place.X - area.X, place.Y - area.Y)).ToArray();

        static Rectangle PixelAt(Point place) => new(place, new Size(1, 1));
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

    private static Bitmap Take(IntPtr window, Rectangle bounds)
    {
        try
        {
            return Copy(bounds);
        }
        catch (Win32Exception)
        {
            // Without a desktop to copy from, for example under a locked screen, the window can still draw itself.
            return Draw(window, bounds.Size);
        }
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

    private static byte[] Pixels(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, bitmap.PixelFormat);
        try
        {
            var pixels = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return pixels;
        }
        finally
        {
            bitmap.UnlockBits(data);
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
