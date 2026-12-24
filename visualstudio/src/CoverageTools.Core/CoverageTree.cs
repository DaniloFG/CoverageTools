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
    private readonly PathRules _rules;
    private readonly IReadOnlyList<Section> _sections;
    private readonly string[] _words;
    private readonly Sorting _sorting;

    private CoverageTree(PathRules rules, IReadOnlyList<Section> sections, string[] words, Sorting sorting)
    {
        _rules = rules;
        _sections = sections;
        _words = words;
        _sorting = sorting;
        var isOneOpen = sections.Count(section => section.Folder is not null) == 1;
        Roots = Sorted(sections.SelectMany(section => RootsOf(section, hasRow: !isOneOpen)));
        foreach (var root in Roots)
        {
            Summary += root.Summary;
            FileCount += root.FileCount;
        }
    }

    public static CoverageTree Empty { get; } = Build([], []);

    /// <summary>
    /// One root per folder that has files with coverage. When only one has, its content is the roots, without a row for the folder
    /// itself. Files outside every folder are under the folders they have in common. All in the order of the tree.
    /// </summary>
    public IReadOnlyList<CoverageNode> Roots { get; }

    /// <summary>The totals of the files shown: those of the filter, when there is one.</summary>
    public FileSummary Summary { get; }

    public int FileCount { get; }

    /// <summary>The tree of a snapshot's files, by name.</summary>
    /// <param name="folders">The folders open, in their order.</param>
    public static CoverageTree Build(IReadOnlyList<CoveredFile> files, IReadOnlyList<NamedFolder> folders, PathRules? rules = null)
    {
        rules ??= PathRules.Current;
        var sections = new List<Section>();
        // In this order what is in a folder is together, whatever the spelling.
        var rest = files
            .Select(file => new CoverageNode(rules.BaseName(file.Path), file.Path, file.Summary, 1, file, []))
            .OrderBy(file => file.Path, rules.Comparer)
            .ToList();
        var innermostFirst = folders
            .Where(folder => rules.IsAbsolute(folder.Path))
            .Select(folder => new NamedFolder(folder.Name, rules.Resolve(folder.Path)))
            .OrderByDescending(folder => folder.Path.Length);
        foreach (var folder in innermostFirst)
        {
            var start = rules.IsSeparator(folder.Path[folder.Path.Length - 1]) ? folder.Path : folder.Path + rules.Separator;
            var first = PlaceOf(start, rest, rules);
            var count = 0;
            while (first + count < rest.Count && rest[first + count].Path.StartsWith(start, rules.Comparison)) count++;
            if (count == 0) continue;
            sections.Add(new Section(folder, start.Length - 1, rest.GetRange(first, count)));
            rest.RemoveRange(first, count);
        }
        sections.Add(new Section(null, -1, rest));
        return new CoverageTree(rules, sections, [], new Sorting(TreeOrder.Name, false, DisplayedPercent.TotalCoverage));
    }

    /// <summary>
    /// The files whose path inside its folder has every word of <paramref name="text"/> in it, without regard to case and to the
    /// kind of slash. Asked of a filtered tree, it filters all the files again. An empty text shows everything.
    /// </summary>
    public CoverageTree Filter(string text)
    {
        var words = text.Replace('/', _rules.Separator).Replace('\\', _rules.Separator)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new CoverageTree(_rules, _sections, words, _sorting);
    }

    /// <summary>The same nodes in another order, folders still first.</summary>
    /// <param name="displayed">The percentage that is compared.</param>
    public CoverageTree OrderBy(TreeOrder order, bool descending, DisplayedPercent displayed) =>
        new(_rules, _sections, _words, new Sorting(order, descending, displayed));

    /// <summary>The rows from top to bottom, what is under a collapsed folder left out.</summary>
    /// <param name="isExpanded">Asked once per folder that is shown.</param>
    public IReadOnlyList<CoverageRow> Rows(Func<CoverageNode, bool> isExpanded)
    {
        var rows = new List<CoverageRow>();
        var pending = new Stack<(CoverageNode Node, int Depth)>();
        Add(Roots, 0);
        while (pending.Count > 0)
        {
            var (node, depth) = pending.Pop();
            var isOpen = node.IsFolder && isExpanded(node);
            rows.Add(new CoverageRow(node, depth, isOpen));
            if (isOpen) Add(node.Children, depth + 1);
        }
        return rows;

        void Add(IReadOnlyList<CoverageNode> nodes, int depth)
        {
            for (var i = nodes.Count - 1; i >= 0; i--) pending.Push((nodes[i], depth));
        }
    }

    /// <summary>Where a path belongs among files that are in order of path.</summary>
    private static int PlaceOf(string path, List<CoverageNode> files, PathRules rules)
    {
        var (low, high) = (0, files.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (rules.Comparer.Compare(files[middle].Path, path) < 0) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    /// <param name="hasRow">Whether an open folder is a row itself, and not only what is in it.</param>
    private IEnumerable<CoverageNode> RootsOf(Section section, bool hasRow)
    {
        var shown = section.Files.Where(file => _words.All(word => file.Path.IndexOf(word, section.End + 1, StringComparison.OrdinalIgnoreCase) >= 0));
        var content = ContentOf(section, shown);
        if (content.Count == 0 || !hasRow || section.Folder is not { } folder) return content;
        return content.Count == 1 && content[0] is { IsFolder: true } only
            ? [new CoverageNode(folder.Name + "/" + only.Name, only.Path, only.Summary, only.FileCount, null, only.Children)]
            : [FolderOf(folder.Name, folder.Path, content)];
    }

    /// <summary>What is in the folder of a section: its own files, and the folders that have files or part ways below it.</summary>
    /// <remarks>Without recursion, and in a time that grows with the length of the paths: they are as deep as a report says.</remarks>
    /// <param name="files">In order of path.</param>
    private List<CoverageNode> ContentOf(Section section, IEnumerable<CoverageNode> files)
    {
        var open = new Stack<OpenFolder>();
        open.Push(new OpenFolder("", section.End));
        string? previous = null;
        foreach (var file in files)
        {
            if (previous is not null) CloseBelow(SharedEnd(previous, file.Path, section.End));
            previous = file.Path;
            var end = file.Path.LastIndexOf(_rules.Separator);
            if (end > open.Peek().End) open.Push(new OpenFolder(file.Path, end));
            open.Peek().Children.Add(file);
        }
        CloseBelow(section.End);
        return open.Peek().Children;

        void CloseBelow(int end)
        {
            while (open.Peek().End > end)
            {
                var closed = open.Pop();
                if (open.Peek().End < end) open.Push(new OpenFolder(closed.Path, end));
                var parent = open.Peek();
                var path = closed.Path.Substring(0, closed.End);
                if (!_rules.IsAbsolute(path)) path += _rules.Separator; // "/" and "C:\"
                var name = parent.End < 0 ? path : closed.Path.Substring(parent.End + 1, closed.End - parent.End - 1).Replace(_rules.Separator, '/');
                parent.Children.Add(FolderOf(name, path, closed.Children));
            }
        }
    }

    /// <summary>Where the innermost folder that holds both files ends, which <paramref name="end"/> is when they have no other in common.</summary>
    private int SharedEnd(string a, string b, int end)
    {
        while (true)
        {
            var next = a.IndexOf(_rules.Separator, end + 1);
            if (next < 0 || next >= b.Length || b[next] != _rules.Separator) return end;
            if (string.Compare(a, end + 1, b, end + 1, next - end - 1, _rules.Comparison) != 0) return end;
            end = next;
        }
    }

    private CoverageNode FolderOf(string name, string path, List<CoverageNode> children)
    {
        var (summary, fileCount) = (default(FileSummary), 0);
        foreach (var child in children)
        {
            summary += child.Summary;
            fileCount += child.FileCount;
        }
        return new CoverageNode(name, path, summary, fileCount, null, Sorted(children));
    }

    private CoverageNode[] Sorted(IEnumerable<CoverageNode> nodes) => nodes.OrderBy(node => node, _sorting).ToArray();

    /// <summary>The files of one open folder, or those outside all of them.</summary>
    /// <param name="Folder">Null for those outside.</param>
    /// <param name="End">Where the path of the folder ends in those of its files: at the separator. -1 for those outside.</param>
    /// <param name="Files">In order of path.</param>
    private sealed record Section(NamedFolder? Folder, int End, IReadOnlyList<CoverageNode> Files);

    /// <summary>A folder whose files are being collected.</summary>
    /// <param name="path">That of a file in it.</param>
    /// <param name="end">Where the folder ends in that path.</param>
    private sealed class OpenFolder(string path, int end)
    {
        public string Path { get; } = path;

        public int End { get; } = end;

        public List<CoverageNode> Children { get; } = [];
    }

    private sealed class Sorting(TreeOrder order, bool isDescending, DisplayedPercent displayed) : IComparer<CoverageNode>
    {
        public int Compare(CoverageNode a, CoverageNode b)
        {
            if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
            if (order == TreeOrder.Percent)
            {
                var byPercent = CoverageFormat.Fraction(a.Summary, displayed).CompareTo(CoverageFormat.Fraction(b.Summary, displayed));
                return byPercent == 0 ? ByName(a, b) : isDescending ? -byPercent : byPercent;
            }
            return isDescending ? ByName(b, a) : ByName(a, b);
        }

        private static int ByName(CoverageNode a, CoverageNode b)
        {
            var byName = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            return byName != 0 ? byName : string.CompareOrdinal(a.Path, b.Path);
        }
    }
}
