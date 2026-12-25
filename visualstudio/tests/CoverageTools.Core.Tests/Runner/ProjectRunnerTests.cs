using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Runner;

/// <summary>
/// With an adapter, processes, reports and coverage made up here; only the folders are real. A report has a line for each source file: its name
/// and how often each of its lines ran. One that begins with an exclamation mark cannot be read, and one that is a question mark and a number is
/// about so many files, none of which was found.
/// </summary>
public sealed class ProjectRunnerTests : IDisposable
{
    private const string Hint = "Install the coverage tool.";

    private readonly TemporaryFolder _folder = new();
    private readonly ConcurrentQueue<string> _events = new();
    private readonly ConcurrentQueue<string> _temporaryFolders = new();
    private readonly ConcurrentQueue<string> _output = new();
    private readonly List<IReadOnlyList<string>> _roots = [];
    private readonly Dictionary<string, Func<Action<string>, CancellationToken, Task<int?>>> _programs = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly Project _project;
    private Func<PlanContext, RunTarget, Task<RunPlan>> _plan;
    private ProjectRunnerServices _services;
    private int _steps;

    public ProjectRunnerTests()
    {
        Directory.CreateDirectory(_folder.At("temp"));
        _project = new Project { Key = "project:web", Adapter = AdapterId.NodeGeneric, Directory = _folder.At("web"), Name = "web", SupportsPartial = true };
        _plan = (context, _) => Task.FromResult(PlanOf(context.TempDirectory, Writes(context, "lcov.info", "a.js 1 0")));
        _services = new ProjectRunnerServices
        {
            Adapters = new[] { AdapterId.NodeGeneric, AdapterId.DotnetMtp }.ToDictionary(id => id, IAdapter (_) => new Adapter(this)),
            Processes = new Processes(this),
            Reports = new Reports(this),
            Coverage = new Coverage(this),
            MakeReader = () => new MemoryReader(),
            Suppress = key =>
            {
                _events.Enqueue($"suppress {key}");
                return new Release(() => _events.Enqueue("release"));
            },
            Options = new EngineOptions { C8Bin = "/extension/c8.js", TempDirectory = _folder.At("temp") },
        };
    }

    public void Dispose()
    {
        _stop.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task A_full_run_replaces_the_coverage_of_the_project()
    {
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        Assert.Equal(["suppress project:web", "plan", "step1", "replace project:web: a.js 1 0", "release"], _events);
    }

    [Fact]
    public async Task A_partial_run_adds_to_it()
    {
        RunTarget? planned = null;
        var target = RunTarget.Partial([_folder.At("web/a.test.js")]);
        _plan = (context, asked) =>
        {
            planned = asked;
            return Task.FromResult(PlanOf(context.TempDirectory, Writes(context, "lcov.info", "a.js 5 0")));
        };
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync(target));
        Assert.Same(target, planned);
        Assert.Equal(["suppress project:web", "plan", "step1", "union project:web: a.js 5 0", "release"], _events);
    }

    [Fact]
    public async Task The_coverage_is_loaded_when_tests_fail()
    {
        PlanSteps(context => [Writes(context, "lcov.info", "a.js 1", code: 1)]);
        Assert.Equal(new RunOutcome(RunStatus.TestsFailed, "A step exited with code 1"), await RunAsync());
        Assert.Contains("replace project:web: a.js 1", _events);
    }

    [Fact]
    public async Task A_step_that_fails_does_not_stop_the_others_and_the_first_one_counts()
    {
        PlanSteps(context => [Program(code: 2), Program(code: 3), Writes(context, "lcov.info", "a.js 1")]);
        Assert.Equal(new RunOutcome(RunStatus.TestsFailed, "A step exited with code 2"), await RunAsync());
        Assert.Equal(["step1", "step2", "step3", "replace project:web: a.js 1"], _events.Skip(2).Take(4));
    }

    [Theory]
    [InlineData(null, "A step was terminated")]
    [InlineData(unchecked((int)0xC0000005), "A step exited with code 3221225477")]
    public async Task How_a_step_failed_is_told(int? code, string message)
    {
        PlanSteps(context => [Program(code: code), Writes(context, "lcov.info", "a.js 1", code: 1)]);
        Assert.Equal(new RunOutcome(RunStatus.TestsFailed, message), await RunAsync());
    }

    [Fact]
    public async Task A_step_with_nothing_to_do_may_fail()
    {
        PlanSteps(context => [Program(code: 1) with { IgnoreFailure = true }, Writes(context, "lcov.info", "a.js 1")]);
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
    }

    [Fact]
    public async Task Without_a_report_there_is_a_hint_and_the_coverage_stays()
    {
        PlanSteps(_ => [Program()]);
        Assert.Equal(new RunOutcome(RunStatus.NoReport, Hint: Hint), await RunAsync());
        Assert.Equal(["suppress project:web", "plan", "step1", "release"], _events);
    }

    [Fact]
    public async Task A_plan_without_steps_runs_nothing_and_its_hint_says_why()
    {
        PlanSteps(context =>
        {
            File.WriteAllText(Path.Combine(context.TempDirectory, "lcov.info"), "a.js 1");
            return [];
        });
        Assert.Equal(new RunOutcome(RunStatus.NoReport, Hint: Hint), await RunAsync());
        Assert.Equal(["suppress project:web", "plan", "release"], _events);
        Assert.Empty(_output);
    }

    [Fact]
    public async Task A_report_that_cannot_be_read_changes_nothing()
    {
        PlanSteps(context => [Writes(context, "lcov.info", "!Truncated LCOV")]);
        var outcome = await RunAsync();
        Assert.Equal(new RunOutcome(RunStatus.BadReport, $"{Path.Combine(_temporaryFolders.Single(), "lcov.info")}: Truncated LCOV"), outcome);
        Assert.Equal(["suppress project:web", "plan", "step1", "release"], _events);
        AssertNothingIsLeft();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_report_about_files_that_are_not_there_changes_nothing_and_the_output_says_so(bool isFull)
    {
        PlanSteps(context => [Writes(context, "lcov.info", "?2")]);
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync(isFull ? RunTarget.Full : RunTarget.Partial(["/w"])));
        Assert.Equal(["suppress project:web", "plan", "step1", "release"], _events);
        Assert.Equal(
            $"Kept the earlier coverage: none of the 2 file(s) in {Path.Combine(_temporaryFolders.Single(), "lcov.info")} could be found in the workspace "
            + "(paths outside the workspace, or files that no longer exist).\n",
            _output.Last());
    }

    [Fact]
    public async Task Of_several_reports_all_are_named_when_none_of_their_files_is_there_and_nothing_is_said_when_one_is()
    {
        var second = "?2";
        _plan = (context, _) => Task.FromResult(PlanOf(
            context.TempDirectory, Writes(context, "1/lcov.info", "?2"), Writes(context, "2/lcov.info", second)) with { UnionReports = true });
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        Assert.Matches(
            @"^Kept the earlier coverage: none of the 4 file\(s\) in .+lcov\.info, .+lcov\.info could be found in the workspace ", _output.Last());
        Assert.DoesNotContain(_events, text => text.StartsWith("replace"));

        _output.Clear();
        second = "a.js 1";
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        Assert.DoesNotContain(_output, text => text.Contains("Kept"));
        Assert.Contains("replace project:web: a.js 1", _events);
    }

    [Fact]
    public async Task A_report_without_files_leaves_the_project_without_coverage()
    {
        PlanSteps(context => [Writes(context, "lcov.info", "?0")]);
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        Assert.Contains("replace project:web: ", _events);
        Assert.DoesNotContain(_output, text => text.Contains("Kept"));
    }

    [Fact]
    public async Task The_best_report_counts_and_one_that_cannot_be_read_gives_way_to_the_next()
    {
        PlanSteps(context =>
        [
            Writes(context, "deep/er/coverage-final.json", "!Not a coverage report"), Writes(context, "coverage.xml", "a.js 2"),
            Writes(context, "lcov.info", "a.js 3"), Writes(context, ".coverage", "SQLite format 3"),
        ]);
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        Assert.Contains("replace project:web: a.js 2", _events);
        Assert.Equal(2, _roots.Count);
        Assert.DoesNotContain(_output, text => text.Contains("Warning"));
    }

    [Fact]
    public async Task When_none_can_be_read_all_of_them_are_told()
    {
        PlanSteps(context => [Writes(context, "lcov.info", "!cut short"), Writes(context, "coverage.xml", "!<testsuites/>")]);
        var outcome = await RunAsync();
        var temp = _temporaryFolders.Single();
        Assert.Equal(RunStatus.BadReport, outcome.Status);
        Assert.Equal($"{Path.Combine(temp, "coverage.xml")}: <testsuites/>\n{Path.Combine(temp, "lcov.info")}: cut short", outcome.Message);
    }

    [Fact]
    public async Task In_the_folder_of_the_project_only_what_the_run_wrote_counts()
    {
        var report = _folder.Write("web/coverage/lcov.info", "a.js 1");
        _folder.Write("web/node_modules/dep/lcov.info", "dep.js 1");
        PlanSteps(_ => [Program()], _project.Directory);
        Assert.Equal(new RunOutcome(RunStatus.NoReport, Hint: Hint), await RunAsync());

        // As a clock that is behind, or a report that is copied, would have it.
        PlanSteps(
            _ => [Program(_ => File.WriteAllText(report, "a.js 4 0")), Program(_ => File.SetLastWriteTimeUtc(report, DateTime.UtcNow.AddHours(-1)))],
            _project.Directory);
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        Assert.Contains("replace project:web: a.js 4 0", _events);
        Assert.Equal("a.js 4 0", File.ReadAllText(report));
    }

    [Fact]
    public async Task What_the_plan_itself_leaves_in_the_temporary_folder_counts()
    {
        PlanSteps(context =>
        {
            File.WriteAllText(Path.Combine(context.TempDirectory, "lcov.info"), "a.js 7");
            return [Program()];
        });
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        Assert.Contains("replace project:web: a.js 7", _events);
    }

    [Fact]
    public async Task Each_run_has_a_folder_of_its_own_that_is_removed()
    {
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => RunAsync())).Soon();
        Assert.All(outcomes, outcome => Assert.Equal(RunStatus.Ok, outcome.Status));
        Assert.Equal(8, _temporaryFolders.Distinct().Count());
        Assert.All(_temporaryFolders, folder =>
        {
            Assert.True(Path.IsPathRooted(folder));
            Assert.Equal(_folder.At("temp"), Path.GetDirectoryName(folder));
            Assert.StartsWith("coverage-tools-", Path.GetFileName(folder));
        });
        AssertNothingIsLeft();
    }

    [Fact]
    public async Task The_temporary_folder_may_have_spaces_and_accents()
    {
        var temp = Directory.CreateDirectory(_folder.At("temp base ção 日本")).FullName;
        _services = _services with { Options = _services.Options with { TempDirectory = temp + Path.DirectorySeparatorChar } };
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        Assert.Equal(temp, Path.GetDirectoryName(_temporaryFolders.Single()));
        Assert.Empty(Directory.GetFileSystemEntries(temp));
    }

    [Fact]
    public async Task Without_a_temporary_folder_nothing_is_run()
    {
        var temp = _folder.At("nowhere");
        _services = _services with { Options = _services.Options with { TempDirectory = temp } };
        var outcome = await RunAsync();
        Assert.Equal(RunStatus.SpawnError, outcome.Status);
        Assert.StartsWith("Could not prepare the run: ", outcome.Message);
        Assert.Contains(temp, outcome.Message);
        Assert.Empty(_events);
        Assert.False(Directory.Exists(temp));
    }

    [Fact]
    public async Task When_the_watcher_cannot_be_told_nothing_is_run()
    {
        _services = _services with { Suppress = _ => throw new InvalidOperationException("no watcher") };
        Assert.Equal(new RunOutcome(RunStatus.SpawnError, "Could not prepare the run: no watcher"), await RunAsync());
        Assert.Empty(_events);
        AssertNothingIsLeft();
    }

    [Fact]
    public async Task When_the_watcher_cannot_be_told_of_the_end_the_folder_is_still_removed()
    {
        _services = _services with { Suppress = _ => new Release(() => throw new InvalidOperationException("no watcher")) };
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        AssertNothingIsLeft();
    }

    [Fact]
    public async Task A_program_that_cannot_be_started_ends_the_run()
    {
        PlanSteps(context => [new CommandSpec("nothing", ["a"], _project.Directory), Writes(context, "lcov.info", "a.js 1")]);
        Assert.Equal(new RunOutcome(RunStatus.SpawnError, "Could not start nothing: no such program", Hint), await RunAsync());
        Assert.Equal(["suppress project:web", "plan", "release"], _events);
        Assert.Equal(["> nothing a\n"], _output);
        AssertNothingIsLeft();
    }

    [Fact]
    public async Task A_plan_that_fails_ends_the_run()
    {
        _plan = (_, _) => throw new InvalidOperationException("plan failed");
        Assert.Equal(new RunOutcome(RunStatus.SpawnError, "plan failed"), await RunAsync());
        Assert.Equal(["suppress project:web", "plan", "release"], _events);
        AssertNothingIsLeft();
    }

    [Fact]
    public async Task A_project_of_a_tool_that_is_not_known_cannot_be_run()
    {
        _services = _services with { Adapters = new Dictionary<AdapterId, IAdapter>() };
        Assert.Equal(new RunOutcome(RunStatus.SpawnError, "No adapter for node-generic"), await RunAsync());
        Assert.Empty(_events);
    }

    [Fact]
    public async Task Whatever_else_goes_wrong_is_an_outcome_too()
    {
        var services = _services;
        _services = services with { MakeReader = () => throw new InvalidOperationException("no reader") };
        Assert.Equal(new RunOutcome(RunStatus.SpawnError, "no reader"), await RunAsync());

        _services = services with { Coverage = new Coverage(this, new InvalidOperationException("no room")) };
        Assert.Equal(new RunOutcome(RunStatus.SpawnError, "no room"), await RunAsync());

        _services = services;
        var context = new RunContext(Settings.Default, [], _ => throw new InvalidOperationException("no pane"));
        Assert.Equal(
            new RunOutcome(RunStatus.SpawnError, "no pane"),
            await new ProjectRunner(_services).RunAsync(new RunItem(_project, RunTarget.Full), context, _stop.Token).Soon());
        Assert.Equal(3, _events.Count(text => text == "release"));
        AssertNothingIsLeft();
    }

    [Fact]
    public async Task Cancelled_before_it_starts_nothing_happens()
    {
        _stop.Cancel();
        Assert.Equal(new RunOutcome(RunStatus.Cancelled), await RunAsync());
        Assert.Empty(_events);
        Assert.Empty(_temporaryFolders);
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("failing plan")]
    [InlineData("step")]
    [InlineData("reading")]
    [InlineData("failing reading")]
    [InlineData("last reading")]
    public async Task Cancelled_at_any_moment_it_changes_nothing(string moment)
    {
        _plan = (context, _) =>
        {
            if (moment.EndsWith("plan")) _stop.Cancel();
            if (moment == "failing plan") throw new InvalidOperationException("the probe gave nothing");
            return Task.FromResult(PlanOf(
                context.TempDirectory,
                Writes(context, "lcov.info", "a.js 1", then: _ =>
                {
                    if (moment == "step") _stop.Cancel();
                }),
                Program()));
        };
        _services = _services with
        {
            Reports = new Reports(this, () =>
            {
                if (!moment.EndsWith("reading")) return;
                _stop.Cancel();
                if (moment == "reading") _stop.Token.ThrowIfCancellationRequested();
                if (moment == "failing reading") throw new ReportParseException("cut short");
            }),
        };
        Assert.Equal(new RunOutcome(RunStatus.Cancelled), await RunAsync());
        string[] steps = moment.EndsWith("plan") ? [] : moment == "step" ? ["step1"] : ["step1", "step2"];
        Assert.Equal(["suppress project:web", "plan", .. steps, "release"], _events);
        AssertNothingIsLeft();
    }

    [Fact]
    public async Task Relative_paths_are_looked_for_in_the_project_first()
    {
        var project = _project with { WorkspaceFolder = _folder.At("second") };
        var context = new RunContext(Settings.Default, [_folder.At("first"), _folder.At("second"), _project.Directory, _folder.At("third")], _output.Enqueue);
        await new ProjectRunner(_services).RunAsync(new RunItem(project, RunTarget.Full), context, _stop.Token).Soon();
        Assert.Equal([_project.Directory, _folder.At("second"), _folder.At("first"), _folder.At("third")], _roots.Single());

        await new ProjectRunner(_services).RunAsync(new RunItem(_project, RunTarget.Full), context with { Roots = [] }, _stop.Token).Soon();
        Assert.Equal([_project.Directory], _roots[1]);
    }

    [Fact]
    public async Task The_adapter_gets_what_it_plans_with()
    {
        var settings = Settings.Default with { NodeExtraArgs = ["--x"] };
        var readers = new List<IFileReader>();
        PlanContext? given = null;
        _plan = async (context, _) =>
        {
            given = context;
            readers.Add(context.Files);
            var probe = await context.Probe(Program(output => { output("v20"); output(".1\n"); }, code: 4), _stop.Token);
            Assert.Equal(new ProbeResult(4, "v20.1\n"), probe);
            await Assert.ThrowsAsync<ProcessStartException>(() => context.Probe(new CommandSpec("nothing", [], _project.Directory), _stop.Token));
            return PlanOf(context.TempDirectory);
        };
        for (var i = 0; i < 2; i++) await RunAsync(settings: settings);
        Assert.Same(settings, given!.Settings);
        Assert.Equal("/extension/c8.js", given.C8Bin);
        Assert.Equal(Environment.GetEnvironmentVariable("PATH"), given.SearchPath);
        Assert.NotSame(readers[0], readers[1]);
        // What answers a question is not for the user.
        Assert.Empty(_output);
    }

    [Fact]
    public async Task The_output_has_the_commands_and_what_they_print()
    {
        PlanSteps(context =>
        [
            Program(output => { output("one "); output("two\n"); }) with
            {
                Arguments = ["test", "a b.csproj", "", "it's", "C:\\x y\\", "\"", "\ufeff", "a\\b", "\u00a0é", "\u0085"],
            },
            new CommandSpec("npm test \"--\" -- 'a  b'", ["ignored"], _project.Directory) { Shell = true },
        ]);
        _programs["npm test \"--\" -- 'a  b'"] = (output, _) =>
        {
            output("three");
            return Task.FromResult<int?>(0);
        };
        await RunAsync();
        Assert.Equal(
            [
                "> step1 test \"a b.csproj\" \"\" \"it's\" \"C:\\\\x y\\\\\" \"\\\"\" \"\ufeff\" a\\b \"\u00a0é\" \u0085\n", "one ", "two\n",
                "> npm test \"--\" -- 'a  b'\n", "three",
            ],
            _output);
    }

    [Theory]
    [InlineData("Tests: 3 passed, 3 total\nJest: \"global\" coverage threshold for lines (90%) not met: 50%", 1, RunStatus.ThresholdNotMet)]
    [InlineData("Tests: 2 failed, 3 passed\nJest: \"global\" coverage threshold for lines (90%) not met: 50%", 1, RunStatus.TestsFailed)]
    [InlineData("Jest: \"global\" coverage threshold for lines (90%) not met: 50%", null, RunStatus.ThresholdNotMet)]
    [InlineData("Jest: \"global\" coverage threshold for lines (90%) not met: 50%", 0, RunStatus.Ok)]
    [InlineData("done", 1, RunStatus.TestsFailed)]
    public async Task A_threshold_that_was_not_met_is_no_failure_of_the_tests(string printed, int? code, RunStatus status)
    {
        // Wherever a chunk ends.
        PlanSteps(context => [Writes(context, "lcov.info", "a.js 1", code, output => Array.ForEach(printed.ToCharArray(), c => output(c.ToString())))]);
        var outcome = await RunAsync();
        Assert.Equal(status, outcome.Status);
        if (status == RunStatus.ThresholdNotMet) Assert.Equal("The coverage threshold was not met", outcome.Message);
        Assert.Contains("replace project:web: a.js 1", _events);
    }

    [Theory]
    [InlineData(32_768, RunStatus.ThresholdNotMet)]
    [InlineData(32_769, RunStatus.TestsFailed)]
    public async Task Only_the_end_of_the_output_tells_a_threshold(int length, RunStatus status)
    {
        const string Message = "fail-under";
        PlanSteps(context => [Writes(context, "lcov.info", "a.js 1", code: 2, output =>
        {
            for (var i = 0; i < 40; i++) output("1 failed" + new string('.', 5000));
            // With less than twice the end behind it, the message is not dropped as the output comes in: only the reading of it cuts it.
            output(new string('.', 100_000));
            output(new string('.', 20_000));
            output(Message);
            for (var rest = length - Message.Length; rest > 0; rest -= 1000) output(new string('.', Math.Min(rest, 1000)));
        })]);
        Assert.Equal(status, (await RunAsync()).Status);
    }

    [Fact]
    public async Task The_reports_of_a_selection_that_was_split_are_added_up()
    {
        _plan = (context, _) => Task.FromResult(PlanOf(
            context.TempDirectory,
            Writes(context, "part-1/lcov.info", "a.js 1 0\nb.js 1"), Writes(context, "part-2/lcov.info", "a.js 2 1\nc.js 1")) with { UnionReports = true });
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync(RunTarget.Partial(["/w"])));
        Assert.Contains("union project:web: a.js 3 1, b.js 1, c.js 1", _events.Select(Ordered));
        Assert.Single(_events, text => text.StartsWith("union"));
        Assert.DoesNotContain(_output, text => text.Contains("Warning"));
    }

    [Fact]
    public async Task So_are_those_of_a_whole_run_without_the_other_formats()
    {
        _plan = (context, _) => Task.FromResult(PlanOf(
            context.TempDirectory,
            Program(_ =>
            {
                Write(context, "1/coverage.cobertura.xml", "a.cs 1 0 0");
                Write(context, "2/coverage.cobertura.xml", "a.cs 0 1 0");
                Write(context, "lcov.info", "a.cs 0 0 9");
            })) with { UnionReports = true });
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        Assert.Contains("replace project:web: a.cs 1 1 0", _events);
        Assert.DoesNotContain(_output, text => text.Contains("Warning"));
    }

    [Theory]
    [InlineData(3, "a.js 1", "", "", "1 of 3")]
    [InlineData(3, "a.js 1", "!cut short", "", "1 of 3")]
    [InlineData(2, "a.js 1", "!cut short", "", "1 of 2")]
    [InlineData(1, "a.js 1", "!cut short", "b.js 1", "2 of 3")]
    public async Task It_is_told_when_some_of_them_are_missing(int steps, string first, string second, string third, string loaded)
    {
        _plan = (context, _) => Task.FromResult(PlanOf(
            context.TempDirectory,
            Enumerable.Range(0, steps - 1).Select(_ => Program()).Append(Program(_ =>
            {
                foreach (var (text, i) in new[] { first, second, third }.Select((text, i) => (text, i)))
                    if (text.Length > 0) Write(context, $"{i}/lcov.info", text);
            })).ToArray()) with { UnionReports = true });
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        Assert.Equal($"Warning: {loaded} coverage reports were loaded; coverage of some selected tests is missing.\n", _output.Last());
    }

    [Fact]
    public async Task When_none_of_them_can_be_read_no_other_format_is()
    {
        _plan = (context, _) => Task.FromResult(PlanOf(
            context.TempDirectory, Writes(context, "coverage.xml", "!cut short"), Writes(context, "lcov.info", "a.js 1")) with { UnionReports = true });
        Assert.Equal(RunStatus.BadReport, (await RunAsync()).Status);
        Assert.Equal(["suppress project:web", "plan", "step1", "step2", "release"], _events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_selection_in_which_the_testing_platform_finds_no_test_says_so_and_changes_nothing(bool isReported)
    {
        PlanSteps(context => [isReported ? Writes(context, "lcov.info", "a.js 0", code: 8) : Program(code: 8)]);
        Assert.Equal(new RunOutcome(RunStatus.NoReport, Hint: "No test matched the selection."), await RunOnTestingPlatformAsync(RunTarget.Partial(["/w"])));
        Assert.Equal(["suppress project:web", "plan", "step1", "release"], _events);
    }

    [Theory]
    [InlineData(0, RunStatus.Ok, null)]
    [InlineData(2, RunStatus.TestsFailed, "A step exited with code 2")]
    public async Task A_run_without_a_test_among_those_of_a_split_selection_is_no_failure_and_lacks_no_report(int code, RunStatus status, string? message)
    {
        _plan = (context, _) => Task.FromResult(PlanOf(
            context.TempDirectory, Program(code: 8), Writes(context, "lcov.info", "a.js 3", code), Program(code: 8)) with { UnionReports = true });
        Assert.Equal(new RunOutcome(status, message), await RunOnTestingPlatformAsync(RunTarget.Partial(["/w"])));
        Assert.Contains("union project:web: a.js 3", _events);
        Assert.DoesNotContain(_output, text => text.Contains("Warning"));
    }

    [Fact]
    public async Task Its_exit_code_is_a_failure_like_any_other_in_a_full_run_and_from_another_tool()
    {
        PlanSteps(context => [Writes(context, "lcov.info", "a.js 1", code: 8)]);
        var failure = new RunOutcome(RunStatus.TestsFailed, "A step exited with code 8");
        Assert.Equal(failure, await RunOnTestingPlatformAsync(RunTarget.Full));
        Assert.Equal(failure, await RunAsync(RunTarget.Partial(["/w"])));
    }

    [Fact]
    public async Task What_is_read_only_is_removed_too_and_what_a_link_leads_to_stays()
    {
        var kept = _folder.Write("elsewhere/kept.txt", "");
        File.SetAttributes(kept, FileAttributes.ReadOnly);
        PlanSteps(context =>
        [
            Writes(context, "lcov.info", "a.js 1", then: _ =>
            {
                Write(context, "deep/er/asset.png", "");
                File.SetAttributes(Path.Combine(context.TempDirectory, "deep", "er", "asset.png"), FileAttributes.ReadOnly);
                File.SetAttributes(Path.Combine(context.TempDirectory, "deep", "er"), FileAttributes.ReadOnly);
                Links.Make(Path.Combine(context.TempDirectory, "deep", "link"), Path.GetDirectoryName(kept)!);
            }),
        ]);
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        AssertNothingIsLeft();
        Assert.True((File.GetAttributes(kept) & FileAttributes.ReadOnly) != 0);
        File.SetAttributes(kept, FileAttributes.Normal);
    }

    /// <summary>As Windows does for an instant after a process was killed, or while something looks for viruses.</summary>
    [WindowsFact]
    public async Task A_folder_that_something_still_holds_is_removed_a_moment_later()
    {
        FileStream? held = null;
        PlanSteps(context => [Writes(context, "lcov.info", "a.js 1", then: _ => held = File.OpenRead(Path.Combine(context.TempDirectory, "lcov.info")))]);
        _services = _services with { Suppress = _ => new Release(() => Task.Delay(50).ContinueWith(_ => held!.Dispose(), TaskScheduler.Default)) };
        Assert.Equal(new RunOutcome(RunStatus.Ok), await RunAsync());
        AssertNothingIsLeft();
    }

    private Task<RunOutcome> RunAsync(RunTarget? target = null, Settings? settings = null) =>
        RunAsync(_project, target ?? RunTarget.Full, settings ?? Settings.Default);

    /// <summary>With a project whose tests run on Microsoft.Testing.Platform.</summary>
    private Task<RunOutcome> RunOnTestingPlatformAsync(RunTarget target) =>
        RunAsync(_project with { Adapter = AdapterId.DotnetMtp }, target, Settings.Default);

    private Task<RunOutcome> RunAsync(Project project, RunTarget target, Settings settings) => new ProjectRunner(_services)
        .RunAsync(new RunItem(project, target), new RunContext(settings, [_folder.Path], _output.Enqueue), _stop.Token)
        .Soon();

    private static RunPlan PlanOf(string search, params CommandSpec[] steps) => new() { Steps = steps, ReportSearchDirectory = search, Hint = Hint };

    private void PlanSteps(Func<PlanContext, CommandSpec[]> steps, string? search = null) =>
        _plan = (context, _) => Task.FromResult(PlanOf(search ?? context.TempDirectory, steps(context)));

    /// <summary>A step that does something and ends.</summary>
    private CommandSpec Program(Action<Action<string>>? run = null, int? code = 0)
    {
        lock (_programs)
        {
            var name = $"step{++_steps}";
            _programs[name] = (output, _) =>
            {
                run?.Invoke(output);
                return Task.FromResult(code);
            };
            return new CommandSpec(name, [], _project.Directory);
        }
    }

    private CommandSpec Writes(PlanContext context, string report, string text, int? code = 0, Action<Action<string>>? then = null) => Program(
        output =>
        {
            Write(context, report, text);
            then?.Invoke(output);
        },
        code);

    private static void Write(PlanContext context, string report, string text)
    {
        var path = Path.GetFullPath(Path.Combine(context.TempDirectory, report));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>The files of reports that were found in an order that is not told.</summary>
    private static string Ordered(string @event)
    {
        var start = @event.IndexOf(": ", StringComparison.Ordinal) + 2;
        return start < 2 ? @event : @event[..start] + string.Join(", ", @event[start..].Split(", ").Order(StringComparer.Ordinal));
    }

    private void AssertNothingIsLeft() => Assert.Empty(Directory.GetFileSystemEntries(_folder.At("temp")));

    private sealed class Adapter(ProjectRunnerTests test) : IAdapter
    {
        public AdapterId Id => AdapterId.NodeGeneric;

        public Project? Detect(string candidate, IFileReader files) => null;

        public bool IsTestFile(Project project, string path, IFileReader files) => false;

        public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken)
        {
            Assert.True(Directory.Exists(context.TempDirectory));
            Assert.Equal(test._stop.Token, cancellationToken);
            test._temporaryFolders.Enqueue(context.TempDirectory);
            test._events.Enqueue("plan");
            return test._plan(context, target);
        }
    }

    private sealed class Processes(ProjectRunnerTests test) : IProcessRunner
    {
        public Task<int?> RunAsync(CommandSpec spec, Action<string> onOutput, CancellationToken cancellationToken)
        {
            Assert.Equal(test._stop.Token, cancellationToken);
            Func<Action<string>, CancellationToken, Task<int?>>? program;
            lock (test._programs)
                if (!test._programs.TryGetValue(spec.Command, out program)) throw new ProcessStartException("no such program");
            test._events.Enqueue(spec.Command);
            return program(onOutput, cancellationToken);
        }
    }

    private sealed class Reports(ProjectRunnerTests test, Action? before = null) : IReportLoader
    {
        public ParsedReport Load(string reportPath, IReadOnlyList<string> roots, CancellationToken cancellationToken = default)
        {
            lock (test._roots) test._roots.Add(roots);
            before?.Invoke();
            var text = File.ReadAllText(reportPath);
            if (text.StartsWith('!')) throw new ReportParseException(text[1..]);
            if (text.StartsWith('?')) return new ParsedReport([], "", int.Parse(text[1..]));
            return new ParsedReport(text.Split('\n').Select(FileOf).ToArray(), "", 0);
        }

        private static FileCoverage FileOf(string line)
        {
            var words = line.Split(' ');
            var file = new FileBuilder(words[0]);
            for (var i = 1; i < words.Length; i++) file.AddLine(i, int.Parse(words[i]));
            return file.Build();
        }
    }

    private sealed class Coverage(ProjectRunnerTests test, Exception? failure = null) : ICoverageSink
    {
        public void Replace(string key, IReadOnlyList<FileCoverage> files) => Add("replace", key, files);

        public void Union(string key, IReadOnlyList<FileCoverage> files) => Add("union", key, files);

        private void Add(string what, string key, IReadOnlyList<FileCoverage> files)
        {
            if (failure is not null) throw failure;
            var texts = files.Select(file => $"{file.Path} {string.Join(" ", file.Statements.Select(line => line.Count))}");
            test._events.Enqueue($"{what} {key}: {string.Join(", ", texts)}");
        }
    }

    private sealed class Release(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}
