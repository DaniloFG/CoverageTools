using System.Windows;
using System.Windows.Controls;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using Microsoft.VisualStudio.Imaging;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>The arrow, the icon and the name of a row: the deeper it is in the tree, the further to the right.</summary>
internal sealed class NameCell : Panel
{
    private const double Side = Glyph.Side;
    private const double Space = 4;

    private int _depth;

    public NameCell()
    {
        // The name comes first: it is what a click of a screen reader or of a test goes to.
        Children.Add(Text);
        Children.Add(Arrow);
        Children.Add(Icon);
    }

    public Glyph Arrow { get; } = new();

    public CrispImage Icon { get; } = new() { Width = Side, Height = Side };

    public TextBlock Text { get; } = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    public int Depth
    {
        get => _depth;
        set
        {
            if (value == _depth) return;
            _depth = value;
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var square = new Size(Side, Side);
        Arrow.Measure(square);
        Icon.Measure(square);
        var before = StartOf(availableSize.Width);
        Text.Measure(new Size(Math.Max(availableSize.Width - before, 0), availableSize.Height));
        var width = before + Text.DesiredSize.Width;
        return new Size(Math.Min(width, availableSize.Width), Math.Max(Side, Text.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var text = StartOf(finalSize.Width);
        var icon = text - Space - Side;
        var top = Math.Max((finalSize.Height - Side) / 2, 0);
        Arrow.Arrange(new Rect(icon - Side, top, Side, Side));
        Icon.Arrange(new Rect(icon, top, Side, Side));
        Text.Arrange(new Rect(text, 0, Math.Max(finalSize.Width - text, 0), finalSize.Height));
        return finalSize;
    }

    private double StartOf(double width) => Indent.Of(Depth, Side, width) + 2 * Side + Space;
}
