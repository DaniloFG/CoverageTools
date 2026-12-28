namespace CoverageTools.VisualStudio.Logic.Editor;

/// <summary>
/// The editors that are open, by when they were last used. The active one is the last used of those in sight, also while something else has the focus, as
/// a menu or the coverage window.
/// </summary>
internal sealed class RecentViews<TView>(Func<TView, bool> isInSight)
    where TView : class
{
    private readonly List<TView> _views = [];

    /// <summary>Null when no editor is in sight.</summary>
    public TView? Active => _views.FindLast(view => isInSight(view));

    /// <summary>It was opened, came in sight or got the focus.</summary>
    public void Use(TView view)
    {
        _views.Remove(view);
        _views.Add(view);
    }

    public void Close(TView view) => _views.Remove(view);
}
