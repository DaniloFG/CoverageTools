using CoverageTools.Core.Adapters;

namespace CoverageTools.Core;

/// <summary>Whose a file is: of the nearest project of each ecosystem above it, unless a custom one is nearer.</summary>
internal sealed class DiscoveryOwners(IEnumerable<Project> projects, PathRules rules)
{
    private readonly ILookup<string, Ecosystem> _ecosystems =
        projects.ToLookup(project => project.Directory, project => project.Ecosystem, rules.Comparer);

    public bool Owns(Project project, string file) =>
        rules.IsWithin(project.Directory, file)
        && !DirectoriesAbove(file, rules)
            .TakeWhile(directory => directory.Length > project.Directory.Length)
            .Any(directory => _ecosystems[directory].Any(ecosystem => ecosystem == project.Ecosystem || ecosystem == Ecosystem.Custom));

    /// <summary>The directories a path is in, from the nearest one up to the root.</summary>
    public static IEnumerable<string> DirectoriesAbove(string path, PathRules rules)
    {
        // A root is its own directory.
        for (var directory = rules.DirName(path); directory.Length < path.Length; directory = rules.DirName(directory))
        {
            yield return directory;
            path = directory;
        }
    }
}
