using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CoverageTools.VisualStudio.Tests.ToolWindow;

/// <summary>What an element looks like, in pixels of a screen with this scale.</summary>
internal sealed class Picture
{
    private readonly byte[] _pixels;

    private Picture(int width, int height, byte[] pixels) => (Width, Height, _pixels) = (width, height, pixels);

    public static Picture Of(FrameworkElement element, double scale = 1)
    {
        var (width, height) = ((int)Math.Round(element.ActualWidth * scale), (int)Math.Round(element.ActualHeight * scale));
        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var pixels = new byte[4 * width * height];
        bitmap.CopyPixels(pixels, 4 * width, 0);
        return new Picture(width, height, pixels);
    }

    public int Width { get; }

    public int Height { get; }

    public Color this[int x, int y]
    {
        get
        {
            var at = 4 * (y * Width + x);
            return Color.FromArgb(_pixels[at + 3], _pixels[at + 2], _pixels[at + 1], _pixels[at]);
        }
    }

    public void Save(string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Pbgra32, null, _pixels, 4 * Width)));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
