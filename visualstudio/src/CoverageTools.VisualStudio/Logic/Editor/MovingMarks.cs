using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Editor;

/// <summary>
/// The marks of a file, which go where their lines go. Each holds on to the code of its line, from the first character that is not blank to the last:
/// it is on the line where what is left of it begins, and goes away with the last of it. So a line that is edited keeps its mark, one that is split
/// leaves it to its first half, and one written above, below or in the place of another has none. The mark of a blank line lasts while it is blank.
/// </summary>
/// <remarks>Immutable; any thread.</remarks>
internal sealed class MovingMarks<THold>
{
    private readonly Mark[] _marks;

    private MovingMarks(Mark[] marks)
    {
        _marks = marks;
        HasUncovered = Array.Exists(marks, mark => mark.Status.State == LineState.NotCovered);
    }

    public static MovingMarks<THold> None { get; } = new([]);

    public bool IsEmpty => _marks.Length == 0;

    /// <summary>Whether a line that did not run was marked. Asked often, so it does not look whether that line is still there.</summary>
    public bool HasUncovered { get; }

    /// <summary>Puts each mark at the line of the text that it is about. Those past its end are left out.</summary>
    /// <param name="lines">In ascending order of line.</param>
    public static MovingMarks<THold> Put(IReadOnlyList<LineStatus> lines, IMarkedText<THold> text)
    {
        var marks = new List<Mark>(lines.Count);
        foreach (var status in lines)
        {
            if (status.Line < 1) continue;
            if (status.Line > text.LineCount) break;
            var line = text.Line(status.Line);
            var code = CodeOf(line);
            var isBlank = code.Length == 0;
            var held = isBlank ? new TextPiece(line.Start, line.Text.Length + line.BreakLength) : code;
            if (held.Length > 0) marks.Add(new Mark(status, isBlank, text.Hold(held)));
        }
        return new MovingMarks<THold>(marks.ToArray());
    }

    /// <summary>Every mark, with the number its line has in <paramref name="text"/>, in ascending order.</summary>
    public IReadOnlyList<LineStatus> In(IMarkedText<THold> text) => In(text, 1, text.LineCount);

    /// <summary>Those of the lines from <paramref name="first"/> to <paramref name="last"/>, without looking at the others.</summary>
    public IReadOnlyList<LineStatus> In(IMarkedText<THold> text, int first, int last)
    {
        var lines = new List<LineStatus>();
        if (first > last || first > text.LineCount) return lines;
        for (var i = FirstFrom(text.StartOf(first), text, 0); i < _marks.Length; i++)
        {
            var piece = text.Find(_marks[i].Hold);
            var line = text.LineAt(piece.Start);
            if (line > last) break;
            if (piece.Length == 0)
            {
                // The marks of lines deleted together are all here, however many they were; one that was not may start here too, after them.
                i = Math.Max(i, FirstFrom(piece.Start + 1, text, i) - 2);
                continue;
            }
            if (_marks[i].IsBlank && !text.IsBlankLine(piece)) continue;
            var status = _marks[i].Status with { Line = line };
            if (lines.Count > 0 && lines[lines.Count - 1].Line == line) lines[lines.Count - 1] = Joined(lines[lines.Count - 1], status);
            else lines.Add(status);
        }
        return lines;
    }

    private static TextPiece CodeOf(TextLine line)
    {
        var (first, end) = (0, line.Text.Length);
        while (first < end && char.IsWhiteSpace(line.Text[first])) first++;
        while (end > first && char.IsWhiteSpace(line.Text[end - 1])) end--;
        return new TextPiece(line.Start + first, end - first);
    }

    /// <summary>What the coverage would say of one line with the code of both.</summary>
    private static LineStatus Joined(LineStatus one, LineStatus other)
    {
        var hits = Math.Max(one.Hits, other.Hits);
        var covered = one.CoveredBranches + other.CoveredBranches;
        var total = one.TotalBranches + other.TotalBranches;
        var state = hits == 0 ? LineState.NotCovered : covered < total ? LineState.PartiallyCovered : LineState.Covered;
        return new LineStatus(one.Line, state, hits, covered, total);
    }

    /// <summary>The first mark, from <paramref name="low"/> on, that starts at a position or after it. Editing never changes their order.</summary>
    private int FirstFrom(int position, IMarkedText<THold> text, int low)
    {
        var high = _marks.Length;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (text.Find(_marks[middle].Hold).Start < position) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    private readonly record struct Mark(LineStatus Status, bool IsBlank, THold Hold);
}
