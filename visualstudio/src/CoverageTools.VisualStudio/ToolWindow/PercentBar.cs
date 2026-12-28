using System.Windows;
using System.Windows.Media;
using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>A bar filled in part. It draws itself, with no element inside it, as there is one in each row.</summary>
internal sealed class PercentBar : FrameworkElement
{
    /// <summary>From 0 to 1.</summary>
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(PercentBar), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Its colour, that of its frame too. It comes from the row it is in, as that of a text does: in a selected row it is another one.</summary>
    public static readonly DependencyProperty FillProperty = DependencyProperty.RegisterAttached(
        "Fill", typeof(Brush), typeof(PercentBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Thickness = 8;

    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, Thickness);

    /// <summary>What it draws ends where a pixel of the screen does, whatever the scale.</summary>
    protected override void OnRender(DrawingContext drawingContext)
    {
        if (GetValue(FillProperty) is not Brush fill) return;
        var scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var line = Math.Max(Math.Floor(scale), 1) / scale;
        var inside = new Size(Math.Max(ActualWidth - 2 * line, 0), Math.Max(ActualHeight - 2 * line, 0));
        if (inside.Width <= 0 || inside.Height <= 0) return;

        Draw(0, 0, ActualWidth, line);
        Draw(0, ActualHeight - line, ActualWidth, line);
        Draw(0, line, line, inside.Height);
        Draw(ActualWidth - line, line, line, inside.Height);
        Draw(line, line, Math.Round(BarFill.WidthOf(inside.Width, Fraction) * scale) / scale, inside.Height);

        void Draw(double x, double y, double width, double height) => drawingContext.DrawRectangle(fill, null, new Rect(x, y, width, height));
    }
}
