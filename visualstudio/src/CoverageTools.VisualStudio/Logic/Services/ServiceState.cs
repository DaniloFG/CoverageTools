using CoverageTools.Core;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>What <see cref="ICoverageToolsService"/> shows at one moment. Immutable.</summary>
internal sealed record ServiceState
{
    /// <summary>Before the package is loaded.</summary>
    public static ServiceState Initial { get; } = new();

    public CoverageSnapshot Coverage { get; init; } = CoverageSnapshot.Empty;

    public DiscoveryStatus Discovery { get; init; } = DiscoveryStatus.None;

    public IReadOnlyList<NamedFolder> Folders { get; init; } = [];

    public bool IsRunning { get; init; }

    public IReadOnlyList<Notice> Notices { get; init; } = [];

    public bool AreMarksShown { get; init; } = true;

    public bool AreBackgroundsShown { get; init; }

    /// <summary>What is another here than in <paramref name="other"/>.</summary>
    public StateParts DifferencesFrom(ServiceState other) =>
        (ReferenceEquals(Coverage, other.Coverage) ? StateParts.None : StateParts.Coverage)
        | (Discovery == other.Discovery ? StateParts.None : StateParts.Discovery)
        | (Folders.SequenceEqual(other.Folders) ? StateParts.None : StateParts.Folders)
        | (IsRunning == other.IsRunning ? StateParts.None : StateParts.Running)
        | (Notices.SequenceEqual(other.Notices) ? StateParts.None : StateParts.Notices)
        | (AreMarksShown == other.AreMarksShown && AreBackgroundsShown == other.AreBackgroundsShown ? StateParts.None : StateParts.Marks);
}
