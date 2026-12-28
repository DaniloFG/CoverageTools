using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Formatting;
using Microsoft.VisualStudio.Text.Projection;
using Moq;

namespace CoverageTools.VisualStudio.Tests.Editor;

/// <summary>An editor of a document, as much of one as the editor parts ask for. It shows what the test tells it to, in rows of 10.</summary>
internal sealed class FakeView
{
    private readonly FakeDocument _shown;
    private readonly Mock<IWpfTextView> _view = new(MockBehavior.Strict);
    private readonly Mock<IBufferGraph> _graph = new(MockBehavior.Strict);
    private ITextViewLine[]? _lines;
    private ViewState? _state;
    private double _zoom = 100;

    /// <param name="document">The file.</param>
    /// <param name="shown">Where the text in sight comes from, when there is more in it than the file, as in a page with code in it.</param>
    public FakeView(FakeDocument document, FakeDocument? shown = null)
    {
        _shown = shown ?? document;
        var data = new Mock<ITextDataModel>(MockBehavior.Strict);
        data.SetupGet(model => model.DocumentBuffer).Returns(document.Buffer);
        _view.SetupGet(view => view.TextDataModel).Returns(data.Object);
        _view.SetupGet(view => view.TextSnapshot).Returns(() => _shown.Now);
        _view.SetupGet(view => view.VisualSnapshot).Returns(() => _shown.Now);
        _view.SetupGet(view => view.VisualElement).Returns(Element);
        _view.SetupGet(view => view.BufferGraph).Returns(_graph.Object);
        _view.SetupGet(view => view.ZoomLevel).Returns(() => _zoom);
        _view.SetupGet(view => view.IsClosed).Returns(() => IsClosed);
        _view.SetupGet(view => view.InLayout).Returns(false);
        _view.SetupGet(view => view.ViewportTop).Returns(() => Top);
        _view.SetupGet(view => view.ViewportLeft).Returns(() => Left);
        _view.SetupGet(view => view.ViewportWidth).Returns(() => Width);
        _view.SetupGet(view => view.ViewportHeight).Returns(100);
        _view.SetupGet(view => view.TextViewLines).Returns(() => _lines is null ? null! : Collection(_lines));
        _view.Setup(view => view.GetAdornmentLayer("CoverageTools.Background")).Returns(Layer);
        SetUpCaret();
        SetUpGraph(document);
    }

    public IWpfTextView View => _view.Object;

    /// <summary>For what only some tests ask for.</summary>
    public Mock<IWpfTextView> Mock => _view;

    public FakeLayer Layer { get; } = new();

    public Border Element { get; } = new() { Focusable = true };

    /// <summary>Where the caret is, in the text in sight.</summary>
    public int Caret { get; set; }

    public bool HasSelection { get; set; } = true;

    /// <summary>What was scrolled to, if anything was.</summary>
    public Span? ScrolledTo { get; private set; }

    public bool IsClosed { get; private set; }

    public double Top { get; private set; }

    public double Left { get; private set; }

    public double Width { get; private set; } = 200;

    /// <summary>
    /// Shows rows from the top down: <c>3</c> is a line of the file, <c>^3</c> has 6 more above it, and <c>3:5</c> has the lines from 3 to 5 folded into it.
    /// </summary>
    /// <param name="rows">All that is in sight.</param>
    /// <param name="fresh">Those that were not there before or changed; all of them when it is left out.</param>
    /// <param name="top">How far the text is scrolled down.</param>
    public void Show(string rows, string? fresh = null, double top = 0, double left = 0, double width = 200)
    {
        (Top, Left, Width) = (top, left, width);
        var isFresh = (fresh ?? rows).Split([' '], StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var next = top;
        var lines = rows.Split(' ').Select(row => (Row: row, Line: Line(row, ref next))).ToArray();
        _lines = lines.Select(line => line.Line).ToArray();
        var (ofFresh, others) = (
            lines.Where(line => isFresh.Contains(line.Row)).Select(line => line.Line).ToArray(),
            lines.Where(line => !isFresh.Contains(line.Row)).Select(line => line.Line).ToArray());
        Layer.OnLayout(ofFresh, _lines);
        var (before, now) = (_state, new ViewState(View));
        _state = now;
        _view.Raise(view => view.LayoutChanged += null, new TextViewLayoutChangedEventArgs(before ?? now, now, ofFresh, others));
    }

    public void Zoom(double level)
    {
        _zoom = level;
        _view.Raise(view => view.ZoomLevelChanged += null, new ZoomLevelChangedEventArgs(level, new ScaleTransform(level / 100, level / 100)));
    }

    public void Focus() => _view.Raise(view => view.GotAggregateFocus += null, EventArgs.Empty);

    public void Close()
    {
        IsClosed = true;
        _view.Raise(view => view.Closed += null, EventArgs.Empty);
    }

    private ITextViewLine Line(string row, ref double top)
    {
        var numbers = row.TrimStart('^').Split(':').Select(line => int.Parse(line, CultureInfo.InvariantCulture) - 1).ToArray();
        var (first, last) = (_shown.Now.GetLineFromLineNumber(numbers[0]), _shown.Now.GetLineFromLineNumber(numbers[numbers.Length - 1]));
        var textTop = row[0] == '^' ? top + 6 : top;
        var line = new Mock<ITextViewLine>(MockBehavior.Strict);
        line.SetupGet(l => l.Start).Returns(first.Start);
        line.SetupGet(l => l.End).Returns(last.End);
        line.SetupGet(l => l.Extent).Returns(new SnapshotSpan(first.Start, last.End));
        line.SetupGet(l => l.Top).Returns(top);
        line.SetupGet(l => l.TextTop).Returns(textTop);
        line.SetupGet(l => l.TextHeight).Returns(10);
        line.SetupGet(l => l.TextBottom).Returns(textTop + 10);
        line.SetupGet(l => l.Bottom).Returns(textTop + 10);
        top = textTop + 10;
        return line.Object;
    }

    private void SetUpCaret()
    {
        var caret = new Mock<ITextCaret>(MockBehavior.Strict);
        caret.SetupGet(c => c.Position).Returns(() => PositionOf(Caret));
        caret.Setup(c => c.MoveTo(It.IsAny<SnapshotPoint>())).Returns((SnapshotPoint point) => PositionOf(Caret = point.Position));
        _view.SetupGet(view => view.Caret).Returns(caret.Object);

        var selection = new Mock<ITextSelection>(MockBehavior.Strict);
        selection.Setup(s => s.Clear()).Callback(() => HasSelection = false);
        _view.SetupGet(view => view.Selection).Returns(selection.Object);

        var scroller = new Mock<IViewScroller>(MockBehavior.Strict);
        scroller.Setup(s => s.EnsureSpanVisible(It.IsAny<SnapshotSpan>(), EnsureSpanVisibleOptions.None))
            .Callback((SnapshotSpan span, EnsureSpanVisibleOptions _) => ScrolledTo = span.Span);
        _view.SetupGet(view => view.ViewScroller).Returns(scroller.Object);

        CaretPosition PositionOf(int position) =>
            new(new VirtualSnapshotPoint(new SnapshotPoint(_shown.Now, position)), Moq.Mock.Of<IMappingPoint>(), PositionAffinity.Successor);
    }

    /// <summary>The text of the file is somewhere in the text in sight.</summary>
    private void SetUpGraph(FakeDocument file)
    {
        const PointTrackingMode tracking = PointTrackingMode.Positive;
        const PositionAffinity affinity = PositionAffinity.Successor;
        _graph.Setup(graph => graph.MapUpToSnapshot(It.IsAny<SnapshotPoint>(), tracking, affinity, It.IsAny<ITextSnapshot>()))
            .Returns((SnapshotPoint point, PointTrackingMode _, PositionAffinity _, ITextSnapshot snapshot) =>
                new SnapshotPoint(snapshot, StartOfFile() + point.Position));
        _graph.Setup(graph => graph.MapDownToBuffer(It.IsAny<SnapshotPoint>(), tracking, file.Buffer, affinity))
            .Returns((SnapshotPoint point, PointTrackingMode _, ITextBuffer _, PositionAffinity _) =>
            {
                var position = point.Position - StartOfFile();
                return position < 0 || position > file.Text.Length ? null : new SnapshotPoint(file.Now, position);
            });

        int StartOfFile() => _shown.Text.IndexOf(file.Text, StringComparison.Ordinal);
    }

    /// <summary>Whether nobody listens to it any more.</summary>
    public bool IsForgotten => Handlers("add_") == Handlers("remove_");

    private int Handlers(string accessor) => _view.Invocations.Count(call => call.Method.Name.StartsWith(accessor, StringComparison.Ordinal));

    private static IWpfTextViewLineCollection Collection(ITextViewLine[] lines)
    {
        var collection = new Mock<IWpfTextViewLineCollection>(MockBehavior.Strict);
        collection.As<ICollection<ITextViewLine>>().SetupGet(c => c.Count).Returns(lines.Length);
        collection.As<IList<ITextViewLine>>().Setup(c => c[It.IsAny<int>()]).Returns((int i) => lines[i]);
        return collection.Object;
    }
}

/// <summary>Where a view has what is drawn behind its text. As the one of the editor, it loses what is on a line that is formatted again or leaves.</summary>
internal sealed class FakeLayer : IAdornmentLayer
{
    private readonly List<Element> _elements = [];

    /// <summary>How many were ever added.</summary>
    public int Added { get; private set; }

    public IWpfTextView TextView => throw new NotSupportedException();

    public bool IsEmpty => _elements.Count == 0;

    public double Opacity { get; set; } = 1;

    public ReadOnlyCollection<IAdornmentLayerElement> Elements => new(_elements.ToArray<IAdornmentLayerElement>());

    /// <summary>What is there, from the top down: from where to where, and the colour.</summary>
    public override string ToString() => string.Join(" ", _elements
        .Select(element => (FrameworkElement)element.Adornment)
        .Select(shape => (Top: Canvas.GetTop(shape), Shape: (System.Windows.Shapes.Rectangle)shape))
        .OrderBy(shape => shape.Top)
        .Select(shape => FormattableString.Invariant($"{shape.Top}-{shape.Top + shape.Shape.Height}:{((SolidColorBrush)shape.Shape.Fill).Color}")));

    public void OnLayout(ITextViewLine[] formatted, ITextViewLine[] inSight) => _elements.RemoveAll(element =>
        formatted.Any(line => IsOn(line, element)) || !inSight.Any(line => IsOn(line, element)));

    public bool AddAdornment(SnapshotSpan visualSpan, object tag, UIElement adornment)
    {
        _elements.Add(new Element(visualSpan, adornment));
        Added++;
        return true;
    }

    public void RemoveAllAdornments() => _elements.Clear();

    public bool AddAdornment(
        AdornmentPositioningBehavior behavior, SnapshotSpan? visualSpan, object tag, UIElement adornment, AdornmentRemovedCallback removedCallback) =>
        throw new NotSupportedException();

    public void RemoveAdornment(UIElement adornment) => throw new NotSupportedException();

    public void RemoveAdornmentsByTag(object tag) => throw new NotSupportedException();

    public void RemoveAdornmentsByVisualSpan(SnapshotSpan visualSpan) => throw new NotSupportedException();

    public void RemoveMatchingAdornments(Predicate<IAdornmentLayerElement> match) => throw new NotSupportedException();

    public void RemoveMatchingAdornments(SnapshotSpan visualSpan, Predicate<IAdornmentLayerElement> match) => throw new NotSupportedException();

    private static bool IsOn(ITextViewLine line, Element element) =>
        element.VisualSpan!.Value.Start.Position <= line.End.Position && element.VisualSpan.Value.End.Position >= line.Start.Position;

    private sealed class Element(SnapshotSpan span, UIElement adornment) : IAdornmentLayerElement
    {
        public SnapshotSpan? VisualSpan => span;

        public AdornmentPositioningBehavior Behavior => AdornmentPositioningBehavior.TextRelative;

        public UIElement Adornment => adornment;

        public object Tag => throw new NotSupportedException();

        public AdornmentRemovedCallback RemovedCallback => throw new NotSupportedException();
    }
}
