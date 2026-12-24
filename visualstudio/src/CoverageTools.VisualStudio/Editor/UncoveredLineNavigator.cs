using System.ComponentModel.Composition;
using System.Windows;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Editor;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Outlining;
using Microsoft.VisualStudio.Utilities;

namespace CoverageTools.VisualStudio.Editor;

/// <inheritdoc />
/// <remarks>It is told of every editor of a file when that opens, so it knows which one was used last without asking Visual Studio.</remarks>
[Export(typeof(IUncoveredLineNavigator))]
[Export(typeof(IWpfTextViewCreationListener))]
[ContentType("text")]
[TextViewRole(PredefinedTextViewRoles.PrimaryDocument)]
[method: ImportingConstructor]
internal sealed class UncoveredLineNavigator(MarkedDocuments documents, IOutliningManagerService outlining)
    : IUncoveredLineNavigator, IWpfTextViewCreationListener
{
    private readonly RecentViews<IWpfTextView> _views = new(view => !view.IsClosed && view.VisualElement.IsVisible);

    /// <summary>Whether marks are shown makes no difference.</summary>
    public bool CanMove
    {
        get
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                return _views.Active is { } view && documents.In(view) is { HasUncovered: true };
            }
            catch (Exception error)
            {
                documents.Failures.Report("Could not look for uncovered lines", error);
                return false;
            }
        }
    }

    public void MoveNext()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        Move(LineStatuses.NextUncovered);
    }

    public void MovePrevious()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        Move(LineStatuses.PreviousUncovered);
    }

    public void TextViewCreated(IWpfTextView textView)
    {
        var element = textView.VisualElement;
        _views.Use(textView);
        textView.GotAggregateFocus += OnFocused;
        textView.Closed += OnClosed;
        element.IsVisibleChanged += OnIsVisibleChanged;

        void OnFocused(object sender, EventArgs e) => _views.Use(textView);

        void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (element.IsVisible) _views.Use(textView);
        }

        void OnClosed(object sender, EventArgs e)
        {
            _views.Close(textView);
            textView.GotAggregateFocus -= OnFocused;
            textView.Closed -= OnClosed;
            element.IsVisibleChanged -= OnIsVisibleChanged;
        }
    }

    private void Move(Func<IReadOnlyList<LineStatus>, int, int?> next)
    {
        try
        {
            if (_views.Active is not { } view || documents.In(view) is not { } marks) return;
            var file = view.TextDataModel.DocumentBuffer.CurrentSnapshot;
            var caret = ViewRows.InFile(view, view.Caret.Position.BufferPosition)?.TranslateTo(file, PointTrackingMode.Positive);
            // From what is not of the file it goes on from the start of it.
            var from = caret is { } place ? place.GetContainingLineNumber() + 1 : 0;
            if (next(marks.In(file), from) is { } line) MoveCaret(view, StartOfCode(file.GetLineFromLineNumber(line - 1)));
        }
        catch (Exception error)
        {
            documents.Failures.Report("Could not go to the uncovered line", error);
        }
    }

    private static SnapshotPoint StartOfCode(ITextSnapshotLine line)
    {
        var start = line.Start;
        while (start < line.End && char.IsWhiteSpace(start.GetChar())) start += 1;
        return start == line.End ? line.Start : start;
    }

    /// <summary>Also into lines that are folded, which are unfolded.</summary>
    private void MoveCaret(IWpfTextView view, SnapshotPoint target)
    {
        if (view.BufferGraph.MapUpToSnapshot(target, PointTrackingMode.Positive, PositionAffinity.Successor, view.TextSnapshot) is not { } place) return;
        var span = new SnapshotSpan(place, 0);
        outlining.GetOutliningManager(view)?.ExpandAll(span, _ => true);
        view.Selection.Clear();
        view.Caret.MoveTo(place);
        view.ViewScroller.EnsureSpanVisible(span, EnsureSpanVisibleOptions.None);
        view.VisualElement.Focus();
    }
}
