namespace CoverageTools.Core.Adapters;

public enum DotnetTestFramework
{
    MSTest,
    NUnit,
    Xunit,
    Xunit3,
    TUnit,
}

/// <summary>What the .NET adapters need to know about a project, read from its MSBuild files as text. Immutable.</summary>
public sealed record ProjectFacts
{
    public required bool IsTest { get; init; }

    /// <summary>Its tests run on Microsoft.Testing.Platform and not on VSTest.</summary>
    public required bool UsesTestingPlatform { get; init; }

    /// <summary>The names of the packages it references, in lower case, each once.</summary>
    public required IReadOnlyCollection<string> Packages { get; init; }

    /// <summary>The SDK of the project without its version; "" when it declares none.</summary>
    public string Sdk { get; init; } = "";

    public IReadOnlyList<string> TargetFrameworks { get; init; } = [];

    public DotnetTestFramework? Framework { get; init; }

    /// <summary>
    /// Reads a project file, the <c>Directory.Build.props</c>, <c>Directory.Packages.props</c> and <c>Directory.Build.targets</c> that MSBuild
    /// imports for it, and the nearest <c>global.json</c>. MSBuild is not run, so no condition is evaluated. The imported files are read
    /// once per reader, however many projects are below them; the project file, every time.
    /// </summary>
    public static ProjectFacts Read(string projectFile, IFileReader files) => throw new NotImplementedException();
}
