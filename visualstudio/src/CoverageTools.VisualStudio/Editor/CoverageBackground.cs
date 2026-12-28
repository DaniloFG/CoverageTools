using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using CoverageTools.VisualStudio.Logic.Editor;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Formatting;
using Microsoft.VisualStudio.Utilities;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>The background of the marked lines, behind the text and the selection, when the option for it is on.</summary>
[Export(typeof(IWpfTextViewCreationListener))]
[ContentType("text")]
[TextViewRole(PredefinedTextViewRoles.PrimaryDocument)]
[method: ImportingConstructor]
internal sealed class CoverageBackground(MarkedDocuments documents, IEditorFormatMapService formatMaps) : IWpfTextViewCreationListener
{
    public const string LayerName = "CoverageTools.Background";

    /// <summary>Only its attributes are read. What comes before another layer is behind it.</summary>
    [Export(typeof(AdornmentLayerDefinition))]
    [Name(LayerName)]
    [Order(Before = PredefinedAdornmentLayers.BlockStructure)]
    [Order(Before = PredefinedAdornmentLayers.CurrentLineHighlighter)]
    [Order(Before = PredefinedAdornmentLayers.Selection)]
    [Order(Before = PredefinedAdornmentLayers.Text)]
    [Order(Before = PredefinedAdornmentLayers.TextMarker)]
    public AdornmentLayerDefinition? Layer => null;

    public void TextViewCreated(IWpfTextView textView)
    {
        try
        {
            if (documents.In(textView) is { } marks) _ = new Painter(textView, marks, formatMaps.GetEditorFormatMap(textView), documents.Failures);
        }
        catch (Exception error)
        {
            documents.Failures.Report("Could not add the background of the coverage marks", error);
        }
    }

    /// <summary>Paints the lines of one view, until that is closed.</summary>
    private sealed class Painter
    {
        private readonly IWpfTextView _view;
        private readonly LineMarks _marks;
        private readonly Failures _failures;
        private readonly MarkBrushes _brushes;
        private readonly IAdornmentLayer _layer;

        public Painter(IWpfTextView view, LineMarks marks, IEditorFormatMap formats, Failures failures)
        {
            _view = view;
            _marks = marks;
            _failures = failures;
            _layer = view.GetAdornmentLayer(LayerName);
            _brushes = new MarkBrushes(formats, MarkColors.BackgroundOpacity, failures);

            _brushes.Changed += OnLookChanged;
            view.LayoutChanged += OnLayoutChanged;
            view.Closed += OnClosed;
            marks.Changed += OnLookChanged;
        }

        private void OnClosed(object sender, EventArgs e)
        {
            _brushes.Dispose();
            _view.LayoutChanged -= OnLayoutChanged;
            _view.Closed -= OnClosed;
            _marks.Changed -= OnLookChanged;
        }

        /// <summary>Lines that are not new keep their background, which the editor moves with them.</summary>
        private void OnLayoutChanged(object sender, TextViewLayoutChangedEventArgs e)
        {
            try
            {
                if (!_marks.AreBackgroundsShown) return;
                if (e.HorizontalTranslation || e.OldViewState.ViewportWidth != e.NewViewState.ViewportWidth)
                    foreach (var element in _layer.Elements) Stretch((FrameworkElement)element.Adornment);
                Paint(e.NewOrReformattedLines);
            }
            catch (Exception error)
            {
                _failures.Report("Could not draw the background of the coverage marks", error);
            }
        }

        private void OnLookChanged(object sender, EventArgs e)
        {
            try
            {
                _layer.RemoveAllAdornments();
                if (_marks.AreBackgroundsShown && !_view.IsClosed && !_view.InLayout && _view.TextViewLines is { } lines) Paint(lines);
            }
            catch (Exception error)
            {
                _failures.Report("Could not draw the background of the coverage marks", error);
            }
        }

        private void Paint(IList<ITextViewLine> lines)
        {
            var rows = ViewRows.Of(_view, _marks, lines);
            for (var i = 0; i < lines.Count; i++)
            {
                if (rows.StateOf(i) is not { } state) continue;
                var background = new Rectangle { Fill = _brushes[state], Height = lines[i].TextHeight, IsHitTestVisible = false, SnapsToDevicePixels = true };
                Canvas.SetTop(background, lines[i].TextTop);
                Stretch(background);
                _layer.AddAdornment(lines[i].Extent, null, background);
            }
        }

        /// <summary>From side to side of what is in sight, however far that is scrolled.</summary>
        private void Stretch(FrameworkElement background)
        {
            Canvas.SetLeft(background, _view.ViewportLeft);
            background.Width = _view.ViewportWidth;
        }
    }
}
