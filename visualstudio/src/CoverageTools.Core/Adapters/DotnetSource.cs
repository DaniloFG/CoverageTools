namespace CoverageTools.Core.Adapters;

/// <summary>A test class.</summary>
/// <param name="Name">Qualified, as test names have it: <c>Namespace.Outer+Inner</c>, without type parameters.</param>
/// <param name="IsGeneric">Whether it, or a class it is nested in, is generic.</param>
public sealed record DotnetTestType(string Name, bool IsGeneric);

/// <summary>What of a C# source the partial runs need, found by reading it as text.</summary>
public static class DotnetSource
{
    /// <summary>The hint of a partial run whose files declare no test class, or only abstract ones.</summary>
    public const string NoTestClassesHint =
        "The selected files have no test class to run. "
        + "The tests of an abstract class run with the classes that derive from it: run the files of those classes.";

    private static readonly string[] AllSources = ["**/*.cs"];
    private static readonly string[] BuildOutput = ["**/bin/**", "**/obj/**"];

    /// <summary>Whether it applies a test attribute of xUnit, NUnit, MSTest or TUnit outside comments and strings.</summary>
    public static bool HasTestAttributes(string source) => new DotnetTypeReader(source).HasTestAttribute();

    /// <summary>
    /// The test classes a source declares, in order, each name once. A test class has a test attribute in its own body, or seems to inherit its
    /// tests; an abstract one is left out, as its tests run with the classes that derive from it. When no attribute can be placed in a class,
    /// every class of a source that has one.
    /// </summary>
    /// <param name="framework">With TUnit, a class inherits tests only when it has the attribute <c>[InheritsTests]</c>.</param>
    public static IReadOnlyList<DotnetTestType> TestTypesIn(string source, DotnetTestFramework? framework = null) =>
        ByName(new DotnetTypeReader(source, framework).TestTypes());

    /// <summary>
    /// Whether a path is a <c>.cs</c> file of the project, outside <c>bin</c> and <c>obj</c>, that applies test attributes or has a class that
    /// inherits tests.
    /// </summary>
    public static bool IsTestFile(string projectDirectory, string path, IFileReader files, DotnetTestFramework? framework = null) =>
        IsSource(path)
        && files.Rules.RelativeWithin(projectDirectory, path) is { } relative
        && !relative.Split(files.Rules.Separator).Any(IsBuildOutput)
        && files.ReadText(path) is { } text
        && new DotnetTypeReader(text, framework).HasTests();

    private static bool IsBuildOutput(string folder) =>
        folder.Equals("bin", StringComparison.OrdinalIgnoreCase) || folder.Equals("obj", StringComparison.OrdinalIgnoreCase);

    /// <summary>The test classes of the files, and of the <c>.cs</c> files under the folders, of a partial run, each name once.</summary>
    public static IReadOnlyList<DotnetTestType> TestTypesOf(
        IReadOnlyList<string> paths,
        IReadOnlyList<string> exclude,
        DotnetTestFramework? framework,
        IFileReader files,
        CancellationToken cancellationToken)
    {
        string[] excluded = [.. BuildOutput, .. exclude];
        var types = new List<DotnetTestType>();
        var sources = paths
            .SelectMany(path => IsSource(path) ? [path] : files.Find(path, AllSources, excluded, cancellationToken))
            .Distinct(files.Rules.Comparer);
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (files.ReadText(source) is { } text) types.AddRange(TestTypesIn(text, framework));
        }
        return ByName(types);
    }

    /// <summary>
    /// The VSTest filter that selects the tests of these classes: <c>FullyQualifiedName~Ns.Class.</c>, joined by <c>|</c>. A generic class
    /// goes without the last dot, as its test names read <c>Ns.Class&lt;Int32&gt;.Method</c>.
    /// </summary>
    public static string FullyQualifiedNameFilter(IReadOnlyList<DotnetTestType> types) =>
        string.Join("|", types.Select(type => $"FullyQualifiedName~{type.Name}{(type.IsGeneric ? "" : ".")}"));

    private static bool IsSource(string path) => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

    /// <summary>Each name once, in order. Of two classes that have the same one can be generic: the filter has to select the tests of both.</summary>
    private static DotnetTestType[] ByName(IEnumerable<DotnetTestType> types) => types
        .GroupBy(type => type.Name, StringComparer.Ordinal)
        .Select(same => new DotnetTestType(same.Key, same.Any(type => type.IsGeneric)))
        .ToArray();
}
