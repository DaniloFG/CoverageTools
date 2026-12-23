using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Watcher;

/// <summary>What a <see cref="ProjectDiscovery"/> works with.</summary>
public sealed record ProjectDiscoveryServices
{
    public required IDiscovery Discovery { get; init; }

    public required IFileEvents Events { get; init; }

    /// <summary>A new reader for each discovery and each refresh, as adapters remember what they read through one.</summary>
    public required Func<IFileReader> MakeReader { get; init; }

    /// <summary>What is looked for, asked when a discovery starts; null when nothing is open.</summary>
    public required Func<DiscoveryRequest?> Request { get; init; }

    /// <summary>The projects are other ones. Called on a pool thread, one at a time.</summary>
    public required Action<DiscoveryState> Changed { get; init; }

    public required Action<string> Log { get; init; }

    public required IClock Clock { get; init; }
}

/// <summary>
/// Keeps the projects up to date in the background: a new discovery, once things are quiet, after an event of a file that can add or remove a project,
/// and a refresh of one file or folder after any other event that matters. The only timer is that wait.
/// </summary>
/// <remarks>Safe on several threads at once.</remarks>
public sealed class ProjectDiscovery : IDisposable
{
    public ProjectDiscovery(ProjectDiscoveryServices services)
    {
    }

    /// <summary>What is known now; null before the first discovery ends.</summary>
    public DiscoveryState? Current => throw new NotImplementedException();

    /// <summary>Discovers at once, and gives a task that ends with that discovery, also when it fails.</summary>
    public Task DiscoverAsync() => throw new NotImplementedException();

    /// <summary>Discovers once things are quiet.</summary>
    public void Schedule() => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();
}
