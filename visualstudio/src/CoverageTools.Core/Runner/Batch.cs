using System.Text;
using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Runner;

/// <summary>
/// The runs that wait or run, so that a request made again meanwhile (a double click on Run All, a project that Run All already queued) does not
/// run the same thing twice.
/// </summary>
/// <remarks>Safe on several threads at once.</remarks>
public sealed class InFlight
{
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);

    /// <summary>The items that do not wait or run yet, each once; from now on they count as waiting.</summary>
    public IReadOnlyList<RunItem> Claim(IReadOnlyList<RunItem> items)
    {
        lock (_ids) return items.Where(item => _ids.Add(IdOf(item))).ToArray();
    }

    public void Release(RunItem item)
    {
        lock (_ids) _ids.Remove(IdOf(item));
    }

    /// <summary>The same project with the same target is the same run.</summary>
    private static string IdOf(RunItem item) =>
        item.Target.IsFull ? $"{item.Project.Key}\0full" : $"{item.Project.Key}\0partial\0{string.Join("\0", item.Target.Paths)}";
}

/// <summary>Logs what a process prints line by line, and a long line in pieces. One call at a time.</summary>
public sealed class LineLogger
{
    /// <summary>The longest text that is logged at once, and so the most that is kept of a line that may never end, such as a progress of dots.</summary>
    private const int MaxLogged = 65_536;

    private readonly Action<string> _log;
    private readonly StringBuilder _rest = new();
    private bool _isBegun;

    public LineLogger(Action<string> log) => _log = log;

    public void Write(string chunk)
    {
        var start = 0;
        for (var end = chunk.IndexOf('\n'); end >= 0; end = chunk.IndexOf('\n', start))
        {
            Keep(chunk, start, end);
            if (_rest.Length > 0 && _rest[_rest.Length - 1] == '\r') _rest.Length--;
            start = end + 1;
            // Nothing may be left of a line whose pieces are logged.
            if (_rest.Length > 0 || !_isBegun) LogRest();
            _isBegun = false;
        }
        Keep(chunk, start, chunk.Length);
    }

    /// <summary>Logs a last line that has no end.</summary>
    public void Flush()
    {
        if (_rest.Length > 0) LogRest();
        _isBegun = false;
    }

    /// <summary>Keeps a part of a line, and logs what comes before it when that is a piece already.</summary>
    private void Keep(string chunk, int start, int end)
    {
        while (start < end)
        {
            if (_rest.Length == MaxLogged)
            {
                LogRest();
                _isBegun = true;
            }
            var length = Math.Min(end - start, MaxLogged - _rest.Length);
            _rest.Append(chunk, start, length);
            start += length;
        }
    }

    private void LogRest()
    {
        var line = _rest.ToString();
        _rest.Clear();
        _log(line);
    }
}

/// <summary>What the progress of a batch says while its runs may overlap: those under way, and how many have started. One call at a time.</summary>
public sealed class ProgressText
{
    /// <summary>How many runs under way are named before the rest is counted.</summary>
    private const int NamedRuns = 3;

    private readonly int _total;
    private readonly List<string> _running = [];
    private int _started;

    public ProgressText(int total) => _total = total;

    public string Start(string name)
    {
        _running.Add(name);
        _started++;
        return Message();
    }

    /// <summary>Null when no run is left under way: the next start, or the end of the batch, follows.</summary>
    public string? End(string name)
    {
        _running.Remove(name);
        return _running.Count == 0 ? null : Message();
    }

    private string Message()
    {
        var rest = _running.Count - NamedRuns;
        var names = string.Join(", ", _running.Take(NamedRuns)) + (rest > 0 ? $" and {rest} more" : "");
        return Batch.ProgressMessage(names, _started, _total);
    }
}

/// <summary>
/// What a batch tells while it runs, one call at a time, on pool threads. One that fails costs no item its result: <see cref="Started"/>
/// makes its item a <see cref="RunStatus.SpawnError"/>, the others are ignored.
/// </summary>
public sealed record BatchCallbacks
{
    /// <summary>An item starts. Not called for one that is cancelled before that.</summary>
    public Action<RunItem>? Started { get; init; }

    /// <summary>An item that started has ended. Called after its <see cref="Settled"/>.</summary>
    public Action<RunItem>? Ended { get; init; }

    /// <summary>An item has ended, whether it had started or not.</summary>
    public Action<RunItem>? Settled { get; init; }
}

/// <summary>Several runs asked for together, and what is said about them. Any thread.</summary>
public static class Batch
{
    /// <summary>
    /// One item per project, in order of first appearance: a full run covers the partial ones, and partial runs become one with all their
    /// paths, without those that lie inside another one.
    /// </summary>
    public static IReadOnlyList<RunItem> MergeItems(IEnumerable<RunItem> items, PathRules? rules = null)
    {
        rules ??= PathRules.Current;
        return items
            .GroupBy(item => item.Project.Key, StringComparer.Ordinal)
            .Select(group => new RunItem(group.First().Project, TargetOf(group.Select(item => item.Target).ToArray())))
            .ToArray();

        RunTarget TargetOf(RunTarget[] targets) => targets.Any(target => target.IsFull)
            ? RunTarget.Full
            : RunTarget.Partial(Outermost(targets.SelectMany(target => target.Paths), rules));
    }

    /// <summary>
    /// What two runs share when they must not run at the same time. .NET projects: all of them, as two builds of a project they both reference
    /// collide on its <c>obj</c> files. Others: their directory, where the tool keeps its data.
    /// </summary>
    public static string ExclusiveKey(Project project) => project.Ecosystem == Ecosystem.Dotnet ? "dotnet" : project.Directory;

    /// <summary>
    /// Queues every item at once, so that later requests wait behind all of them, and gives their results, in the order given, when
    /// all have ended. Never fails: a run that does is a <see cref="RunStatus.SpawnError"/>, or cancelled when that is why it failed.
    /// </summary>
    public static async Task<IReadOnlyList<RunResult>> RunAsync(
        IReadOnlyList<RunItem> items, RunQueue queue, Func<RunItem, CancellationToken, Task<RunOutcome>> run, BatchCallbacks callbacks,
        CancellationToken cancellationToken)
    {
        var turn = new SemaphoreSlim(1);
        return await Task.WhenAll(items.Select(item =>
            queue.EnqueueAsync(token => RunOneAsync(item, token), ExclusiveKey(item.Project), cancellationToken))).ConfigureAwait(false);

        async Task<RunResult> RunOneAsync(RunItem item, CancellationToken token)
        {
            var starts = !token.IsCancellationRequested;
            RunOutcome outcome;
            try
            {
                if (starts) await CallAsync(callbacks.Started, item).ConfigureAwait(false);
                outcome = await run(item, token).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                outcome = OutcomeOf(error, token, "");
            }
            await TryCallAsync(callbacks.Settled, item).ConfigureAwait(false);
            if (starts) await TryCallAsync(callbacks.Ended, item).ConfigureAwait(false);
            return new RunResult(item, outcome);
        }

        async Task CallAsync(Action<RunItem>? callback, RunItem item)
        {
            if (callback is null) return;
            await turn.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                callback(item);
            }
            finally
            {
                turn.Release();
            }
        }

        async Task TryCallAsync(Action<RunItem>? callback, RunItem item)
        {
            try
            {
                await CallAsync(callback, item).ConfigureAwait(false);
            }
            catch
            {
                // The run has its outcome already.
            }
        }
    }

    /// <summary>
    /// Runs one item with its output logged line by line, between a line that says it runs (left out when it was cancelled before) and one that
    /// says how it ended, which is always written.
    /// </summary>
    /// <param name="start">Starts the run; it is given where its output goes. When it fails, that is a <see cref="RunStatus.SpawnError"/>.</param>
    /// <param name="tagged">Whether each line of output starts with the name of the project, as those of parallel runs are mixed.</param>
    public static async Task<RunOutcome> LoggedRunAsync(
        RunItem item, Action<string> log, Func<Action<string>, Task<RunOutcome>> start, bool tagged, CancellationToken cancellationToken)
    {
        var name = item.Project.Name;
        var lines = new LineLogger(tagged ? line => log($"[{name}] {line}") : log);
        if (!cancellationToken.IsCancellationRequested)
            log($"Running coverage for {name} ({(item.Target.IsFull ? "all tests" : string.Join(", ", item.Target.Paths))}).");
        RunOutcome outcome;
        try
        {
            outcome = await start(lines.Write).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            outcome = OutcomeOf(error, cancellationToken, "Unexpected error: ");
        }
        lines.Flush();
        log($"Finished coverage for {name}: {RunStatuses.NameOf(outcome.Status)}.");
        return outcome;
    }

    /// <summary><c>Running coverage: Api.Tests (1/3)</c>.</summary>
    public static string ProgressMessage(string name, int number, int total) => $"Running coverage: {name} ({number}/{total})";

    /// <summary>What to tell the user about one run; null for a success or a cancellation.</summary>
    public static Notice? OutcomeNotice(string name, RunOutcome outcome) => outcome.Status switch
    {
        RunStatus.TestsFailed => TestsFailed(name),
        RunStatus.ThresholdNotMet => ThresholdNotMet(name),
        _ when !HasFailed(outcome) => null,
        _ => new Notice(
            NoticeSeverity.Error,
            $"Coverage failed for {name}: {(Reason(outcome) is { Length: > 0 } reason ? reason : "no coverage report was found.")}",
            ShowOutput: true),
    };

    /// <summary>The line in the output about a run that failed or whose tests failed; null for the others.</summary>
    public static string? FailureDetails(string name, RunOutcome outcome)
    {
        var what = outcome.Status switch
        {
            RunStatus.TestsFailed => "Tests failed in",
            RunStatus.ThresholdNotMet => "Coverage threshold not met in",
            _ => HasFailed(outcome) ? "Coverage failed for" : null,
        };
        if (what is null) return null;
        var reason = Reason(outcome);
        return $"{what} {name} ({RunStatuses.NameOf(outcome.Status)}){(reason.Length > 0 ? ": " : "")}{reason}";
    }

    /// <summary>
    /// What to tell the user about all the runs of one command: about a single run, its own notice; about several, at most one per kind of
    /// problem.
    /// </summary>
    public static IReadOnlyList<Notice> Notices(IReadOnlyList<RunResult> results)
    {
        if (results.Count == 1) return OutcomeNotice(results[0].Item.Project.Name, results[0].Outcome) is { } notice ? [notice] : [];

        var notices = new List<Notice>();
        var testsFailed = NamesOf(outcome => outcome.Status == RunStatus.TestsFailed);
        var thresholds = NamesOf(outcome => outcome.Status == RunStatus.ThresholdNotMet);
        var failed = NamesOf(HasFailed);
        if (testsFailed.Length > 0) notices.Add(TestsFailed(string.Join(", ", testsFailed)));
        if (thresholds.Length > 0) notices.Add(ThresholdNotMet(string.Join(", ", thresholds)));
        if (failed.Length > 0)
        {
            notices.Add(new Notice(
                NoticeSeverity.Error,
                $"Coverage failed for {failed.Length} project(s): {string.Join(", ", failed)}. See the output for details.",
                ShowOutput: true));
        }
        return notices;

        string[] NamesOf(Func<RunOutcome, bool> isKept) =>
            results.Where(result => isKept(result.Outcome)).Select(result => result.Item.Project.Name).ToArray();
    }

    private static Notice TestsFailed(string names) =>
        new(NoticeSeverity.Warning, $"Tests failed in {names}; coverage was still loaded.");

    private static Notice ThresholdNotMet(string names) =>
        new(NoticeSeverity.Warning, $"Coverage threshold not met in {names}; coverage was still loaded.");

    private static bool HasFailed(RunOutcome outcome) =>
        outcome.Status is RunStatus.NoReport or RunStatus.BadReport or RunStatus.SpawnError;

    private static string Reason(RunOutcome outcome) =>
        string.Join(" ", new[] { outcome.Message, outcome.Hint }.Where(text => !string.IsNullOrEmpty(text)));

    private static RunOutcome OutcomeOf(Exception error, CancellationToken token, string before) =>
        error is OperationCanceledException && token.IsCancellationRequested
            ? new RunOutcome(RunStatus.Cancelled)
            : new RunOutcome(RunStatus.SpawnError, before + error.Message);

    /// <summary>The paths, each once, that do not lie inside another one of them: a folder runs its files already.</summary>
    private static IEnumerable<string> Outermost(IEnumerable<string> paths, PathRules rules)
    {
        var places = new HashSet<string>(rules.Comparer);
        // Resolved, as a folder may come with a separator at its end.
        var once = paths.Select(path => (Path: path, Place: rules.Resolve(path))).Where(item => places.Add(item.Place)).ToArray();
        return once.Where(item => !IsInside(item.Place)).Select(item => item.Path);

        bool IsInside(string place)
        {
            for (var directory = rules.DirName(place); ; directory = rules.DirName(directory))
            {
                if (directory == place) return false;
                if (places.Contains(directory)) return true;
                place = directory;
            }
        }
    }
}
