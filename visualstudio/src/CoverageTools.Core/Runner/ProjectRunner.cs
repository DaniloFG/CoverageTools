using System.Text;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Watcher;
using Newtonsoft.Json;

namespace CoverageTools.Core.Runner;

/// <summary>What a <see cref="ProjectRunner"/> works with.</summary>
public sealed record ProjectRunnerServices
{
    /// <summary>By the id a project carries (see <see cref="AdapterRegistry.ForRuns"/>).</summary>
    public required IReadOnlyDictionary<AdapterId, IAdapter> Adapters { get; init; }

    public required IProcessRunner Processes { get; init; }

    public required IReportLoader Reports { get; init; }

    /// <summary>Where the coverage goes: replaced after a full run, added after a partial one, and left alone when none of the files of the report is there.</summary>
    public required ICoverageSink Coverage { get; init; }

    /// <summary>A new reader for each run, as adapters remember what they read through one.</summary>
    public required Func<IFileReader> MakeReader { get; init; }

    /// <summary>Keeps the watcher from taking in the reports of a run (see <see cref="RunSuppressions.Suppress"/>).</summary>
    public required Func<string, IDisposable> Suppress { get; init; }

    public required EngineOptions Options { get; init; }
}

/// <summary>
/// Runs one project's tests with coverage and loads the report. Reports are written to a new directory outside the workspace, which is always
/// removed, and the watcher ignores the project meanwhile.
/// </summary>
public sealed class ProjectRunner : IProjectRunner
{
    /// <summary>The exit code of an application of Microsoft.Testing.Platform that ran no test. It writes its report all the same.</summary>
    private const int ZeroTests = 8;

    private const int RemovalAttempts = 5;

    private static readonly TimeSpan RemovalPause = TimeSpan.FromMilliseconds(100);

    private readonly ProjectRunnerServices _services;

    public ProjectRunner(ProjectRunnerServices services) => _services = services;

    /// <inheritdoc />
    public async Task<RunOutcome> RunAsync(RunItem item, RunContext context, CancellationToken cancellationToken)
    {
        string? temporary = null;
        IDisposable? suppression = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_services.Adapters.TryGetValue(item.Project.Adapter, out var adapter))
                return new RunOutcome(RunStatus.SpawnError, $"No adapter for {AdapterNames.NameOf(item.Project.Adapter)}");
            try
            {
                temporary = MakeDirectoryIn(_services.Options.TempDirectory);
                suppression = _services.Suppress(item.Project.Key);
            }
            catch (Exception e)
            {
                return new RunOutcome(RunStatus.SpawnError, $"Could not prepare the run: {e.Message}");
            }
            return await RunAsync(adapter, item, context, temporary, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // Whatever a run that was cancelled fails with, that is why.
            return cancellationToken.IsCancellationRequested ? new RunOutcome(RunStatus.Cancelled) : new RunOutcome(RunStatus.SpawnError, e.Message);
        }
        finally
        {
            try
            {
                suppression?.Dispose();
            }
            catch
            {
                // The run has its outcome already, and its directory is still to be removed.
            }
            if (temporary is not null) await RemoveAsync(temporary).ConfigureAwait(false);
        }
    }

    private async Task<RunOutcome> RunAsync(
        IAdapter adapter, RunItem item, RunContext context, string temporary, CancellationToken cancellationToken)
    {
        var plan = await adapter.PlanAsync(item.Project, item.Target, new PlanContext
        {
            TempDirectory = temporary,
            Files = _services.MakeReader(),
            Settings = context.Settings,
            C8Bin = _services.Options.C8Bin,
            Probe = ProbeAsync,
        }, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (plan.Steps.Count == 0) return new RunOutcome(RunStatus.NoReport, Hint: plan.Hint);

        // Where a project writes its reports itself, those that are there now are of earlier runs.
        var earlier = PathRules.Current.RelativeWithin(temporary, plan.ReportSearchDirectory) is null
            ? ReportSearch.In(plan.ReportSearchDirectory, cancellationToken)
            : [];

        var canBeEmpty = item.Project.Adapter == AdapterId.DotnetMtp && !item.Target.IsFull;
        var empty = 0;
        var hasFailed = false;
        int? failure = null;
        var printed = new OutputEnd();
        foreach (var step in plan.Steps)
        {
            context.Output($"> {Describe(step)}\n");
            int? code;
            try
            {
                code = await _services.Processes.RunAsync(step, text =>
                {
                    context.Output(text);
                    printed.Add(text);
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (ProcessStartException e)
            {
                return new RunOutcome(RunStatus.SpawnError, $"Could not start {step.Command}: {e.Message}", plan.Hint);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (canBeEmpty && code == ZeroTests)
            {
                empty++;
                continue;
            }
            // The other steps still run: one of them may turn what this one left into a report.
            if (code == 0 || step.IgnoreFailure || hasFailed) continue;
            hasFailed = true;
            failure = code;
        }
        if (empty == plan.Steps.Count) return new RunOutcome(RunStatus.NoReport, Hint: "No test matched the selection.");

        var reports = ReportSearch.In(plan.ReportSearchDirectory, cancellationToken).Except(earlier).ToArray();
        if (reports.Length == 0) return new RunOutcome(RunStatus.NoReport, Hint: plan.Hint);
        var best = reports[0].Format;
        if (plan.UnionReports) reports = reports.Where(report => report.Format == best).ToArray();

        IReadOnlyList<FileCoverage>? files = null;
        var dropped = 0;
        var loaded = new List<string>();
        var errors = new List<string>();
        var roots = RootsOf(item.Project, context.Roots);
        foreach (var report in reports)
        {
            try
            {
                var more = _services.Reports.Load(report.Path, roots, cancellationToken);
                files = files is null ? more.Files : Merge.UnionFileLists(files, more.Files);
                dropped += more.Dropped;
                loaded.Add(report.Path);
            }
            catch (Exception e)
            {
                // One that turns out to be no report that can be read gives way to the next.
                errors.Add($"{report.Path}: {e.Message}");
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (loaded.Count > 0 && !plan.UnionReports) break;
        }
        if (files is null) return new RunOutcome(RunStatus.BadReport, string.Join("\n", errors));

        // Stores nothing, whatever the target, and says why.
        if (files.Count == 0 && dropped > 0)
            ReportIngestion.Apply(
                _services.Coverage, item.Project.Key, new ParsedReport(files, "", dropped), string.Join(", ", loaded), line => context.Output(line + "\n"));
        else if (item.Target.IsFull) _services.Coverage.Replace(item.Project.Key, files);
        else _services.Coverage.Union(item.Project.Key, files);
        var expected = Math.Max(plan.Steps.Count - empty, reports.Length);
        if (plan.UnionReports && loaded.Count < expected)
            context.Output($"Warning: {loaded.Count} of {expected} coverage reports were loaded; coverage of some selected tests is missing.\n");

        if (!hasFailed) return new RunOutcome(RunStatus.Ok);
        return CoverageThreshold.IsAllThatFailed(printed.ToString())
            ? new RunOutcome(RunStatus.ThresholdNotMet, "The coverage threshold was not met")
            // As Windows writes it: a crash is 3221225477, not a negative number.
            : new RunOutcome(RunStatus.TestsFailed, failure is { } last ? $"A step exited with code {unchecked((uint)last)}" : "A step was terminated");
    }

    private async Task<ProbeResult> ProbeAsync(CommandSpec spec, CancellationToken cancellationToken)
    {
        var output = new StringBuilder();
        var code = await _services.Processes.RunAsync(spec, text => output.Append(text), cancellationToken).ConfigureAwait(false);
        return new ProbeResult(code, output.ToString());
    }

    /// <summary>What relative paths in a report are tried against: the project's own place first, as another root may have a file of the same name.</summary>
    private static IReadOnlyList<string> RootsOf(Project project, IReadOnlyList<string> roots) =>
        new[] { project.Directory, project.WorkspaceFolder }.OfType<string>().Concat(roots).Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>The command of a step as it is shown. Its line for the shell, or its parts, those that would be misread as JSON texts.</summary>
    private static string Describe(CommandSpec step)
    {
        return step.Shell ? step.Command : string.Join(" ", new[] { step.Command }.Concat(step.Arguments).Select(Quoted));

        static string Quoted(string part) => part.Length == 0 || part.Any(IsSpecial) ? JsonConvert.ToString(part) : part;

        static bool IsSpecial(char c) => c is '"' or '\'' or '\uFEFF' || (char.IsWhiteSpace(c) && c != '\u0085');
    }

    private static string MakeDirectoryIn(string parent)
    {
        var place = Path.GetFullPath(parent);
        // It would be made as well, and stay.
        if (!Directory.Exists(place)) throw new DirectoryNotFoundException($"There is no directory {place}");
        return Directory.CreateDirectory(Path.Combine(place, "coverage-tools-" + Path.GetRandomFileName().Replace(".", ""))).FullName;
    }

    private static async Task RemoveAsync(string directory)
    {
        for (var attempt = 1; attempt <= RemovalAttempts; attempt++)
        {
            try
            {
                Remove(new DirectoryInfo(directory));
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Windows keeps the files of a process that was killed for an instant longer. Those that stay, the system cleans.
            }
            if (attempt < RemovalAttempts) await Task.Delay(RemovalPause).ConfigureAwait(false);
        }
    }

    /// <summary>Also what is read-only, which Windows does not remove by itself. What a link leads to stays.</summary>
    private static void Remove(FileSystemInfo entry)
    {
        if ((entry.Attributes & FileAttributes.ReparsePoint) == 0)
        {
            if ((entry.Attributes & FileAttributes.ReadOnly) != 0) entry.Attributes &= ~FileAttributes.ReadOnly;
            if (entry is DirectoryInfo directory)
                foreach (var inner in directory.GetFileSystemInfos()) Remove(inner);
        }
        entry.Delete();
    }

    /// <summary>The end of what the steps print, where they say why they failed.</summary>
    private sealed class OutputEnd
    {
        private const int Length = 32 * 1024;

        private readonly StringBuilder _text = new();

        public void Add(string text)
        {
            _text.Append(text);
            // Not each time, as every removal moves what is kept.
            if (_text.Length > 2 * Length) _text.Remove(0, _text.Length - Length);
        }

        public override string ToString()
        {
            var start = Math.Max(0, _text.Length - Length);
            return _text.ToString(start, _text.Length - start);
        }
    }
}
