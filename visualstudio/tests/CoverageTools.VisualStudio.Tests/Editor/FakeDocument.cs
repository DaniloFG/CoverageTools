using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Utilities;
using Moq;

namespace CoverageTools.VisualStudio.Tests.Editor;

/// <summary>
/// A document that is open, as much of one as the editor parts ask for. Its spans go with the edits as those of Visual Studio do, but for undoing, of
/// which the tests of <c>MovingMarks</c> know.
/// </summary>
internal sealed class FakeDocument
{
    private readonly Mock<ITextDocument> _document = new(MockBehavior.Strict);
    private readonly Mock<ITextBuffer> _buffer = new(MockBehavior.Strict);
    private readonly List<(int Start, int OldLength, int NewLength)> _changes = [];

    public FakeDocument(string path, string text)
    {
        (Path, Text, Now) = (path, text, Snapshot(0, text));
        _buffer.SetupGet(buffer => buffer.Properties).Returns(new PropertyCollection());
        _buffer.SetupGet(buffer => buffer.CurrentSnapshot).Returns(() => Now);
        _document.SetupGet(document => document.TextBuffer).Returns(_buffer.Object);
        _document.SetupGet(document => document.FilePath).Returns(() => Path);
    }

    public string Path { get; private set; }

    public string Text { get; private set; }

    public ITextSnapshot Now { get; private set; }

    public ITextDocument Document => _document.Object;

    public ITextBuffer Buffer => _buffer.Object;

    /// <summary>Puts another text in the place of one that is there once.</summary>
    public void Replace(string old, string text) => Edit(Find(old), old.Length, text);

    /// <summary>Puts a text before one that is there once.</summary>
    public void Insert(string text, string before) => Edit(Find(before), 0, text);

    public void Edit(int start, int length, string text)
    {
        var before = Now;
        _changes.Add((start, length, text.Length));
        Text = Text.Remove(start, length).Insert(start, text);
        Now = Snapshot(_changes.Count, Text);
        _buffer.Raise(buffer => buffer.ChangedHighPriority += null, new TextContentChangedEventArgs(before, Now, EditOptions.None, null));
    }

    public void Save() => Tell(Path, FileActionTypes.ContentSavedToDisk);

    /// <summary>In the order in which the editor does it: who listens is told while the document still has its old path.</summary>
    public void SaveAs(string path)
    {
        Tell(path, FileActionTypes.ContentSavedToDisk | FileActionTypes.DocumentRenamed);
        Path = path;
    }

    private int Find(string text)
    {
        var start = Text.IndexOf(text, StringComparison.Ordinal);
        Assert.True(start >= 0 && Text.IndexOf(text, start + 1, StringComparison.Ordinal) < 0, $"\"{text}\" is not once in \"{Text}\".");
        return start;
    }

    private void Tell(string path, FileActionTypes action) =>
        _document.Raise(document => document.FileActionOccurred += null, new TextDocumentFileActionEventArgs(path, DateTime.UtcNow, action));

    private ITextSnapshot Snapshot(int number, string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
            if (text[i] == '\n') starts.Add(i + 1);
        var version = new Mock<ITextVersion>(MockBehavior.Strict);
        version.SetupGet(v => v.VersionNumber).Returns(number);
        version.SetupGet(v => v.ReiteratedVersionNumber).Returns(number);
        version.SetupGet(v => v.Changes).Returns(() => Changes(number));

        var mock = new Mock<ITextSnapshot>(MockBehavior.Strict);
        var snapshot = mock.Object;
        mock.SetupGet(s => s.TextBuffer).Returns(_buffer.Object);
        mock.SetupGet(s => s.Version).Returns(version.Object);
        mock.SetupGet(s => s.Length).Returns(text.Length);
        mock.SetupGet(s => s.LineCount).Returns(starts.Count);
        mock.Setup(s => s[It.IsAny<int>()]).Returns((int position) => text[position]);
        mock.Setup(s => s.GetLineNumberFromPosition(It.IsAny<int>())).Returns((int position) => LineAt(position));
        mock.Setup(s => s.GetLineFromPosition(It.IsAny<int>())).Returns((int position) => Line(LineAt(position)));
        mock.Setup(s => s.GetLineFromLineNumber(It.IsAny<int>())).Returns((int line) => Line(line));
        // Any other way to follow an edit is a mistake, and fails here.
        mock.Setup(s => s.CreateTrackingSpan(It.IsAny<int>(), It.IsAny<int>(), SpanTrackingMode.EdgeExclusive, TrackingFidelityMode.UndoRedo))
            .Returns((int start, int length, SpanTrackingMode _, TrackingFidelityMode _) => Track(number, start, length));
        return snapshot;

        int LineAt(int position) => starts.FindLastIndex(start => start <= position);

        ITextSnapshotLine Line(int line)
        {
            var start = starts[line];
            var isLast = line == starts.Count - 1;
            var end = isLast ? text.Length : starts[line + 1] - 1;
            var found = new Mock<ITextSnapshotLine>(MockBehavior.Strict);
            found.SetupGet(l => l.LineNumber).Returns(line);
            found.SetupGet(l => l.Start).Returns(new SnapshotPoint(snapshot, start));
            found.SetupGet(l => l.End).Returns(new SnapshotPoint(snapshot, end));
            found.SetupGet(l => l.LineBreakLength).Returns(isLast ? 0 : 1);
            found.Setup(l => l.GetText()).Returns(text.Substring(start, end - start));
            return found.Object;
        }
    }

    private INormalizedTextChangeCollection Changes(int number)
    {
        var change = new Mock<ITextChange>(MockBehavior.Strict);
        change.SetupGet(c => c.OldLength).Returns(_changes[number].OldLength);
        var changes = new Mock<INormalizedTextChangeCollection>(MockBehavior.Strict);
        changes.SetupGet(c => c.Count).Returns(1);
        changes.Setup(c => c[0]).Returns(change.Object);
        return changes.Object;
    }

    private ITrackingSpan Track(int since, int start, int length)
    {
        var span = new Mock<ITrackingSpan>(MockBehavior.Strict);
        span.Setup(s => s.GetSpan(It.IsAny<ITextSnapshot>())).Returns((ITextSnapshot snapshot) =>
        {
            var (from, to) = (start, start + length);
            for (var i = since; i < snapshot.Version.VersionNumber; i++)
            {
                var change = _changes[i];
                var delta = change.NewLength - change.OldLength;
                var end = change.Start + change.OldLength;
                (from, to) = (
                    from < change.Start ? from : from >= end ? from + delta : change.Start + change.NewLength,
                    to <= change.Start ? to : to > end ? to + delta : change.Start);
                to = Math.Max(from, to);
            }
            return new SnapshotSpan(snapshot, from, to - from);
        });
        return span.Object;
    }
}
