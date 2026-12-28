using System.Windows.Media;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Editor;
using Microsoft.VisualStudio.Text.Classification;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>The brushes of the marks, in the colours that Fonts and Colors has for them now.</summary>
/// <remarks>On the UI thread. What it listens to outlives every view, so it is disposed of with the view.</remarks>
internal sealed class MarkBrushes : IDisposable
{
    private static readonly LineState[] States = [LineState.Covered, LineState.PartiallyCovered, LineState.NotCovered];

    private readonly IEditorFormatMap _formats;
    private readonly double _opacity;
    private readonly Failures _failures;
    private readonly Dictionary<LineState, SolidColorBrush> _brushes = [];

    public MarkBrushes(IEditorFormatMap formats, double opacity, Failures failures)
    {
        _formats = formats;
        _opacity = opacity;
        _failures = failures;
        Refresh();
        _formats.FormatMappingChanged += OnFormatMappingChanged;
    }

    /// <summary>The user chose another colour, or another theme.</summary>
    public event EventHandler? Changed;

    public Brush this[LineState state] => _brushes[state];

    public void Dispose() => _formats.FormatMappingChanged -= OnFormatMappingChanged;

    private void OnFormatMappingChanged(object sender, FormatItemsEventArgs e)
    {
        try
        {
            if (Refresh()) Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception error)
        {
            _failures.Report("Could not read the colours of the coverage marks", error);
        }
    }

    /// <summary>Whether a colour is another one.</summary>
    private bool Refresh()
    {
        var isOther = false;
        foreach (var state in States)
        {
            var color = ColorOf(state);
            if (_brushes.TryGetValue(state, out var known) && known.Color == color) continue;
            var brush = new SolidColorBrush(color) { Opacity = _opacity };
            brush.Freeze();
            _brushes[state] = brush;
            isOther = true;
        }
        return isOther;
    }

    private Color ColorOf(LineState state)
    {
        var properties = _formats.GetProperties(CoverageFormats.NameOf(state));
        return (properties[EditorFormatDefinition.BackgroundBrushId] as SolidColorBrush)?.Color
            ?? properties[EditorFormatDefinition.BackgroundColorId] as Color?
            ?? CoverageFormats.DefaultOf(state);
    }
}
