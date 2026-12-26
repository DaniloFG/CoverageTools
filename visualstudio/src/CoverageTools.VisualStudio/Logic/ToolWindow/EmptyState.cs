using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>What the button in place of an empty list does.</summary>
internal enum EmptyAction
{
    None,
    RunAll,
    ClearFilter,
}

/// <summary>What is said in place of the list when it is empty, and what is offered to do about it. Immutable, and compared by value.</summary>
internal sealed record EmptyState(string Text, EmptyAction Action = EmptyAction.None)
{
    /// <summary>There is coverage, but none that the filter lets through.</summary>
    public static EmptyState NoMatch { get; } = new("No files match the filter.", EmptyAction.ClearFilter);

    /// <summary>What the button says; null when there is none.</summary>
    public string? ActionText => Action switch
    {
        EmptyAction.RunAll => "Run All Coverage",
        EmptyAction.ClearFilter => "Clear Filter",
        _ => null,
    };

    /// <summary>Why there is no coverage.</summary>
    public static EmptyState WithoutCoverage(IReadOnlyList<NamedFolder> folders, DiscoveryStatus discovery, bool isRunning)
    {
        if (isRunning) return new EmptyState("Running coverage…");
        if (folders.Count == 0) return new EmptyState("Open a solution or a folder to see its coverage.");
        if (discovery.Phase != DiscoveryPhase.Ready) return new EmptyState("Looking for test projects…");
        if (discovery.Projects.Count == 0) return new EmptyState("No test projects found in this workspace.");
        return new EmptyState("There is no coverage to show yet.", EmptyAction.RunAll);
    }
}
