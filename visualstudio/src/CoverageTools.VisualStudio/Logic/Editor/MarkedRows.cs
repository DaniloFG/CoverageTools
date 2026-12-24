using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Editor;

/// <summary>A row of an editor: a line of the file, a piece of one that is wrapped, or the lines that are folded into one.</summary>
/// <param name="First">Its first line of the file, counting from 1.</param>
/// <param name="Last">Its last one. Before the first when no line of the file is on the row.</param>
/// <param name="TextTop">Where its text starts. Above it there may be room for something else, such as CodeLens.</param>
internal readonly record struct Row(int First, int Last, double Top, double TextTop, double TextBottom, double Bottom);

/// <summary>What is drawn beside rows that follow each other and are marked alike.</summary>
internal readonly record struct Stripe(double Top, double Bottom, LineState State);

/// <summary>The rows that an editor has in sight, and how they are marked. Immutable.</summary>
internal sealed class MarkedRows
{
    private readonly MarkedRow[] _rows;
    private readonly IReadOnlyList<LineStatus> _marks;

    private MarkedRows(MarkedRow[] rows, IReadOnlyList<LineStatus> marks, IReadOnlyList<Stripe> stripes)
    {
        _rows = rows;
        _marks = marks;
        Stripes = stripes;
    }

    public static MarkedRows None { get; } = new([], [], []);

    public IReadOnlyList<Stripe> Stripes { get; }

    /// <param name="rows">From the top down.</param>
    /// <param name="marks">Those of the lines on the rows, in ascending order; it may have others.</param>
    public static MarkedRows Of(IReadOnlyList<Row> rows, IReadOnlyList<LineStatus> marks)
    {
        var marked = new MarkedRow[rows.Count];
        var stripes = new List<Stripe>();
        var first = 0;
        for (var i = 0; i < marked.Length; i++)
        {
            var row = rows[i];
            while (first < marks.Count && marks[first].Line < row.First) first++;
            var end = first;
            while (end < marks.Count && marks[end].Line <= row.Last) end++;
            var state = StateOf(marks, first, end);
            marked[i] = new MarkedRow(row, first, end, state);

            if (state is not { } present) continue;
            if (i > 0 && marked[i - 1].State == present) stripes[stripes.Count - 1] = stripes[stripes.Count - 1] with { Bottom = row.TextBottom };
            else stripes.Add(new Stripe(row.TextTop, row.TextBottom, present));
        }
        return new MarkedRows(marked, marks, stripes);
    }

    /// <summary>
    /// How a row is marked; null when it is not. Folded lines are covered when all of them are, not covered when none of them is, and covered in part
    /// otherwise.
    /// </summary>
    public LineState? StateOf(int row) => _rows[row].State;

    /// <summary>What there is to say of a row; null when it has no mark.</summary>
    public string? TipOf(int row)
    {
        var (shown, first, end, state) = _rows[row];
        if (state is null) return null;
        return shown.First == shown.Last
            ? _marks[first].Description
            : MarkTexts.FoldedLines(shown.First, shown.Last, _marks.Skip(first).Take(end - first).ToArray());
    }

    /// <summary>The index of the row at a height; null when there is none.</summary>
    public int? RowAt(double y)
    {
        for (var i = 0; i < _rows.Length; i++)
            if (y >= _rows[i].Row.Top && y < _rows[i].Row.Bottom) return i;
        return null;
    }

    /// <summary>From where to where a row goes, with the room above it.</summary>
    public (double Top, double Bottom) PlaceOf(int row) => (_rows[row].Row.Top, _rows[row].Row.Bottom);

    private static LineState? StateOf(IReadOnlyList<LineStatus> marks, int first, int end)
    {
        if (first == end) return null;
        for (var i = first + 1; i < end; i++)
            if (marks[i].State != marks[first].State) return LineState.PartiallyCovered;
        return marks[first].State;
    }

    /// <param name="First">Where its marks start.</param>
    /// <param name="End">Where they have ended.</param>
    private readonly record struct MarkedRow(Row Row, int First, int End, LineState? State);
}
