namespace CoverageTools.Core.Adapters;

/// <summary>A test class.</summary>
/// <param name="Name">Qualified, as test names have it: <c>Namespace.Outer+Inner</c>, without type parameters.</param>
/// <param name="IsGeneric">Whether it, or a class it is nested in, is generic.</param>
public sealed record DotnetTestType(string Name, bool IsGeneric);

/// <summary>What of a C# source the partial runs need, found by reading it as text.</summary>
public static class DotnetSource
{
    /// <summary>The hint of a partial run whose files have no test class.</summary>
    public const string NoTestClassesHint = "No test classes were found in the selected files, so there is nothing to run.";

    /// <summary>Whether it applies a test attribute of xUnit, NUnit, MSTest or TUnit outside comments and strings.</summary>
    public static bool HasTestAttributes(string source) => throw new NotImplementedException();

    /// <summary>
    /// The test classes a source declares, in order, each once. Only those with a test attribute in their own body; when no
    /// attribute can be placed in a class, every class of a source that has one.
    /// </summary>
    public static IReadOnlyList<DotnetTestType> TestTypesIn(string source) => throw new NotImplementedException();

    /// <summary>Whether a path is a <c>.cs</c> file of the project, outside <c>bin</c> and <c>obj</c>, with test attributes.</summary>
    public static bool IsTestFile(string projectDirectory, string path, IFileReader files) => throw new NotImplementedException();

    /// <summary>The test classes of the files, and of the <c>.cs</c> files under the folders, of a partial run, each once.</summary>
    public static IReadOnlyList<DotnetTestType> TestTypesOf(
        IReadOnlyList<string> paths, IReadOnlyList<string> exclude, IFileReader files, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    /// <summary>
    /// The VSTest filter that selects the tests of these classes: <c>FullyQualifiedName~Ns.Class.</c>, joined by <c>|</c>. A generic class
    /// goes without the last dot, as its test names read <c>Ns.Class&lt;Int32&gt;.Method</c>.
    /// </summary>
    public static string FullyQualifiedNameFilter(IReadOnlyList<DotnetTestType> types) => throw new NotImplementedException();
}
