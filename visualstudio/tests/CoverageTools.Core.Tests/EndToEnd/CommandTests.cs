using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Watcher;

namespace CoverageTools.Core.Tests.EndToEnd;

/// <summary>Three projects run by commands of the settings, and what other programs write next to them.</summary>
[Collection(EndToEnd.Name)]
public sealed class CommandTests : IDisposable
{
    private const long Gib = 1L << 30;

    /// <summary>
    /// Says when it starts and ends, and covers one of the two lines of src.js. It waits until as many as it is told have started, and then long enough for
    /// one more, that should not run at the same time, to be seen.
    /// </summary>
    private const string Tool = """
        const fs = require('node:fs');
        const path = require('node:path');
        const [directory, log, name, together] = process.argv.slice(2);
        fs.appendFileSync(log, `start ${name}\n`);
        const waited = Date.now();
        const others = setInterval(() => {
          const started = fs.readFileSync(log, 'utf8').split('start ').length - 1;
          if (started < Number(together) && Date.now() - waited < 20000) return;
          clearInterval(others);
          setTimeout(() => {
            fs.writeFileSync(path.join(directory, 'lcov.info'), 'SF:src.js\nDA:1,1\nDA:2,0\nLF:2\nLH:1\nend_of_record\n');
            fs.appendFileSync(log, `end ${name}\n`);
          }, 1000);
        }, 20);
        """;

    private static readonly string[] Names = ["a", "b", "c"];

    private static readonly string[] InSequence = ["start a", "end a", "start b", "end b", "start c", "end c"];

    private readonly RealProject _project = new();
    private readonly string _log;

    /// <summary>How many should run at the same time.</summary>
    private int _together = 1;

    public CommandTests()
    {
        _log = _project.Folder + ".log";
        foreach (var name in Names)
        {
            _project.Write($"{name}/src.js", "exports.one = 1;\nexports.two = 2;\n");
            _project.Write($"{name}/tool.js", Tool);
        }
    }

    public void Dispose() => _project.Dispose();

    [Fact]
    public async Task One_after_the_other() =>
        Assert.Equal(InSequence, await RunAllAsync(new RunSettings(RunMode.Sequential, 0), new Machine(8, 16 * Gib, 12 * Gib)));

    [Fact]
    public async Task Two_at_a_time_where_there_is_room_for_two()
    {
        _together = 2;
        var events = await RunAllAsync(new RunSettings(RunMode.Parallel, 0), new Machine(4, 16 * Gib, 12 * Gib));
        Assert.Equal(["start a", "start b"], events.Take(2).Order());
        Assert.True(Array.IndexOf(events, "start c") > Math.Min(Array.IndexOf(events, "end a"), Array.IndexOf(events, "end b")));
        Assert.Equal(6, events.Length);
    }

    [Theory]
    [InlineData(0, 2, 12)]
    [InlineData(4, 8, 2)]
    public async Task In_parallel_but_without_room_one_after_the_other(int maxParallel, int cores, int free) =>
        Assert.Equal(InSequence, await RunAllAsync(new RunSettings(RunMode.Parallel, maxParallel), new Machine(cores, 16 * Gib, free * Gib)));

    [Fact]
    public async Task Cancelling_kills_what_runs_and_leaves_nothing_behind()
    {
        await OpenAsync(RunSettings.Default, null);
        var results = await _project.RunAsync(async engine =>
        {
            var run = engine.RunAllAsync();
            await Eventually.TrueAsync(() => new FileInfo(_log) is { Exists: true, Length: > 0 });
            engine.CancelRuns();
            return await run;
        });
        Assert.Equal([RunStatus.Cancelled, RunStatus.Cancelled, RunStatus.Cancelled], results.Select(result => result.Outcome.Status));
        Assert.True(_project.Engine.Coverage.IsEmpty);
        await Task.Delay(1500); // It would have ended by then.
        Assert.Equal("start a\n", await File.ReadAllTextAsync(_log));
    }

    [Fact]
    public async Task The_settings_of_the_folder_and_the_reports_that_others_write_are_taken_in_while_it_is_open()
    {
        await _project.OpenAsync();
        Assert.Empty(_project.Engine.Discovery.Projects);
        _project.Write(".vscode/settings.json", $$"""
            {
              // As VS Code has it, with a comma too many.
              "coverageTools.commands": { "a": "{{CommandOf("a").Replace("\\", "\\\\").Replace("\"", "\\\"")}}", },
            }
            """);
        await Eventually.TrueAsync(() => _project.Engine.Discovery.Projects.Count == 1);
        Assert.Equal(RunStatus.Ok, (await _project.RunAsync()).Status);
        _project.AssertLines("a/src.js", covered: [1], uncovered: [2]);

        _project.Write("b/coverage/lcov.info", "SF:src.js\nDA:1,0\nDA:2,5\nend_of_record\n");
        await Eventually.TrueAsync(() => _project.Covered.Length == 2);
        _project.AssertLines("b/src.js", covered: [2], uncovered: [1]);
        _project.AssertLines("a/src.js", covered: [1], uncovered: [2]);
    }

    private string CommandOf(string name) => $"node tool.js \"${{coverageDir}}\" \"{_log}\" {name} {_together}";

    private Task OpenAsync(RunSettings run, Machine? machine)
    {
        var commands = Names.Select(name => new KeyValuePair<string, string>(name, CommandOf(name))).ToArray();
        return _project.OpenAsync(new EngineSettings(Settings.Default with { Commands = commands }, run), machine);
    }

    /// <summary>Runs the three, and gives the order in which they started and ended.</summary>
    private async Task<string[]> RunAllAsync(RunSettings run, Machine machine)
    {
        await OpenAsync(run, machine);
        Assert.All(_project.Engine.Discovery.Projects, project => Assert.Equal(AdapterId.Custom, project.Adapter));
        var results = await _project.RunAsync(engine => engine.RunAllAsync());
        Assert.Equal([RunStatus.Ok, RunStatus.Ok, RunStatus.Ok], results.Select(result => result.Outcome.Status));
        foreach (var name in Names) Assert.Equal([new(1, 1), new(2, 0)], _project.CountsOf($"{name}/src.js"));
        return (await File.ReadAllTextAsync(_log)).TrimEnd().Split('\n');
    }
}
