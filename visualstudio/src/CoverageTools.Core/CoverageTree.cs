namespace CoverageTools.Core;

public enum TreeOrder
{
    /// <summary>By name, without regard to case.</summary>
    Name,

    /// <summary>By percentage; those with the same one by name.</summary>
    Percent,
}

/// <summary>A folder or a file of the coverage window. Immutable.</summary>
public sealed class CoverageNode
{
    internal CoverageNode(
        string name, string path, FileSummary summary, int fileCount, CoveredFile? file, IReadOnlyList<CoverageNode> children)
    {
        Name = name;
        Path = path;
        Summary = summary;
        FileCount = fileCount;
        File = file;
        Children = children;
    }

    /// <summary>What the row says: the name of the file or folder, or <c>src/Api</c> for folders shown as one.</summary>
    public string Name { get; }

    /// <summary>The full path, by which a node is found again in the tree of the next run.</summary>
    public string Path { get; }

    /// <summary>The totals of the files under it that are shown.</summary>
    public FileSummary Summary { get; }

    /// <summary>How many files under it are shown; 1 for a file.</summary>
    public int FileCount { get; }

    /// <summary>Null for a folder.</summary>
    public CoveredFile? File { get; }

    public bool IsFolder => File is null;

    /// <summary>Folders first, each kind in the order of the tree. Empty for a file.</summary>
    public IReadOnlyList<CoverageNode> Children { get; }
}

/// <summary>A row of the window: a node and how deep it is.</summary>
/// <param name="Depth">0 for the roots.</param>
public readonly record struct CoverageRow(CoverageNode Node, int Depth, bool IsExpanded);

/// <summary>
/// The files with coverage as the window shows them: by folder, a folder that holds only another folder being one with it. Immutable; any
/// thread. Every operation gives another tree; none takes more than 100 ms for 10,000 files.
/// </summary>
public sealed class CoverageTree
{
    private CoverageTree(IReadOnlyList<CoverageNode> roots, FileSummary summary, int fileCount)
    {
        Roots = roots;
        Summary = summary;
        FileCount = fileCount;
    }

    public static CoverageTree Empty { get; } = new([], default, 0);

    /// <summary>
    /// One root per folder that has files with coverage. When only one has, its content is the roots, without a row for the folder
    /// itself. Files outside every folder are under the folders they have in common.
    /// </summary>
    public IReadOnlyList<CoverageNode> Roots { get; }

    /// <summary>The totals of the files shown: those of the filter, when there is one.</summary>
    public FileSummary Summary { get; }

    public int FileCount { get; }

    /// <summary>The tree of a snapshot's files, by name.</summary>
    /// <param name="folders">The folders open, in their order.</param>
    public static CoverageTree Build(IReadOnlyList<CoveredFile> files, IReadOnlyList<NamedFolder> folders, PathRules? rules = null) =>
        throw new NotImplementedException();

    /// <summary>
    /// The files whose path inside its folder has every word of <paramref name="text"/> in it, without regard to case and to the
    /// kind of slash. Asked of a filtered tree, it filters all the files again. An empty text shows everything.
    /// </summary>
    public CoverageTree Filter(string text) => throw new NotImplementedException();

    /// <summary>The same nodes in another order, folders still first.</summary>
    /// <param name="displayed">The percentage that is compared.</param>
    public CoverageTree OrderBy(TreeOrder order, bool descending, DisplayedPercent displayed) => throw new NotImplementedException();

    /// <summary>The rows from top to bottom, what is under a collapsed folder left out.</summary>
    /// <param name="isExpanded">Asked once per folder that is shown.</param>
    public IReadOnlyList<CoverageRow> Rows(Func<CoverageNode, bool> isExpanded) => throw new NotImplementedException();
}
