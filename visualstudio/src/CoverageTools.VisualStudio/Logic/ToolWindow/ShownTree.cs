using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>What a tree of the window depends on.</summary>
/// <param name="Filter">Its words with one space between them; "" for no filter.</param>
internal sealed record TreeRequest(
    IReadOnlyList<CoveredFile> Files, IReadOnlyList<NamedFolder> Folders, string Filter, TreeOrder Order, bool IsDescending);

/// <summary>A tree together with the steps that led to it, so that the next one starts at the first step that is another. Immutable.</summary>
internal sealed class ShownTree
{
    private readonly CoverageTree _all;
    private readonly CoverageTree _filtered;

    private ShownTree(TreeRequest request, CoverageTree all, CoverageTree filtered, CoverageTree tree)
    {
        Request = request;
        _all = all;
        _filtered = filtered;
        Tree = tree;
    }

    public static ShownTree Empty { get; } =
        new(new TreeRequest([], [], "", TreeOrder.Name, false), CoverageTree.Empty, CoverageTree.Empty, CoverageTree.Empty);

    public TreeRequest Request { get; }

    /// <summary>The files that the filter lets through, in the order asked for.</summary>
    public CoverageTree Tree { get; }

    /// <summary>Not on the UI thread: it takes some time when there are many files. Gives this one when nothing is asked for that it does not have.</summary>
    public ShownTree For(TreeRequest request, PathRules rules)
    {
        // The files that did not change are the same objects, so this costs next to nothing.
        var hasFiles = Same(request.Files, Request.Files) && Same(request.Folders, Request.Folders);
        var hasFilter = hasFiles && request.Filter == Request.Filter;
        if (hasFilter && request.Order == Request.Order && request.IsDescending == Request.IsDescending) return this;

        var all = hasFiles ? _all : CoverageTree.Build(request.Files, request.Folders, rules);
        var filtered = hasFilter ? _filtered : request.Filter.Length == 0 ? all : all.Filter(request.Filter);
        return new ShownTree(request, all, filtered, filtered.OrderBy(request.Order, request.IsDescending, DisplayedPercent.Statement));
    }

    private static bool Same<T>(IReadOnlyList<T> a, IReadOnlyList<T> b) => ReferenceEquals(a, b) || a.SequenceEqual(b);
}
