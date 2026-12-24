using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Tests.Watcher;

namespace CoverageTools.Core.Tests.Engine;

/// <summary>Requests that end without a run.</summary>
public sealed class CoverageEngineNothingToRunTests : IDisposable
{
    private const string NoProjects = "Information: No test projects found in this workspace.";
    private const string NoTests = "Information: No tests to run here.";

    private readonly EngineBench _bench = new();

    private CoverageEngine Engine => _bench.Engine;

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task Without_projects_the_user_is_told_so_before_the_task_ends()
    {
        Assert.Empty(await Engine.RunAllAsync().WaitAsync(Limits.Long));
        Assert.Equal([NoProjects], _bench.Notices);

        _bench.Discovery.Projects = [];
        await _bench.OpenAsync(EngineBench.Folder);
        Assert.Empty(await Engine.RunAllAsync().WaitAsync(Limits.Long));
        Assert.Equal([NoProjects, NoProjects], _bench.Notices);
    }

    [Fact]
    [Trait(Phase.Name, Phase.Integration)]
    public async Task Paths_without_tests_and_projects_that_are_gone_are_told_too()
    {
        Assert.Empty(await Engine.RunPathsAsync(["/w/web"]).WaitAsync(Limits.Long));
        Assert.Equal([NoTests], _bench.Notices);

        await _bench.OpenAsync(EngineBench.Folder);
        Assert.Empty(await Engine.RunPathsAsync(["/w/web", "/w/gone"]).WaitAsync(Limits.Long)); // Nothing is on the disk.
        Assert.Empty(await Engine.RunPathsAsync([]).WaitAsync(Limits.Long));
        Assert.Empty(await Engine.RunProjectsAsync(["gone"]).WaitAsync(Limits.Long));
        Assert.Equal([NoTests, NoTests, NoTests, NoTests], _bench.Notices);
        Assert.All(_bench.Discoveries, told => Assert.DoesNotContain("None", told));
    }

    [Fact]
    public async Task No_projects_chosen_is_nothing_to_tell()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        Assert.Empty(await Engine.RunProjectsAsync([]).WaitAsync(Limits.Long));
        Assert.Empty(_bench.Notices);
    }

    [Fact]
    public async Task What_waits_for_the_first_search_ends_silently_when_it_is_cancelled_or_closed()
    {
        using var gate = new DiscoveryGate(_bench.Discovery);
        Engine.Open(EngineBench.Folder);
        await gate.ReachedAsync();
        using var cancellation = new CancellationTokenSource();
        var own = Engine.RunAllAsync(null, cancellation.Token);
        var others = Engine.RunPathsAsync(["/w/web"]);
        cancellation.Cancel();
        Assert.Empty(await own.WaitAsync(Limits.Long));
        Assert.False(others.IsCompleted);

        Engine.CancelRuns();
        Assert.Empty(await others.WaitAsync(Limits.Long));
        var closed = Engine.RunProjectsAsync(["web"]);
        Assert.False(closed.IsCompleted);
        Engine.Close();
        Assert.Empty(await closed.WaitAsync(Limits.Long));
        Assert.Empty(_bench.Notices);
        Assert.Empty(_bench.Runs.Started);
        Assert.Same(DiscoveryStatus.None, Engine.Discovery);
    }
}
