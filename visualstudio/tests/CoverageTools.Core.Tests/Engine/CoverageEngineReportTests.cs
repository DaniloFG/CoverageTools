using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Tests.Watcher;

namespace CoverageTools.Core.Tests.Engine;

/// <summary>Whose the reports are that others write before their project is known.</summary>
public sealed class CoverageEngineReportTests : IDisposable
{
    private const string Report = "/w/web/coverage/lcov.info";

    private readonly EngineBench _bench = new();

    public CoverageEngineReportTests() => _bench.Load = _ => new([Covered(3)], "", 0);

    private CoverageEngine Engine => _bench.Engine;

    /// <summary>What is covered of what there is, by key.</summary>
    private IEnumerable<string> Coverage => Engine.Coverage.Projects.Select(project => $"{project.Key} {project.Summary.Statements}");

    private bool IsLoaded => _bench.Output.Any(line => line.StartsWith("Loaded " + Report, StringComparison.Ordinal));

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task A_report_written_during_the_first_search_is_of_its_project()
    {
        using var gate = await OpenAndHoldAsync();
        _bench.WriteNow(Report);
        _bench.Advance(5000);
        gate.Open();
        await UntilAsync(() => IsLoaded && Coverage.Any());
        Assert.Equal([$"web {new CoverageCount(3, 3)}"], Coverage);

        _bench.Load = _ => new([Covered(1)], "", 0);
        _bench.WriteNow(Report);
        await UntilAsync(() => Engine.Coverage.Summary.Statements != new CoverageCount(3, 3));
        Assert.Equal([$"web {new CoverageCount(1, 3)}"], Coverage);
    }

    [Fact]
    public async Task A_report_read_before_its_project_was_found_is_that_of_the_project_from_then_on()
    {
        _bench.Discovery.Projects = [EngineBench.Api];
        await _bench.OpenAsync(EngineBench.Folder);
        _bench.WriteNow(Report);
        await UntilAsync(() => IsLoaded && Coverage.Any());
        Assert.Equal([$"unowned:/w/web/coverage# {new CoverageCount(3, 3)}"], Coverage);

        _bench.Discovery.Projects = [EngineBench.Api, EngineBench.Web];
        await _bench.SearchAgainAsync();
        await UntilAsync(() => !Coverage.First().StartsWith("unowned:", StringComparison.Ordinal));
        Assert.Equal([$"web {new CoverageCount(3, 3)}"], Coverage);

        // What is no longer covered must show: the lines of the two are not added up.
        _bench.Runs.OnRun = run =>
        {
            run.Services.Coverage.Replace("web", [Covered(1)]);
            return Task.FromResult(new Core.Runner.RunOutcome(Core.Runner.RunStatus.Ok));
        };
        await Engine.RunProjectsAsync(["web"]).WaitAsync(Limits.Long);
        Assert.Equal([$"web {new CoverageCount(1, 3)}"], Coverage);
    }

    [Fact]
    public async Task A_first_search_that_fails_leaves_no_report_waiting()
    {
        _bench.Discovery.Projects = [];
        using var gate = await OpenAndHoldAsync(fails: true);
        _bench.WriteNow(Report);
        _bench.Advance(5000);
        Assert.False(IsLoaded);
        gate.Open();
        await UntilAsync(() => IsLoaded && Coverage.Any());
        Assert.Equal([$"unowned:/w/web/coverage# {new CoverageCount(3, 3)}"], Coverage);

        _bench.Discovery.Projects = [EngineBench.Web];
        await _bench.SearchAgainAsync();
        await UntilAsync(() => Coverage.SequenceEqual([$"web {new CoverageCount(3, 3)}"]));
    }

    [Fact]
    public async Task What_is_cleared_does_not_come_back_when_the_first_search_ends()
    {
        using var gate = await OpenAndHoldAsync();
        _bench.WriteNow(Report);
        _bench.Advance(5000);
        Engine.Clear();
        gate.Open();
        await SettledAsync();
        Assert.False(IsLoaded);
        Assert.Empty(Coverage);

        _bench.WriteNow(Report);
        await UntilAsync(() => IsLoaded && Coverage.Any());
        Assert.Equal([$"web {new CoverageCount(3, 3)}"], Coverage);
    }

    [Fact]
    public async Task Of_a_folder_that_is_no_longer_open_when_the_first_search_ends_nothing_is_read()
    {
        using var gate = await OpenAndHoldAsync();
        _bench.WriteNow(Report);
        Engine.Open(WorkspaceRoots.ForFolder("/x", PathRules.Posix));
        gate.Open();
        await SettledAsync();
        Assert.False(IsLoaded);
        Assert.Empty(Coverage);
    }

    [Fact]
    public async Task What_waited_for_the_projects_is_gone_with_what_was_closed()
    {
        using var gate = await OpenAndHoldAsync();
        _bench.WriteNow("/w/api/coverage/lcov.info");
        Engine.Close();
        gate.Open();
        Engine.Open(EngineBench.Folder);
        await Engine.WhenReadyAsync().WaitAsync(Limits.Long);
        _bench.Advance(5000);

        _bench.WriteNow(Report);
        await UntilAsync(() => IsLoaded && Coverage.Any());
        Assert.Single(_bench.Output, line => line.StartsWith("Loaded ", StringComparison.Ordinal));
    }

    private static FileCoverage Covered(int lines)
    {
        var file = new FileBuilder("/w/web/a.js");
        for (var line = 1; line <= 3; line++) file.AddLine(line, line <= lines ? 1 : 0);
        return file.Build();
    }

    /// <summary>Opens the folder, whose first search does not end before the gate is opened.</summary>
    private async Task<DiscoveryGate> OpenAndHoldAsync(bool fails = false)
    {
        var gate = new DiscoveryGate(_bench.Discovery);
        if (fails)
        {
            var search = _bench.Discovery.OnDiscover!;
            _bench.Discovery.OnDiscover = (request, files, cancellationToken) =>
            {
                search(request, files, cancellationToken);
                throw new InvalidOperationException("no luck");
            };
        }
        Engine.Open(EngineBench.Folder);
        await gate.ReachedAsync();
        return gate;
    }

    /// <summary>Lets the time go by until it is so.</summary>
    private Task UntilAsync(Func<bool> isSo) => Eventually.TrueAsync(() =>
    {
        _bench.Advance(750);
        return isSo();
    });

    /// <summary>Waits for all that is still to come.</summary>
    private async Task SettledAsync()
    {
        await Engine.WhenReadyAsync().WaitAsync(Limits.Long);
        await _bench.SettleAsync();
        _bench.Advance(5000);
        await _bench.SettleAsync();
        _bench.Advance(5000);
        Assert.Equal(0, _bench.Clock.Waiting);
    }
}
