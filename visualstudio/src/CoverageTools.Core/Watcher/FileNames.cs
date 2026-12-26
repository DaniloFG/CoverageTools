using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Watcher;

/// <summary>What the name of a path tells about it, without a look at the disk.</summary>
internal static class FileNames
{
    /// <summary>The extensions of files that are certainly no folders: looking at an <c>a.ts</c> costs nothing, at an <c>Api.Tests</c> it does.</summary>
    private static readonly HashSet<string> OfFiles = new(
        ("ts tsx js jsx mjs cjs mts cts py pyc cs csproj sln java kt go rs rb php c cc cpp h hpp md txt log yml yaml toml ini cfg lock html css scss "
            + "map svg png jpg gif zip tgz gz sh ps1 bat dll exe pdb so o class jar tmp swp bak orig json xml info lcov sqlite db "
            + "vb fs fsx xaml razor cshtml resx props targets user suo vbproj fsproj slnx slnf nupkg snk ico").Split(' '),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>The extensions of the languages of <see cref="Ecosystem.Node"/> projects.</summary>
    private static readonly HashSet<string> OfNode = new("js jsx ts tsx cjs mjs cts mts".Split(' '), StringComparer.OrdinalIgnoreCase);

    public static bool MayBeFolder(string name) => ExtensionOf(name) is not { } extension || !OfFiles.Contains(extension);

    public static bool IsCSharp(string name) => name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

    public static bool IsPython(string name) => name.EndsWith(".py", StringComparison.OrdinalIgnoreCase);

    public static bool IsNode(string name) => ExtensionOf(name) is { } extension && OfNode.Contains(extension);

    /// <summary>What pytest takes as tests, in any folder.</summary>
    public static bool IsPythonTest(string name) =>
        name.EndsWith("_test.py", StringComparison.Ordinal)
        || (name.StartsWith("test_", StringComparison.Ordinal) && name.EndsWith(".py", StringComparison.Ordinal));

    private static string? ExtensionOf(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot < 0 ? null : name.Substring(dot + 1);
    }
}
