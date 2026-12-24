using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>The totals: the percentage, a bar, and the lines and branches where there is room for them. For a screen reader it is one text.</summary>
internal sealed class TotalLine : Panel
{
    private const double BarMin = 40;
    private const double BarMax = 200;

    private readonly TextBlock _label = Text(FontWeights.SemiBold);
    private readonly PercentBar _bar = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _lines = Text(FontWeights.Normal);
    private readonly TextBlock _branches = Text(FontWeights.Normal);
    private readonly UIElement[] _parts;

    /// <summary>What the texts need, with the space before them.</summary>
    private (double Label, double Lines, double Branches) _needed;

    public TotalLine()
    {
        AutomationProperties.SetAutomationId(this, AutomationIds.Total);
        _parts = [_label, _bar, _lines, _branches];
        foreach (var part in _parts) Children.Add(part);
    }

    public void Show(FileSummary total)
    {
        _label.Text = $"{CoverageTexts.Total}: {CoverageTexts.Percent(total)}";
        _bar.Fraction = CoverageTexts.Fraction(total);
        _lines.Text = $"{CoverageTexts.Lines(total)} lines";
        _branches.Text = CoverageTexts.Branches(total) is { Length: > 0 } branches ? $"{branches} branches" : "";
        AutomationProperties.SetName(this, CoverageTexts.Describe(CoverageTexts.Total, total));
        ToolTip = CoverageTexts.Describe(CoverageTexts.Total, total);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ElementPeer(this, AutomationControlType.Text);

    /// <summary>Without a limit it asks for what it needs with a short bar.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        var unlimited = new Size(double.PositiveInfinity, availableSize.Height);
        foreach (var part in _parts) part.Measure(unlimited);
        _needed = (_label.DesiredSize.Width, WidthOf(_lines), WidthOf(_branches));
        var height = _parts.Max(part => part.DesiredSize.Height);
        if (double.IsInfinity(availableSize.Width))
            return new Size(_needed.Label + ColumnsPanel.Gap + BarMin + _needed.Lines + _needed.Branches, height);

        _label.Measure(new Size(Math.Min(_needed.Label, availableSize.Width), availableSize.Height));
        return new Size(availableSize.Width, height);

        static double WidthOf(TextBlock text) => text.Text.Length == 0 ? 0 : ColumnsPanel.Gap + text.DesiredSize.Width;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        const double gap = ColumnsPanel.Gap;
        var layout = TotalLayout.Fit(finalSize.Width, _needed.Label, gap + BarMin, gap + BarMax, _needed.Lines, _needed.Branches);
        double[] widths = [layout.Label, layout.Bar, layout.Lines, layout.Branches];
        var left = 0d;
        for (var i = 0; i < _parts.Length; i++)
        {
            var before = i == 0 || widths[i] <= 0 ? 0 : gap;
            _parts[i].Visibility = widths[i] > 0 ? Visibility.Visible : Visibility.Hidden;
            _parts[i].Arrange(new Rect(left + before, 0, Math.Max(widths[i] - before, 0), finalSize.Height));
            left += widths[i];
        }
        return finalSize;
    }

    private static TextBlock Text(FontWeight weight) =>
        new() { FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
}
