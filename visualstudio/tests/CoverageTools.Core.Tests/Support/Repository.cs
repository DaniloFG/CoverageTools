namespace CoverageTools.Core.Tests.Support;

/// <summary>Places of this repository, wherever it is checked out.</summary>
public static class Repository
{
    public static string Root { get; } = FindRoot();

    /// <summary>The projects the end-to-end tests of both engines run on. Copy one before running it.</summary>
    public static string Samples => Path.Combine(Root, "samples");

    /// <summary>The fixtures of the TypeScript tests: real reports of every tool.</summary>
    public static string Fixtures => Path.Combine(Root, "test", "fixtures");

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "visualstudio", "CoverageTools.VisualStudio.sln"))) return folder.FullName;
        throw new InvalidOperationException($"{AppContext.BaseDirectory} is not inside the repository.");
    }
}
