using System.Windows;
using System.Windows.Controls;
using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.VisualStudio.ToolWindow;

internal enum Column
{
    Name,
    Bar,
    Percent,
    Lines,
    Branches,
}

/// <summary>
/// The columns of the list, which its header and each of its rows lay out for themselves, all in the same way: they have the same width and are told the
/// same <see cref="NeededProperty"/>.
/// </summary>
internal sealed class ColumnsPanel : Panel
{
    /// <summary>The space before each column but the first, which the needed widths include, and after the last.</summary>
    public const double Gap = 12;

    /// <summary>What the columns need. Set once, on what the header and the list are in.</summary>
    public static readonly DependencyProperty NeededProperty = DependencyProperty.RegisterAttached(
        "Needed", typeof(ColumnWidths), typeof(ColumnsPanel),
        new FrameworkPropertyMetadata(new ColumnWidths(0, 0, 0, 0, 0), FrameworkPropertyMetadataOptions.Inherits, OnNeededChanged));

    private readonly List<(UIElement Cell, Column First, Column Last)> _cells = [];

    /// <summary>Puts something in a column.</summary>
    /// <param name="last">The last column it is in, when it is in more than one.</param>
    public void Add(UIElement cell, Column column, Column? last = null)
    {
        _cells.Add((cell, column, last ?? column));
        Children.Add(cell);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var needed = (ColumnWidths)GetValue(NeededProperty);
        var width = double.IsInfinity(availableSize.Width)
            ? needed.Name + needed.Bar + needed.Percent + needed.Lines + needed.Branches + Gap
            : availableSize.Width;
        var layout = ColumnLayout.Fit(width - Gap, needed);
        var height = 0d;
        foreach (var (cell, first, last) in _cells)
        {
            var place = PlaceOf(layout, first, last);
            // Out of the way of the keyboard and of a screen reader too. Hidden is not measured any differently, so nothing is laid out again.
            cell.Visibility = place.Width > 0 ? Visibility.Visible : Visibility.Hidden;
            cell.Measure(new Size(place.Width, availableSize.Height));
            height = Math.Max(height, cell.DesiredSize.Height);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var layout = ColumnLayout.Fit(finalSize.Width - Gap, (ColumnWidths)GetValue(NeededProperty));
        foreach (var (cell, first, last) in _cells)
        {
            var place = PlaceOf(layout, first, last);
            cell.Arrange(new Rect(place.Left, 0, place.Width, finalSize.Height));
        }
        return finalSize;
    }

    private static void OnNeededChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => (d as ColumnsPanel)?.InvalidateMeasure();

    /// <summary>Where the cell of these columns goes, after the space before the first one that is shown.</summary>
    private static (double Left, double Width) PlaceOf(ColumnLayout layout, Column first, Column last)
    {
        var (left, width) = (0d, 0d);
        for (var column = Column.Name; column <= last; column++)
        {
            if (column < first) left += WidthOf(layout, column);
            else width += WidthOf(layout, column);
        }
        var gap = first == Column.Name || width <= 0 ? 0 : Gap;
        return (left + gap, Math.Max(width - gap, 0));
    }

    private static double WidthOf(ColumnLayout layout, Column column) => column switch
    {
        Column.Name => layout.Name,
        Column.Bar => layout.Bar,
        Column.Percent => layout.Percent,
        Column.Lines => layout.Lines,
        _ => layout.Branches,
    };
}
