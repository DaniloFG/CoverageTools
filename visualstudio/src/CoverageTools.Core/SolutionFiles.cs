using CoverageTools.Core.Adapters;

namespace CoverageTools.Core;

/// <summary>The projects a solution lists, read from its file as text: Visual Studio is not asked. Any thread.</summary>
public static class SolutionFiles
{
    /// <summary>Whether a path is a solution: <c>.sln</c>, <c>.slnx</c> or <c>.slnf</c>.</summary>
    public static bool IsSolution(string path) => throw new NotImplementedException();

    /// <summary>
    /// The absolute paths of the C# projects of a <c>.sln</c> or <c>.slnx</c>, in the order listed. A <c>.slnf</c> holds the projects it
    /// lets through, relative to the solution it names.
    /// </summary>
    /// <param name="text">The content of the file; one that is not what its name says lists nothing.</param>
    public static IReadOnlyList<string> ProjectsIn(string text, string solutionPath, PathRules rules) => throw new NotImplementedException();
}
