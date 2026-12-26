namespace CoverageTools.Core;

/// <summary>What a file is to discovery, by its name alone.</summary>
internal enum DiscoveryFileKind
{
    Other,
    DotnetProject,
    DotnetSource,
    Solution,
    NodePackage,
    NodeSource,
    PythonMarker,
    PythonTest,
}

/// <summary>The files discovery looks for.</summary>
internal static class DiscoveryFiles
{
    /// <summary>In the order in which they say what a Python project is.</summary>
    public static readonly IReadOnlyList<string> PythonMarkers = ["pyproject.toml", "setup.py", "setup.cfg", "pytest.ini", "tox.ini"];

    /// <summary>The adapter of Python asks for these, of each directory.</summary>
    public static readonly IReadOnlyList<string> PythonTests = ["**/test_*.py", "**/*_test.py"];

    // Few globs, with many names in one: each is tried on every file of the workspace.
    private static readonly IReadOnlyList<string> OfDotnet = ["**/*.{csproj,cs}"];

    private static readonly IReadOnlyList<string> OfAll =
    [
        "**/*.{csproj,cs,sln,slnx,slnf,js,jsx,ts,tsx,mjs,cjs,mts,cts}",
        $"**/{{package.json,{string.Join(",", PythonMarkers)}}}",
        .. PythonTests,
    ];

    private static readonly HashSet<string> MarkerNames = new(PythonMarkers, StringComparer.OrdinalIgnoreCase)
    {
        "package.json", "global.json", "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props",
    };

    /// <summary>These are followed by the extension of one of the languages the tool reads.</summary>
    private static readonly string[] ToolConfigurations = ["jest.config.", "vitest.config.", "vite.config.", ".mocharc."];

    /// <summary>Everything that matters in a folder, for one search.</summary>
    public static IReadOnlyList<string> GlobsFor(RootFolder folder) => folder.DotnetOnly ? OfDotnet : OfAll;

    /// <inheritdoc cref="IDiscovery.IsMarkerFile"/>
    public static bool IsMarker(string name) =>
        MarkerNames.Contains(name)
        || HasExtension(name, ".csproj")
        || SolutionFiles.IsSolution(name)
        || ToolConfigurations.Any(start =>
            name.Length > start.Length && name.StartsWith(start, StringComparison.OrdinalIgnoreCase) && name.IndexOf('.', start.Length) < 0);

    /// <summary>As the globs tell files apart, by the exact case of their names.</summary>
    public static DiscoveryFileKind KindOf(string name)
    {
        var dot = name.LastIndexOf('.');
        switch (dot < 0 ? "" : name.Substring(dot))
        {
            case ".cs":
                return DiscoveryFileKind.DotnetSource;
            case ".csproj":
                return DiscoveryFileKind.DotnetProject;
            case ".sln" or ".slnx" or ".slnf":
                return DiscoveryFileKind.Solution;
            case ".js" or ".jsx" or ".ts" or ".tsx" or ".mjs" or ".cjs" or ".mts" or ".cts":
                return DiscoveryFileKind.NodeSource;
            case ".py" when name.StartsWith("test_", StringComparison.Ordinal) || name.EndsWith("_test.py", StringComparison.Ordinal):
                return DiscoveryFileKind.PythonTest;
            default:
                return name == "package.json" ? DiscoveryFileKind.NodePackage
                    : PythonMarkers.Contains(name) ? DiscoveryFileKind.PythonMarker
                    : DiscoveryFileKind.Other;
        }
    }

    private static bool HasExtension(string name, string extension) => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
}

/// <summary>The files of one search, by what they are; those of each kind in ordinal order, as the search gave them.</summary>
internal sealed class DiscoveryScan
{
    private readonly Dictionary<DiscoveryFileKind, List<string>> _files = [];
    private readonly char _separator;

    public DiscoveryScan(IEnumerable<string> files, PathRules rules)
    {
        _separator = rules.Separator;
        foreach (var file in files)
        {
            var kind = DiscoveryFiles.KindOf(rules.BaseName(file));
            if (!_files.TryGetValue(kind, out var known)) _files[kind] = known = [];
            known.Add(file);
        }
    }

    public IReadOnlyList<string> this[DiscoveryFileKind kind] => _files.TryGetValue(kind, out var files) ? files : [];

    /// <summary>Those below a directory, without a look at the others.</summary>
    public IEnumerable<string> Below(string directory, DiscoveryFileKind kind)
    {
        var files = this[kind];
        var start = directory[directory.Length - 1] == _separator ? directory : directory + _separator;
        var (first, end) = (0, files.Count);
        while (first < end)
        {
            var middle = (first + end) / 2;
            if (string.CompareOrdinal(files[middle], start) < 0) first = middle + 1;
            else end = middle;
        }
        for (; first < files.Count && files[first].StartsWith(start, StringComparison.Ordinal); first++) yield return files[first];
    }
}
