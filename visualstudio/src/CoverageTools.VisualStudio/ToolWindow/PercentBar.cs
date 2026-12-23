using System.Windows;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>A bar filled in part. It draws itself, with no element inside it, as there is one in each row.</summary>
internal sealed class PercentBar : FrameworkElement
{
    /// <summary>From 0 to 1.</summary>
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(PercentBar), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }
}
