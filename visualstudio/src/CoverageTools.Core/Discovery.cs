using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core;

/// <summary>What a discovery looks for and where. Immutable.</summary>
public sealed record DiscoveryRequest
{
    public required IReadOnlyList<RootFolder> Folders { get; init; }

    /// <summary>The settings of each folder, by its path.</summary>
    public required IReadOnlyDictionary<string, Settings> Settings { get; init; }

    /// <summary>Tried in this order (see <see cref="AdapterRegistry.ForDiscovery"/>).</summary>
    public required IReadOnlyList<IAdapter> Adapters { get; init; }

    /// <summary>The solution that is open. Its path stands for everything that is found.</summary>
    public string? SolutionPath { get; init; }

    /// <summary>The only .NET projects that count; null for all.</summary>
    public PathSet? DotnetProjects { get; init; }

    /// <summary>Which C# files have tests, kept from one discovery to the next.</summary>
    public TestFileCache TestFiles { get; init; } = new();
}

/// <summary>Whether each C# file has tests, for as long as it is not written again. Safe on several threads at once.</summary>
public sealed class TestFileCache
{
}

/// <summary>The test projects of the workspace, and where "Run Coverage" is offered. Immutable; any thread.</summary>
public sealed record DiscoveryState
{
    public required IReadOnlyList<RootFolder> Folders { get; init; }

    /// <summary>By folder and, within one, by directory. Each has its <see cref="Project.WorkspaceFolder"/>.</summary>
    public required IReadOnlyList<Project> Projects { get; init; }

    public required PathSet RunnablePaths { get; init; }

    /// <summary>The test files, in ordinal order, of the projects that support partial runs, by project key.</summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> TestFiles { get; init; }

    /// <summary>The keys of the .NET test projects of each solution file that has one, by its path.</summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> Solutions { get; init; }

    /// <summary>What it was found with; null for a state made by hand, which cannot be refreshed.</summary>
    internal DiscoveryRequest? Request { get; init; }

    /// <summary>The rules of its paths, for what is asked of it without a reader.</summary>
    internal PathRules Rules { get; init; } = PathRules.Current;

    /// <summary>The Python tests that no project lists, as those that a command runs. They make projects, or leave others out, like any other.</summary>
    internal IReadOnlyList<string> OtherPythonTests { get; init; } = [];
}

/// <param name="State">The new state, or the same object when nothing changed.</param>
/// <param name="Rediscover">
/// The path may change which projects there are, so <see cref="IDiscovery.Discover"/> has to run again; <paramref name="State"/> is the one given.
/// </param>
public sealed record DiscoveryRefresh(DiscoveryState State, bool Rediscover);

/// <summary>Finds the test projects. Every access to a file goes through the reader.</summary>
/// <remarks>Stateless; any thread but the UI thread, because it waits for the disk. <see cref="ResolveTarget"/> does not.</remarks>
public interface IDiscovery
{
    /// <summary>Searches every folder once, whatever the number of projects.</summary>
    /// <exception cref="OperationCanceledException">The discovery was cancelled.</exception>
    DiscoveryState Discover(DiscoveryRequest request, IFileReader files, CancellationToken cancellationToken);

    /// <summary>
    /// Looks again at one path that was created, changed or deleted: a file that may be a test, or a folder that was moved in or out.
    /// </summary>
    /// <exception cref="OperationCanceledException">The refresh was cancelled.</exception>
    DiscoveryRefresh Refresh(DiscoveryState state, string path, IFileReader files, CancellationToken cancellationToken);

    /// <summary>
    /// What "Run Coverage" on a path runs; empty where it is not offered. A project file: its project. The open solution: every project.
    /// Another solution file: its projects. A test file: it alone. A folder: every project at or below it, and its test files of the
    /// projects it lies in.
    /// </summary>
    IReadOnlyList<RunItem> ResolveTarget(DiscoveryState state, string path, bool isDirectory);

    /// <summary>Whether a file of this name can add, remove or change a project: a project or solution file, a tool's configuration.</summary>
    bool IsMarkerFile(string name);
}

/// <inheritdoc />
public sealed class Discovery : IDiscovery
{
    /// <inheritdoc />
    public DiscoveryState Discover(DiscoveryRequest request, IFileReader files, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    /// <inheritdoc />
    public DiscoveryRefresh Refresh(DiscoveryState state, string path, IFileReader files, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    /// <inheritdoc />
    public IReadOnlyList<RunItem> ResolveTarget(DiscoveryState state, string path, bool isDirectory) => throw new NotImplementedException();

    /// <inheritdoc />
    public bool IsMarkerFile(string name) => throw new NotImplementedException();
}
