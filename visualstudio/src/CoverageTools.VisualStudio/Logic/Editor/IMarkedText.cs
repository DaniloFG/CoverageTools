namespace CoverageTools.VisualStudio.Logic.Editor;

/// <summary>A piece of a text, from one position to another.</summary>
internal readonly record struct TextPiece(int Start, int Length)
{
    public int End => Start + Length;
}

/// <param name="Text">Without the line break.</param>
internal readonly record struct TextLine(int Start, string Text, int BreakLength);

/// <summary>A text as it was at one moment, and what holds on to pieces of it while it is edited. Lines count from 1.</summary>
/// <typeparam name="THold">What holds on to a piece: a tracking span.</typeparam>
internal interface IMarkedText<THold>
{
    /// <summary>Grows with each edit.</summary>
    int Number { get; }

    /// <summary>The number of the first text that this one is again, by undoing or redoing; its own when it is a new one.</summary>
    int Repeats { get; }

    /// <summary>At least one.</summary>
    int LineCount { get; }

    TextLine Line(int line);

    int StartOf(int line);

    int LineAt(int position);

    /// <summary>Whether a piece is one whole line or more, up to where the next one starts or the text ends, and nothing is on them.</summary>
    bool IsBlankLine(TextPiece piece);

    /// <summary>
    /// Holds on to a piece that is not empty. What is typed at an edge of it does not become part of it, and undoing an edit gives it back what the edit took.
    /// </summary>
    THold Hold(TextPiece piece);

    /// <summary>Where what is left of a piece is in this text. When nothing is, an empty piece, at a place that is in order with those of the others.</summary>
    TextPiece Find(THold hold);
}
