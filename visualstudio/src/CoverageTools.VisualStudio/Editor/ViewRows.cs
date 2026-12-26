using CoverageTools.VisualStudio.Logic.Editor;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Formatting;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>Which lines of the file a view shows, and where.</summary>
internal static class ViewRows
{
    /// <param name="lines">Lines that the view has now, from the top down.</param>
    /// <returns>A row for each of them, measured from the top of what is in sight.</returns>
    public static MarkedRows Of(ITextView view, LineMarks marks, IList<ITextViewLine> lines)
    {
        var rows = new Row[lines.Count];
        ITextSnapshot? file = null;
        var (first, last) = (int.MaxValue, 0);
        for (var i = 0; i < rows.Length; i++)
        {
            var line = lines[i];
            var (from, to) = (0, -1);
            if (InFile(view, line.Start) is { } start && InFile(view, line.End) is { } end)
            {
                file = start.Snapshot;
                (from, to) = (start.GetContainingLineNumber() + 1, end.GetContainingLineNumber() + 1);
                (first, last) = (Math.Min(first, from), Math.Max(last, to));
            }
            var top = view.ViewportTop;
            rows[i] = new Row(from, to, line.Top - top, line.TextTop - top, line.TextBottom - top, line.Bottom - top);
        }
        return MarkedRows.Of(rows, file is null ? [] : marks.In(file, first, last));
    }

    /// <summary>
    /// The place in the text of the file of one in the text of the view. They are the same text, except where a view puts several together, such as a page
    /// with code in it; what is not of the file has none.
    /// </summary>
    public static SnapshotPoint? InFile(ITextView view, SnapshotPoint point)
    {
        var file = view.TextDataModel.DocumentBuffer;
        return point.Snapshot.TextBuffer == file
            ? point
            : view.BufferGraph.MapDownToBuffer(point, PointTrackingMode.Positive, file, PositionAffinity.Successor);
    }
}
