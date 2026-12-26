using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using CoverageTools.VisualStudio.Logic.Editor;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>
/// The stripe left of the text, in the colour of each line, with a tooltip about the line the mouse is on. It draws only the lines in sight, and takes no
/// room when the file has no marks.
/// </summary>
internal sealed class CoverageMargin : FrameworkElement, IWpfTextViewMargin
{
    public new const string Name = "CoverageTools.Margin";

    private readonly IWpfTextView _view;
    private readonly LineMarks _marks;
    private readonly Failures _failures;
    private readonly MarkBrushes _brushes;
    private MarkedRows _rows = MarkedRows.None;

    /// <summary>Where on the margin the mouse is; null when it is elsewhere, or when nobody wants a tooltip where it is.</summary>
    private Point? _mouse;

    /// <summary>How large what is drawn now is, against the text.</summary>
    private double _scale = 1;

    public CoverageMargin(IWpfTextView view, LineMarks marks, IEditorFormatMap formats, Failures failures)
    {
        _view = view;
        _marks = marks;
        _failures = failures;
        _brushes = new MarkBrushes(formats, 1, failures);
        Tip = new MarkTip(this, failures);
        ClipToBounds = true;
        // Wherever the margin itself is, every bar has the same whole number of pixels.
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        AutomationProperties.SetAutomationId(this, AutomationIds.Margin);

        _brushes.Changed += OnBrushesChanged;
        view.LayoutChanged += OnLayoutChanged;
        view.ZoomLevelChanged += OnZoomLevelChanged;
        marks.Changed += OnMarksChanged;
        IsVisibleChanged += OnIsVisibleChanged;
        Refresh();
    }

    public FrameworkElement VisualElement => this;

    public double MarginSize => ActualWidth;

    public bool Enabled => true;

    internal MarkTip Tip { get; }

    private double ZoomOfText => _view.ZoomLevel / 100;

    public ITextViewMargin? GetTextViewMargin(string marginName) => string.Equals(marginName, Name, StringComparison.OrdinalIgnoreCase) ? this : null;

    public void Dispose()
    {
        Tip.Close();
        _brushes.Dispose();
        _view.LayoutChanged -= OnLayoutChanged;
        _view.ZoomLevelChanged -= OnZoomLevelChanged;
        _marks.Changed -= OnMarksChanged;
    }

    /// <summary>What a screen reader says, asked only when there is one.</summary>
    internal string Describe()
    {
        try
        {
            return _marks.AreShown ? MarkTexts.MarginName(_marks.In(_view.TextDataModel.DocumentBuffer.CurrentSnapshot)) : "";
        }
        catch (Exception error)
        {
            _failures.Report("Could not describe the coverage margin", error);
            return "";
        }
    }

    /// <summary>The mouse is at a place of the margin.</summary>
    internal void PointAt(Point place)
    {
        _mouse = place;
        try
        {
            if (_rows.RowAt(place.Y / _scale) is { } row)
            {
                var (top, bottom) = _rows.PlaceOf(row);
                Tip.MoveTo(_rows.TipOf(row), new Rect(0, top * _scale, ActualWidth, (bottom - top) * _scale));
            }
            else
            {
                Tip.Close();
            }
        }
        catch (Exception error)
        {
            _failures.Report("Could not find the line under the mouse", error);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        try
        {
            return new Size(MarkShapes.MarginWidth * ScaleNow(), 0);
        }
        catch (Exception error)
        {
            _failures.Report("Could not measure the coverage margin", error);
            return new Size(MarkShapes.MarginWidth, 0);
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        try
        {
            // The mouse is seen where nothing is drawn too, as in the middle of an empty bar.
            drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            _scale = ScaleNow();
            // What is around the margin may have a part of the zoom.
            var pixels = VisualTreeHelper.GetDpi(this).PixelsPerDip * ZoomOfText / _scale;
            foreach (var stripe in _rows.Stripes)
                foreach (var box in MarkShapes.Of(stripe, _scale, pixels))
                    drawingContext.DrawRectangle(_brushes[stripe.State], null, new Rect(new Point(box.Left, box.Top), new Point(box.Right, box.Bottom)));
        }
        catch (Exception error)
        {
            _failures.Report("Could not draw the coverage margin", error);
        }
    }

    /// <summary>The window went to another screen, with pixels of another size.</summary>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    // A plain FrameworkElement has none, and then the margin does not exist for UI Automation.
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        PointAt(e.GetPosition(this));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        PointAtNothing();
    }

    /// <summary>The click is not taken: it selects the line, as anywhere left of the text.</summary>
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        PointAtNothing();
    }

    private void PointAtNothing()
    {
        _mouse = null;
        Tip.Close();
    }

    private void OnLayoutChanged(object sender, TextViewLayoutChangedEventArgs e)
    {
        // Who types looks at the text, and the tooltip is over it.
        if (e.NewSnapshot != e.OldSnapshot) PointAtNothing();
        Refresh();
    }

    private void OnMarksChanged(object sender, EventArgs e) => Refresh();

    private void OnBrushesChanged(object sender, EventArgs e) => InvalidateVisual();

    private void OnZoomLevelChanged(object sender, ZoomLevelChangedEventArgs e)
    {
        PointAtNothing();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => PointAtNothing();

    /// <summary>Looks at what is in sight, and draws only when that looks different.</summary>
    private void Refresh()
    {
        var rows = MarkedRows.None;
        try
        {
            var isShown = _marks.AreShown;
            Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;
            // In the middle of a layout there are no lines; LayoutChanged comes after it.
            if (isShown && !_view.IsClosed && !_view.InLayout && _view.TextViewLines is { } lines) rows = ViewRows.Of(_view, _marks, lines);
        }
        catch (Exception error)
        {
            _failures.Report("Could not mark the lines in sight", error);
        }
        var looksTheSame = rows.Stripes.SequenceEqual(_rows.Stripes);
        _rows = rows;
        if (!looksTheSame) InvalidateVisual();
        // Another line may be under the mouse now, and WPF is silent while the mouse itself rests.
        if (_mouse is { } place) PointAt(place);
    }

    /// <summary>
    /// How large the margin has to draw what is 1 in the text, for the lines to be side by side. The text is zoomed by a transform of its element. If what
    /// is around the margin has one too, that much is done there.
    /// </summary>
    private double ScaleNow()
    {
        var scale = ZoomOfText;
        var parent = VisualTreeHelper.GetParent(this) as Visual;
        while (parent is not null && !parent.IsAncestorOf(_view.VisualElement))
        {
            if (parent is FrameworkElement { LayoutTransform: { } transform }) scale /= transform.Value.M22;
            parent = VisualTreeHelper.GetParent(parent) as Visual;
        }
        return scale;
    }

    private sealed class Peer(CoverageMargin margin) : FrameworkElementAutomationPeer(margin)
    {
        protected override string GetClassNameCore() => nameof(CoverageMargin);

        protected override string GetNameCore() => margin.Describe();
    }
}
