using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Watcher;

/// <summary>Runs as the engine makes them, of a tool that takes its time and leaves a report.</summary>
internal sealed class EngineRuns(ManualClock clock, ICoverageSink coverage) : ISequenceRuns
{
    private readonly RunSuppressions _suppressions = new(clock);
    private readonly TemporaryFolder _folder = new();

    public bool IsSuppressed(string projectKey) => _suppressions.IsSuppressed(projectKey);

    public void Start(Project project, bool isPartial, ParsedReport report, TimeSpan takes)
    {
        var tool = new Tool(project.Adapter, report);
        var runner = new ProjectRunner(new ProjectRunnerServices
        {
            Adapters = new Dictionary<AdapterId, IAdapter> { [project.Adapter] = tool },
            Processes = tool,
            Reports = tool,
            Coverage = coverage,
            MakeReader = () => new DiskReader(),
            Suppress = _suppressions.Suppress,
            Options = new EngineOptions { C8Bin = "c8.js", TempDirectory = _folder.Path },
        });
        var item = new RunItem(project, isPartial ? RunTarget.Partial([project.Directory]) : RunTarget.Full);
        var run = Task.Run(() => runner.RunAsync(item, new RunContext(Settings.Default, [], _ => { }), CancellationToken.None));
        // The clock stands still while the engine works.
        _ = Within(Task.WhenAny(tool.Started, run));
        clock.After(takes, () =>
        {
            tool.End();
            Assert.Equal(RunStatus.Ok, Within(run).Status);
        });
    }

    public void Dispose()
    {
        _suppressions.Dispose();
        _folder.Dispose();
    }

    private static T Within<T>(Task<T> task) => task.WaitAsync(Limits.Long).GetAwaiter().GetResult();

    private sealed class Tool(AdapterId id, ParsedReport report) : IAdapter, IProcessRunner, IReportLoader
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public AdapterId Id => id;

        public Task Started => _started.Task;

        public void End() => _ended.SetResult();

        public Project? Detect(string candidate, IFileReader files) => null;

        public bool IsTestFile(Project project, string path, IFileReader files) => false;

        public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken) =>
            Task.FromResult(new RunPlan
            {
                Steps = [new CommandSpec("test", [context.TempDirectory], project.Directory)],
                ReportSearchDirectory = context.TempDirectory,
                Hint = "",
            });

        public async Task<int?> RunAsync(CommandSpec spec, Action<string> onOutput, CancellationToken cancellationToken)
        {
            _started.SetResult();
            await _ended.Task;
            await File.WriteAllTextAsync(Path.Combine(spec.Arguments[0], "lcov.info"), "TN:\n", cancellationToken);
            return 0;
        }

        public ParsedReport Load(string reportPath, IReadOnlyList<string> roots, CancellationToken cancellationToken = default) => report;
    }
}
