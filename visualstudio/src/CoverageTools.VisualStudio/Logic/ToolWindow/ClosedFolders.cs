using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>
/// The folders the user closed, by path, so that they are found again in the tree of the next coverage. Every other one is open. Immutable: a tree
/// can be flattened with it on another thread.
/// </summary>
internal sealed class ClosedFolders
{
    private readonly HashSet<string> _paths;

    private ClosedFolders(HashSet<string> paths) => _paths = paths;

    public static ClosedFolders None(PathRules rules) => new(new HashSet<string>(rules.Comparer));

    public bool Contains(string path) => _paths.Contains(path);

    public ClosedFolders With(string path, bool isClosed)
    {
        var paths = new HashSet<string>(_paths, _paths.Comparer);
        if (isClosed) paths.Add(path);
        else paths.Remove(path);
        return new ClosedFolders(paths);
    }
}
