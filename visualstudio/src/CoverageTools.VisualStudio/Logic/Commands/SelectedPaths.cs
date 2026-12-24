using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Commands;

/// <summary>A node that is selected in the Solution Explorer, as Visual Studio tells it.</summary>
/// <param name="IsRoot">Whether it is the solution, which belongs to no project.</param>
/// <param name="Document">What its project says that it is.</param>
/// <param name="CanonicalName">What its hierarchy calls it: the only name where there are no projects, and in lower case in some of them.</param>
internal readonly record struct SelectedNode(bool IsRoot, string? Document, string? CanonicalName);

internal static class SelectedPaths
{
    /// <summary>The paths of the nodes, each once; what has none is left out.</summary>
    /// <param name="open">The solution, or the folder, that is open.</param>
    public static IReadOnlyList<string> Of(IEnumerable<SelectedNode> nodes, string? open, PathRules rules) => nodes
        .Select(node => node.IsRoot ? open : Path(node.Document, rules) ?? Path(node.CanonicalName, rules))
        .OfType<string>()
        .Distinct(rules.Comparer)
        .ToArray();

    private static string? Path(string? name, PathRules rules) => name is not null && rules.IsAbsolute(name) ? name : null;
}
