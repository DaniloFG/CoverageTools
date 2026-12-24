using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Watcher;

/// <summary>A discovery that finds what the test says, and keeps count of what it was asked for.</summary>
internal sealed class FakeDiscovery : IDiscovery
{
    /// <summary>What the next searches find.</summary>
    public IReadOnlyList<Project> Projects { get; set; } = [];

    public Func<DiscoveryRequest, IFileReader, CancellationToken, DiscoveryState>? OnDiscover { get; set; }

    public Func<DiscoveryState, string, IFileReader, DiscoveryRefresh>? OnRefresh { get; set; }

    public Func<DiscoveryState, string, bool, IReadOnlyList<RunItem>>? OnResolveTarget { get; set; }

    public ConcurrentQueue<DiscoveryRequest> Requests { get; } = new();

    public ConcurrentQueue<string> Refreshed { get; } = new();

    public DiscoveryState Discover(DiscoveryRequest request, IFileReader files, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        return OnDiscover?.Invoke(request, files, cancellationToken) ?? StateOf(request, Projects);
    }

    public DiscoveryRefresh Refresh(DiscoveryState state, string path, IFileReader files, CancellationToken cancellationToken)
    {
        Refreshed.Enqueue(path);
        return OnRefresh?.Invoke(state, path, files) ?? new DiscoveryRefresh(state, false);
    }

    public IReadOnlyList<RunItem> ResolveTarget(DiscoveryState state, string path, bool isDirectory) =>
        OnResolveTarget?.Invoke(state, path, isDirectory) ?? [];

    public bool IsMarkerFile(string name) =>
        name.EndsWith(".csproj", StringComparison.Ordinal) || name is "package.json" or "Directory.Build.props";

    public static DiscoveryState StateOf(DiscoveryRequest request, IReadOnlyList<Project> projects) => new()
    {
        Folders = request.Folders,
        Projects = projects,
        RunnablePaths = new PathSet(projects.Select(project => project.Directory)),
        TestFiles = new Dictionary<string, IReadOnlyList<string>>(),
        Solutions = new Dictionary<string, IReadOnlyList<string>>(),
        Request = request,
    };
}
