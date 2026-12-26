using System.Collections.Concurrent;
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
    private readonly ConcurrentDictionary<(string Path, DotnetTestFramework? Framework), (DateTime Written, bool IsTest)> _answers = new();

    /// <param name="framework">
    /// One finds tests where another finds none: a project may change its own, and projects in one directory may have different ones.
    /// </param>
    /// <param name="read">Reads the file; asked only when it was written since the last answer, or when that cannot be told.</param>
    internal bool IsTest(string path, DotnetTestFramework? framework, IFileReader files, Func<bool> read)
    {
        // Before the file is read: when it is written in the meantime, the next one to ask reads it again.
        if (files.LastWriteTimeUtc(path) is not { } written) return read();
        if (_answers.TryGetValue((path, framework), out var known) && known.Written == written) return known.IsTest;
        var isTest = read();
        _answers[(path, framework)] = (written, isTest);
        return isTest;
    }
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

    /// <summary>What is known besides <see cref="RunnablePaths"/>, for <see cref="Knows"/>.</summary>
    internal PathSet OtherKnownPaths { get; init; } = PathSet.Empty;

    /// <summary>
    /// Whether a project, a solution or a test is at a path or below it. When it is deleted, nothing changes otherwise: one look-up tells, however
    /// many tests there are.
    /// </summary>
    /// <param name="path">Normalized, as that of an event is.</param>
    internal bool Knows(string path) => RunnablePaths.Contains(path) || OtherKnownPaths.Contains(path);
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
        new DiscoveryPass(request, files, cancellationToken).Run();

    /// <inheritdoc />
    public DiscoveryRefresh Refresh(DiscoveryState state, string path, IFileReader files, CancellationToken cancellationToken) =>
        state.Request is { } request
            ? new DiscoveryRefresher(state, request, files, cancellationToken).Refresh(path)
            : new DiscoveryRefresh(state, Rediscover: true);

    /// <inheritdoc />
    public IReadOnlyList<RunItem> ResolveTarget(DiscoveryState state, string path, bool isDirectory)
    {
        var rules = state.Rules;
        // Visual Studio has items that are nowhere on the disk.
        if (!rules.IsAbsolute(path)) return [];
        return (isDirectory ? InDirectory(state, path) : OfFile(state, path)).ToArray();
    }

    /// <inheritdoc />
    public bool IsMarkerFile(string name) => DiscoveryFiles.IsMarker(name);

    private static IEnumerable<RunItem> OfFile(DiscoveryState state, string path)
    {
        var file = state.Rules.Resolve(path);
        bool IsPath(string? other) => state.Rules.Comparer.Equals(other, file);

        if (IsPath(state.Request?.SolutionPath)) return state.Projects.Select(Whole);
        var defined = state.Projects.Where(project => IsPath(project.DefiningFile)).ToArray();
        if (defined.Length > 0) return defined.Select(Whole);
        if (state.Solutions.FirstOrDefault(solution => IsPath(solution.Key)).Value is { } keys)
            return keys.SelectMany(key => state.Projects.Where(project => project.Key == key)).Select(Whole);
        return state.Projects.Where(project => TestFilesOf(state, project).Any(IsPath)).Select(project => Part(project, [path]));
    }

    private static IEnumerable<RunItem> InDirectory(DiscoveryState state, string path)
    {
        var directory = state.Rules.Resolve(path);
        var inside = state.Projects.Where(project => state.Rules.IsWithin(directory, project.Directory)).Select(Whole).ToArray();
        var around = state.Projects
            .Where(project => !state.Rules.IsWithin(directory, project.Directory))
            .Select(project => (Project: project, Tests: TestFilesOf(state, project).Where(IsBelow).ToArray()))
            .Where(part => part.Tests.Length > 0)
            // A tool that is given the directory would also run what is of the projects inside it.
            .Select(part => Part(part.Project, inside.Length == 0 ? [path] : part.Tests));
        return inside.Concat(around);

        bool IsBelow(string file) => file.Length > directory.Length && state.Rules.IsWithin(directory, file);
    }

    private static RunItem Whole(Project project) => new(project, RunTarget.Full);

    private static RunItem Part(Project project, IEnumerable<string> paths) => new(project, RunTarget.Partial(paths));

    private static IReadOnlyList<string> TestFilesOf(DiscoveryState state, Project project) =>
        state.TestFiles.TryGetValue(project.Key, out var files) ? files : [];
}
