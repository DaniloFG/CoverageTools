using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Tests.Watcher;

namespace CoverageTools.Core.Tests.Engine;

/// <summary>What is covered and when that is told. The runs are only a way to cover something at a given moment.</summary>
[Trait(Phase.Name, Phase.Integration)]
public sealed class CoverageEngineCoverageTests : IDisposable
{
    private readonly EngineBench _bench = new();

    private CoverageEngine Engine => _bench.Engine;

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task Running_a_project_does_not_erase_the_others()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        await Engine.RunProjectsAsync(["api"]).WaitAsync(Limits.Long);
        await Engine.RunProjectsAsync(["web"]).WaitAsync(Limits.Long);
        await Engine.RunProjectsAsync(["api"]).WaitAsync(Limits.Long);
        Assert.Equal(["/w/api/a.js", "/w/api/a.js /w/web/a.js", "/w/api/a.js /w/web/a.js"], _bench.Coverages);
        Assert.Equal(["api", "web"], Engine.Coverage.Projects.Select(project => project.Key));
        // Told already: nothing is left to wait for but the end of the tails.
        _bench.Advance(2000);
        Assert.Equal(0, _bench.Clock.Waiting);
        await _bench.SearchAgainAsync();
        Assert.Equal(3, _bench.Coverages.Length);
    }

    [Fact]
    public async Task A_burst_of_changes_is_told_once_when_it_has_been_quiet()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        await RunHeldAsync(async run =>
        {
            for (var i = 0; i < 5; i++)
            {
                run.Cover($"{i}.js");
                _bench.Advance(149);
            }
            Assert.Same(CoverageSnapshot.Empty, Engine.Coverage);
            _bench.Advance(1);
            Assert.Equal(["/w/web/4.js"], Engine.Coverage.Files.Select(file => file.Path));
            await _bench.ToldAsync("coverage /w/web/4.js");
            Assert.Single(_bench.Coverages);

            run.Cover("5.js");
            _bench.Advance(150);
            await _bench.ToldAsync("coverage /w/web/5.js");
            Assert.Equal(2, _bench.Coverages.Length);
        });
        Assert.Equal(2, _bench.Coverages.Length);
    }

    [Fact]
    public async Task What_is_cleared_is_gone_at_once_and_comes_back_with_the_next_run()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        await Engine.RunAllAsync().WaitAsync(Limits.Long);
        Engine.Clear();
        await _bench.ToldAsync("coverage ");
        Assert.Empty(Engine.Coverage.Files);
        Assert.Empty(Engine.Coverage.Projects);
        Engine.Clear();
        await Engine.RunProjectsAsync(["web"]).WaitAsync(Limits.Long);
        Assert.Equal(["/w/api/a.js /w/web/a.js", "", "/w/web/a.js"], _bench.Coverages);
    }

    [Fact]
    public async Task What_is_closed_takes_its_coverage_with_it()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        await RunHeldAsync(run =>
        {
            run.Cover();
            _bench.Advance(150);
            run.Cover("b.js");
            Assert.Equal(["/w/web/a.js"], Engine.Coverage.Files.Select(file => file.Path));
            Engine.Close();
            Assert.Same(CoverageSnapshot.Empty, Engine.Coverage);
            return Task.CompletedTask;
        });
        _bench.Advance(5000);
        await _bench.OpenAsync(EngineBench.Folder);
        Assert.Same(CoverageSnapshot.Empty, Engine.Coverage);
        Assert.Equal("", _bench.Coverages.Last());
        Assert.DoesNotContain(_bench.Coverages, told => told.Contains("b.js"));
        Assert.Equal(0, _bench.Clock.Waiting);
    }

    [Fact]
    public async Task Other_roots_keep_the_coverage()
    {
        await _bench.OpenAsync(EngineBench.Solution("/w/api"));
        await Engine.RunAllAsync().WaitAsync(Limits.Long);
        var coverage = Engine.Coverage;
        await _bench.OpenAsync(EngineBench.Solution("/w/api", "/x/lib"));
        Assert.Same(coverage, Engine.Coverage);
        Assert.Single(_bench.Coverages);
    }

    /// <summary>Runs a project and does this while it is under way.</summary>
    private async Task RunHeldAsync(Func<StartedRun, Task> action)
    {
        _bench.Runs.OnRun = async run =>
        {
            await action(run);
            return new RunOutcome(RunStatus.Ok);
        };
        var result = Assert.Single(await Engine.RunProjectsAsync(["web"]).WaitAsync(Limits.Long));
        Assert.True(result.Outcome.Status is RunStatus.Ok, result.Outcome.Message);
    }
}
