using CoverageTools.VisualStudio.Logic.Editor;

namespace CoverageTools.Core.Tests.Logic.Editor;

/// <summary>
/// A text that is edited, by the rules of the editor of Visual Studio. Each edit makes a version. What is typed at an edge of a piece that is held is
/// not part of it, and in the version that an undo makes, a piece is where it was in the version that it goes back to.
/// </summary>
internal sealed class EditedText
{
    private readonly List<Version> _versions = [];
    private readonly Stack<Version> _undo = [];
    private readonly Stack<Version> _redo = [];
    private readonly Thread _thread = Thread.CurrentThread;
    private int _findsElsewhere;

    public EditedText(string text) => _versions.Add(new Version(this, 0, text, default, 0));

    public Version Now => _versions[^1];

    /// <summary>How often a piece was looked for, on the thread that made the text.</summary>
    public int Finds { get; private set; }

    /// <summary>The same on other threads.</summary>
    public int FindsElsewhere => Volatile.Read(ref _findsElsewhere);

    /// <summary>Types at the caret, which is the <c>|</c> of a place in the text: <c>a();|</c>.</summary>
    public void Type(string place, string typed) => Edit(Caret(place), 0, typed);

    /// <summary>Presses Delete at the caret, once.</summary>
    public void DeleteAt(string place) => Edit(Caret(place), 1, "");

    /// <summary>Selects a piece of the text and puts another one in its place.</summary>
    public void Replace(string old, string text) => Edit(Find(old), old.Length, text);

    public void Delete(string old) => Replace(old, "");

    public void Edit(int start, int length, string text)
    {
        _undo.Push(Now);
        Add(new Change(start, length, text.Length), text, Now.Number + 1);
    }

    public void Undo()
    {
        var before = _undo.Pop();
        var after = _versions[before.Number + 1];
        var (start, oldLength, newLength) = after.Change;
        _redo.Push(after);
        Add(new Change(start, newLength, oldLength), before.Text.Substring(start, oldLength), before.Repeats);
    }

    /// <summary>Right after an undo.</summary>
    public void Redo()
    {
        var after = _redo.Pop();
        _undo.Push(Now);
        Add(after.Change, after.Text.Substring(after.Change.Start, after.Change.NewLength), after.Repeats);
    }

    private void Add(Change change, string text, int repeats) =>
        _versions.Add(new Version(
            this, _versions.Count, Now.Text.Remove(change.Start, change.OldLength).Insert(change.Start, text), change, repeats));

    private int Caret(string place)
    {
        var caret = place.IndexOf('|');
        return Find(place.Remove(caret, 1)) + caret;
    }

    private int Find(string piece)
    {
        var at = Now.Text.IndexOf(piece, StringComparison.Ordinal);
        Assert.True(at >= 0, $"\"{piece}\" is not in \"{Now.Text}\".");
        Assert.True(Now.Text.IndexOf(piece, at + 1, StringComparison.Ordinal) < 0, $"\"{piece}\" is more than once in \"{Now.Text}\".");
        return at;
    }

    internal readonly record struct Change(int Start, int OldLength, int NewLength);

    internal sealed record Held(int Since, TextPiece Piece);

    /// <param name="change">What made it out of the version before.</param>
    /// <param name="repeats">The oldest version that it is the same as, by undoing.</param>
    internal sealed class Version(EditedText owner, int number, string text, Change change, int repeats) : IMarkedText<Held>
    {
        private readonly int[] _starts = StartsOf(text);

        public int Number => number;

        public string Text => text;

        public Change Change => change;

        public int Repeats => repeats;

        public int LineCount => _starts.Length;

        public TextLine Line(int line)
        {
            var start = StartOf(line);
            var end = line == LineCount ? text.Length : _starts[line];
            var code = text.Substring(start, end - start).TrimEnd('\r', '\n');
            return new TextLine(start, code, end - start - code.Length);
        }

        public int StartOf(int line) => _starts[line - 1];

        public int LineAt(int position)
        {
            var at = Array.BinarySearch(_starts, position);
            return at >= 0 ? at + 1 : ~at;
        }

        public bool IsBlankLine(TextPiece piece) =>
            Array.BinarySearch(_starts, piece.Start) >= 0
            && (piece.End == text.Length || Array.BinarySearch(_starts, piece.End) >= 0)
            && string.IsNullOrWhiteSpace(text.Substring(piece.Start, piece.Length));

        public Held Hold(TextPiece piece) => new(number, piece);

        public TextPiece Find(Held held)
        {
            if (Thread.CurrentThread == owner._thread) owner.Finds++;
            else Interlocked.Increment(ref owner._findsElsewhere);
            return owner.Follow(held, number);
        }

        private static int[] StartsOf(string text)
        {
            var starts = new List<int> { 0 };
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n' || (text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n'))) starts.Add(i + 1);
            }
            return starts.ToArray();
        }
    }

    private TextPiece Follow(Held held, int version)
    {
        while (_versions[version].Repeats != version && _versions[version].Repeats >= held.Since) version = _versions[version].Repeats;
        if (version == held.Since) return held.Piece;
        var piece = Follow(held, version - 1);
        var (start, oldLength, newLength) = _versions[version].Change;
        var delta = newLength - oldLength;
        var from = piece.Start < start ? piece.Start : start + oldLength <= piece.Start ? piece.Start + delta : start + newLength;
        var to = piece.End <= start ? piece.End : start + oldLength < piece.End ? piece.End + delta : start;
        return new TextPiece(from, Math.Max(0, to - from));
    }
}
