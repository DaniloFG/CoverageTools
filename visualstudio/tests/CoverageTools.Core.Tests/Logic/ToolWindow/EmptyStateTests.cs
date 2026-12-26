using CoverageTools.Core.Adapters;
using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class EmptyStateTests
{
    private static readonly NamedFolder[] Open = [new("w", "/w")];
    private static readonly DiscoveryStatus Searching = new(DiscoveryPhase.Searching, [], PathSet.Empty);
    private static readonly DiscoveryStatus NoProjects = new(DiscoveryPhase.Ready, [], PathSet.Empty);
    private static readonly DiscoveryStatus OneProject = new(
        DiscoveryPhase.Ready,
        [new Project { Key = "project:/w/a", Adapter = AdapterId.Jest, Directory = "/w/a", Name = "a" }],
        PathSet.Empty);

    [Fact]
    public void With_nothing_open_it_says_what_to_open()
    {
        Assert.Equal(new EmptyState("Open a solution or a folder to see its coverage."), EmptyState.WithoutCoverage([], DiscoveryStatus.None, false));
    }

    [Fact]
    public void It_says_that_the_test_projects_are_being_searched_for()
    {
        Assert.Equal(new EmptyState("Looking for test projects…"), EmptyState.WithoutCoverage(Open, Searching, false));
    }

    /// <summary>The search starts a moment after a solution was opened.</summary>
    [Fact]
    public void A_folder_whose_search_has_not_started_is_being_searched_too()
    {
        Assert.Equal(new EmptyState("Looking for test projects…"), EmptyState.WithoutCoverage(Open, DiscoveryStatus.None, false));
    }

    [Fact]
    public void It_says_that_there_are_no_test_projects()
    {
        Assert.Equal(new EmptyState("No test projects found in this workspace."), EmptyState.WithoutCoverage(Open, NoProjects, false));
    }

    [Fact]
    public void When_nothing_has_run_it_offers_to_run_everything()
    {
        Assert.Equal(
            new EmptyState("There is no coverage to show yet.", EmptyAction.RunAll), EmptyState.WithoutCoverage(Open, OneProject, false));
    }

    [Fact]
    public void While_a_run_is_under_way_it_says_so_and_offers_nothing()
    {
        Assert.Equal(new EmptyState("Running coverage…"), EmptyState.WithoutCoverage(Open, OneProject, true));
    }

    [Fact]
    public void A_filter_that_finds_nothing_can_be_cleared()
    {
        Assert.Equal(new EmptyState("No files match the filter.", EmptyAction.ClearFilter), EmptyState.NoMatch);
    }

    [Fact]
    public void The_button_is_called_what_it_does()
    {
        Assert.Null(new EmptyState("").ActionText);
        Assert.Equal("Run All Coverage", new EmptyState("", EmptyAction.RunAll).ActionText);
        Assert.Equal("Clear Filter", new EmptyState("", EmptyAction.ClearFilter).ActionText);
    }
}
