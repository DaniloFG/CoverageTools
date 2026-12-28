namespace CoverageTools.Core.Tests.Logic.ToolWindow;

/// <summary>Files, folders and rows for the tests of the window, made by hand.</summary>
internal static class Sample
{
    /// <summary>A file with so many of its lines and branches covered. Its first lines are the covered ones.</summary>
    public static CoveredFile File(string path, int covered, int total, int coveredBranches = 0, int branches = 0)
    {
        var builder = new FileBuilder(path);
        for (var line = 1; line <= total; line++) builder.AddLine(line, line <= covered ? 1 : 0);
        for (var arm = 0; arm < branches; arm++) builder.AddBranch(1, 0, arm, arm < coveredBranches ? 1 : 0);
        return new CoveredFile([builder.Build()], PathRules.Posix);
    }

    public static CoverageNode FileNode(string path, int covered = 1, int total = 2)
    {
        var file = File(path, covered, total);
        return new CoverageNode(PathRules.Posix.BaseName(path), path, file.Summary, 1, file, []);
    }

    /// <summary>A folder named after the last part of its path.</summary>
    public static CoverageNode Folder(string path, params CoverageNode[] children)
    {
        var summary = children.Aggregate(default(FileSummary), (sum, child) => sum + child.Summary);
        return new CoverageNode(PathRules.Posix.BaseName(path), path, summary, children.Sum(child => child.FileCount), null, children);
    }

    /// <summary>The rows of these roots, the folders at the paths of <paramref name="closed"/> closed.</summary>
    public static IReadOnlyList<CoverageRow> Rows(IEnumerable<CoverageNode> roots, params string[] closed)
    {
        var rows = new List<CoverageRow>();
        foreach (var root in roots) Add(root, 0);
        return rows;

        void Add(CoverageNode node, int depth)
        {
            var isExpanded = node.IsFolder && !closed.Contains(node.Path);
            rows.Add(new CoverageRow(node, depth, isExpanded));
            if (!isExpanded) return;
            foreach (var child in node.Children) Add(child, depth + 1);
        }
    }
}
