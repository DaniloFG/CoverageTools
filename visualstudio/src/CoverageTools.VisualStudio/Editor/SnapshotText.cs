using CoverageTools.VisualStudio.Logic.Editor;
using Microsoft.VisualStudio.Text;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>A version of the text of a document. Any thread.</summary>
internal sealed class SnapshotText(ITextSnapshot snapshot) : IMarkedText<ITrackingSpan>
{
    public int Number => snapshot.Version.VersionNumber;

    public int Repeats => snapshot.Version.ReiteratedVersionNumber;

    public int LineCount => snapshot.LineCount;

    public TextLine Line(int line)
    {
        var found = snapshot.GetLineFromLineNumber(line - 1);
        return new TextLine(found.Start.Position, found.GetText(), found.LineBreakLength);
    }

    public int StartOf(int line) => snapshot.GetLineFromLineNumber(line - 1).Start.Position;

    public int LineAt(int position) => snapshot.GetLineNumberFromPosition(position) + 1;

    public bool IsBlankLine(TextPiece piece)
    {
        if (!IsStartOfLine(piece.Start) || (piece.End != snapshot.Length && !IsStartOfLine(piece.End))) return false;
        for (var position = piece.Start; position < piece.End; position++)
            if (!char.IsWhiteSpace(snapshot[position])) return false;
        return true;
    }

    public ITrackingSpan Hold(TextPiece piece) =>
        snapshot.CreateTrackingSpan(piece.Start, piece.Length, SpanTrackingMode.EdgeExclusive, TrackingFidelityMode.UndoRedo);

    public TextPiece Find(ITrackingSpan hold)
    {
        var span = hold.GetSpan(snapshot).Span;
        return new TextPiece(span.Start, span.Length);
    }

    private bool IsStartOfLine(int position) => snapshot.GetLineFromPosition(position).Start.Position == position;
}
