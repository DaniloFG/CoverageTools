using CoverageTools.Core;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>
/// The marked lines of one document, shared by all its views. They are worked out on a pool thread when the coverage of the file changes, and follow the
/// edits by tracking spans: a mark goes where its line goes, and goes away with it.
/// </summary>
/// <remarks>On the UI thread.</remarks>
internal sealed class LineMarks
{
    private LineMarks()
    {
    }

    /// <summary>Other lines are marked, or in another way.</summary>
    public event EventHandler? Changed
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <summary>The marks of a document, made the first time they are asked for.</summary>
    public static LineMarks Of(ITextDocument document, ICoverageToolsService service, JoinableTaskFactory joinableTaskFactory) =>
        throw new NotImplementedException();

    /// <summary>
    /// The marks as the text is in <paramref name="snapshot"/>, with the line numbers of now, in ascending order. Empty when the file has no coverage or marks are
    /// not shown.
    /// </summary>
    public IReadOnlyList<LineStatus> In(ITextSnapshot snapshot) => throw new NotImplementedException();
}
