using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Editor;
using CoverageTools.VisualStudio.Logic.Editor;
using CoverageTools.VisualStudio.Tests.Support;

namespace CoverageTools.VisualStudio.Tests.Editor;

/// <summary>The margin of a view in its place: left of the text, as wide as it asks for, and as high as the text.</summary>
internal sealed class HostedMargin
{
    private const int Width = 200;
    private const int Height = 100;

    private readonly EditorScene _scene;
    private readonly DockPanel _window = new() { Width = Width, Height = Height };

    /// <param name="zoomAround">How much of the zoom is in what is around the margin.</param>
    public HostedMargin(EditorScene scene, double zoomAround = 1)
    {
        _scene = scene;
        Margin = new CoverageMargin(scene.View.View, scene.Marks, scene.Formats, scene.Documents.Failures);
        var around = new Border { Child = Margin, LayoutTransform = new ScaleTransform(zoomAround, zoomAround) };
        DockPanel.SetDock(around, Dock.Left);
        _window.Children.Add(around);
        _window.Children.Add(scene.View.Element);
        SetPixels(1);
    }

    public CoverageMargin Margin { get; }

    /// <summary>The bars that are drawn now, from the top down: from where to where, and the colour.</summary>
    public string Bars
    {
        get
        {
            var bars = new List<(Rect Place, Color Color)>();
            foreach (var (place, color) in Boxes)
            {
                // An empty bar is drawn as its four sides.
                if (bars.Count > 0 && bars[bars.Count - 1] is var last && last.Color == color && place.Top < last.Place.Bottom)
                    bars[bars.Count - 1] = (Rect.Union(last.Place, place), color);
                else
                    bars.Add((place, color));
            }
            return string.Join(" ", bars.Select(bar => FormattableString.Invariant($"{bar.Place.Top}-{bar.Place.Bottom}:{bar.Color}")));
        }
    }

    /// <summary>Everything that is filled, in units of the margin.</summary>
    public IReadOnlyList<(Rect Place, Color Color)> Boxes
    {
        get
        {
            Layout();
            return Leaves(VisualTreeHelper.GetDrawing(Margin))
                .Select(drawing => (drawing.Geometry.Bounds, ((SolidColorBrush)drawing.Brush).Color))
                .Where(box => box.Color.A > 0)
                .ToArray();
        }
    }

    /// <summary>How many pixels there are in a unit, as on the screen that the window is on.</summary>
    public void SetPixels(double pixels) => Screen.SetPixels(_window, pixels);

    public void Layout()
    {
        _window.Measure(new Size(Width, Height));
        _window.Arrange(new Rect(0, 0, Width, Height));
        _window.UpdateLayout();
        // What fails while it is drawn does not come out of it.
        _scene.AssertNothingFailed();
    }

    /// <summary>
    /// What is on the screen: by its number from the top, a row of pixels with those of the margin and the first of the text. <c>G</c> is the green of the
    /// marks, <c>Y</c> the yellow, <c>R</c> the red, and a dot is nothing.
    /// </summary>
    public Func<int, string> Draw()
    {
        Layout();
        var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(_window);
        var bytes = new byte[Width * Height * 4];
        bitmap.CopyPixels(bytes, Width * 4, 0);
        return y => string.Concat(Enumerable.Range(0, (int)MarkShapes.MarginWidth + 1).Select(x => NameOf(((y * Width) + x) * 4)));

        string NameOf(int at)
        {
            if (bytes[at + 3] == 0) return ".";
            var color = Color.FromArgb(bytes[at + 3], bytes[at + 2], bytes[at + 1], bytes[at]);
            if (color == CoverageFormats.DefaultOf(LineState.Covered)) return "G";
            if (color == CoverageFormats.DefaultOf(LineState.PartiallyCovered)) return "Y";
            return color == CoverageFormats.DefaultOf(LineState.NotCovered) ? "R" : $"[{color}]";
        }
    }

    private static IEnumerable<GeometryDrawing> Leaves(Drawing? drawing) => drawing switch
    {
        DrawingGroup group => group.Children.SelectMany(Leaves),
        GeometryDrawing leaf => [leaf],
        _ => [],
    };
}
