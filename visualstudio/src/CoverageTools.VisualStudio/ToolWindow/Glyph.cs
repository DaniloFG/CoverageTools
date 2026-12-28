using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CoverageTools.VisualStudio.ToolWindow;

internal enum GlyphShape
{
    None,
    ClosedFolder,
    OpenFolder,
    Ascending,
    Descending,
    Cross,
}

/// <summary>A small drawing in the colour of the text around it, sharp at every scale. It takes the clicks of its whole square.</summary>
internal sealed class Glyph : FrameworkElement
{
    /// <summary>Its width and its height.</summary>
    public const double Side = 16;

    public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register(
        nameof(Shape), typeof(GlyphShape), typeof(Glyph),
        new FrameworkPropertyMetadata(GlyphShape.None, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Glyph));

    private static readonly Geometry ClosedFolder = Frozen("M 6,4 L 10,8 L 6,12 Z");
    private static readonly Geometry OpenFolder = Frozen("M 11,5 L 11,11 L 5,11 Z");
    private static readonly Geometry Ascending = Frozen("M 4,10 L 8,6 L 12,10 Z");
    private static readonly Geometry Descending = Frozen("M 4,6 L 12,6 L 8,10 Z");
    private static readonly Geometry Cross = Frozen("M 4,5 L 5,4 L 8,7 L 11,4 L 12,5 L 9,8 L 12,11 L 11,12 L 8,9 L 5,12 L 4,11 L 7,8 Z");

    public GlyphShape Shape
    {
        get => (GlyphShape)GetValue(ShapeProperty);
        set => SetValue(ShapeProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Side, Side);

    protected override void OnRender(DrawingContext drawingContext)
    {
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var geometry = Shape switch
        {
            GlyphShape.ClosedFolder => ClosedFolder,
            GlyphShape.OpenFolder => OpenFolder,
            GlyphShape.Ascending => Ascending,
            GlyphShape.Descending => Descending,
            GlyphShape.Cross => Cross,
            _ => null,
        };
        if (geometry is not null) drawingContext.DrawGeometry((Brush?)GetValue(ForegroundProperty), null, geometry);
    }

    private static Geometry Frozen(string path)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }
}
