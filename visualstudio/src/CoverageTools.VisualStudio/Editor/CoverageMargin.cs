using System.Windows;
using System.Windows.Media;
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

    public CoverageMargin(IWpfTextView view, LineMarks marks, IEditorFormatMap formats) => throw new NotImplementedException();

    public FrameworkElement VisualElement => throw new NotImplementedException();

    public double MarginSize => throw new NotImplementedException();

    public bool Enabled => throw new NotImplementedException();

    public ITextViewMargin? GetTextViewMargin(string marginName) => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();

    protected override void OnRender(DrawingContext drawingContext) => throw new NotImplementedException();
}
