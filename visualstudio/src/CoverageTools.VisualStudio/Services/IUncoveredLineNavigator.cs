namespace CoverageTools.VisualStudio.Services;

/// <summary>
/// Moves the caret of the active editor from one group of uncovered lines to the next or the previous one, starting over at the ends of the file.
/// Exported by MEF; all of it on the UI thread.
/// </summary>
internal interface IUncoveredLineNavigator
{
    /// <summary>Whether the active editor shows a file with an uncovered line. Asked each time a menu opens, so it looks at nothing but memory.</summary>
    bool CanMove { get; }

    void MoveNext();

    void MovePrevious();
}
