using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Editor;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>
/// The marked lines of one document, shared by all its views. They are worked out on a pool thread when the coverage of the file changes, and follow the
/// edits by tracking spans: a mark goes where its line goes, and goes away with it.
/// </summary>
/// <remarks>On the UI thread. It lives in the properties of the text, and goes away with it.</remarks>
internal sealed class LineMarks
{
    private readonly ITextDocument _document;
    private readonly Failures _failures;
    private readonly DocumentMarks<ITrackingSpan> _marks;

    private LineMarks(ITextDocument document, ICoverageToolsService service, JoinableTaskFactory joinableTaskFactory, Failures failures)
    {
        _document = document;
        _failures = failures;
        _marks = new DocumentMarks<ITrackingSpan>(
            service, joinableTaskFactory, failures, document.FilePath, () => new SnapshotText(document.TextBuffer.CurrentSnapshot));
        document.FileActionOccurred += OnFileAction;
        // Before the views draw the text that is new to them.
        document.TextBuffer.ChangedHighPriority += OnTextChanged;
    }

    /// <summary>Other lines are marked, they are marked in another way, or they are shown in another way.</summary>
    public event EventHandler? Changed
    {
        add => _marks.Changed += value;
        remove => _marks.Changed -= value;
    }

    /// <summary>Whether there are marks to draw: the file has coverage, and marks are not hidden.</summary>
    public bool AreShown => _marks.AreShown;

    /// <summary>Whether marked lines are to have a background too.</summary>
    public bool AreBackgroundsShown => _marks.AreBackgroundsShown;

    /// <summary>Whether the file has a line that did not run, shown or not. It looks at nothing but memory.</summary>
    public bool HasUncovered => _marks.HasUncovered;

    /// <summary>The marks of a document, made the first time they are asked for.</summary>
    public static LineMarks Of(ITextDocument document, ICoverageToolsService service, JoinableTaskFactory joinableTaskFactory, Failures failures)
    {
        var properties = document.TextBuffer.Properties;
        if (properties.TryGetProperty(typeof(LineMarks), out LineMarks known) && ReferenceEquals(known._document, document)) return known;
        var marks = new LineMarks(document, service, joinableTaskFactory, failures);
        properties[typeof(LineMarks)] = marks;
        return marks;
    }

    /// <summary>
    /// Every mark, whether marks are shown or not, as the text is in <paramref name="snapshot"/>: with the line numbers of then, in ascending order. Empty
    /// when the file has no coverage.
    /// </summary>
    public IReadOnlyList<LineStatus> In(ITextSnapshot snapshot) => _marks.In(new SnapshotText(snapshot));

    /// <summary>Those from one line to another, counting from 1, at a cost that does not depend on how long the file is.</summary>
    public IReadOnlyList<LineStatus> In(ITextSnapshot snapshot, int first, int last) => _marks.In(new SnapshotText(snapshot), first, last);

    private void OnFileAction(object sender, TextDocumentFileActionEventArgs e)
    {
        try
        {
            if ((e.FileActionType & (FileActionTypes.ContentSavedToDisk | FileActionTypes.ContentLoadedFromDisk)) != 0) _marks.Save();
            // When it is saved under another name, the document itself still has the old one here.
            if ((e.FileActionType & FileActionTypes.DocumentRenamed) != 0) _marks.Rename(e.FilePath);
        }
        catch (Exception error)
        {
            _failures.Report("Could not mark the lines of a file that was saved or renamed", error);
        }
    }

    /// <summary>At every key: only a look at the size of the change, until one takes the place of the whole text.</summary>
    private void OnTextChanged(object sender, TextContentChangedEventArgs e)
    {
        if (e.Before.Length == 0 || e.After.Length == 0 || e.Changes.Count != 1 || e.Changes[0].OldLength != e.Before.Length) return;
        try
        {
            _marks.Replace(new SnapshotText(e.Before), new SnapshotText(e.After));
        }
        catch (Exception error)
        {
            _failures.Report("Could not mark the lines of a file whose text was replaced", error);
        }
    }
}
