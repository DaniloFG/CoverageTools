using System.Windows;
using System.Windows.Controls;
using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>The totals and the filter, in a line where they fit and in two where they do not.</summary>
internal sealed class TopPanel : Panel
{
    private const double Space = 4;
    private const double FilterMin = 120;
    private const double FilterMax = 300;

    private readonly UIElement _total;
    private readonly UIElement _filter;
    private TopLayout _layout;

    public TopPanel(UIElement total, UIElement filter)
    {
        (_total, _filter) = (total, filter);
        Children.Add(total);
        Children.Add(filter);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _total.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        var total = _total.DesiredSize.Width;
        var width = double.IsInfinity(availableSize.Width) ? total + ColumnsPanel.Gap + FilterMax : availableSize.Width;
        _layout = TopLayout.Fit(width, total > 0 ? total + ColumnsPanel.Gap : 0, FilterMin, FilterMax);
        _total.Measure(new Size(TotalWidth, availableSize.Height));
        _filter.Measure(new Size(_layout.Filter, availableSize.Height));
        return new Size(width, _layout.IsOneLine
            ? Math.Max(_total.DesiredSize.Height, _filter.DesiredSize.Height)
            : _total.DesiredSize.Height + Space + _filter.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_layout.IsOneLine)
        {
            _total.Arrange(new Rect(0, 0, TotalWidth, finalSize.Height));
            _filter.Arrange(new Rect(Math.Max(finalSize.Width - _layout.Filter, 0), 0, _layout.Filter, finalSize.Height));
        }
        else
        {
            var height = _total.DesiredSize.Height;
            _total.Arrange(new Rect(0, 0, TotalWidth, height));
            _filter.Arrange(new Rect(0, height + Space, _layout.Filter, Math.Max(finalSize.Height - height - Space, 0)));
        }
        return finalSize;
    }

    /// <summary>Without the space between the two, when they share a line.</summary>
    private double TotalWidth => _layout.IsOneLine ? Math.Max(_layout.Total - ColumnsPanel.Gap, 0) : _layout.Total;
}
