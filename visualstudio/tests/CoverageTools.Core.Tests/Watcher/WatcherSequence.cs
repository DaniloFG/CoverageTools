using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Watcher;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Watcher;

/// <summary>The runs of a golden sequence, and which reports are to be left alone because of them.</summary>
internal interface ISequenceRuns : IDisposable
{
    bool IsSuppressed(string projectKey);

    /// <summary>Runs a project, whose tool takes this long and gives this report. The coverage is stored before the clock moves on.</summary>
    void Start(Project project, bool isPartial, ParsedReport report, TimeSpan takes);
}

/// <summary>Plays a golden sequence: what happens to the files, in the time of a clock that stands still between the events.</summary>
internal sealed class WatcherSequence : IReportLoader, IDisposable
{
    /// <summary>Longer than anything that waits.</summary>
    private static readonly TimeSpan TheEnd = TimeSpan.FromSeconds(30);

    private readonly PathRules _rules;
    private readonly ManualClock _clock;
    private readonly DateTime _start;
    private readonly MemoryReader _files;
    private readonly CoverageStore _store;
    private readonly ISequenceRuns _runs;
    private readonly FakeFileEvents _events;
    private readonly ReportWatcher _watcher;
    private readonly IReadOnlyList<Project> _projects;
    private IReadOnlyList<Project>? _known;
    private readonly Dictionary<string, Queue<JToken>> _readings = new(StringComparer.Ordinal);
    private readonly JArray _reads = [];
    private readonly JArray _log = [];
    private readonly JArray _coverage = [];

    private WatcherSequence(JToken @case, PathRules rules, Func<ManualClock, ICoverageSink, ISequenceRuns> makeRuns)
    {
        _rules = rules;
        _clock = new ManualClock();
        _start = _clock.UtcNow;
        _files = new MemoryReader(rules);
        _projects = @case["projects"]!.Select(project => WatcherProject.Of(project) with { Directory = _files.At((string)project["dir"]!) }).ToArray();
        _known = @case["events"]!.Any(happening => happening["found"] is not null) ? null : _projects;
        _store = new CoverageStore(rules: rules);
        _store.Changed += (_, _) => RecordCoverage();
        _runs = makeRuns(_clock, _store);
        _events = new FakeFileEvents(rules, _files.KindOf);
        _watcher = new ReportWatcher(new ReportWatcherServices
        {
            Events = _events,
            Reports = this,
            Coverage = _store,
            Move = _store.Move,
            MakeReader = () => _files,
            Projects = () => _known,
            IsSuppressed = _runs.IsSuppressed,
            Log = text => _log.Add(new JObject { ["at"] = Now, ["text"] = text }),
            Clock = _clock,
        });

        var folders = @case["folders"]!.Select(folder => new RootFolder(_files.At((string)folder["path"]!), (string)folder["path"]!)).ToArray();
        var settings = @case["folders"]!.ToDictionary(folder => _files.At((string)folder["path"]!), folder => Golden.SettingsOf(folder["settings"]));
        _watcher.Watch(folders, settings);
        _events.Watch(folders, settings.ToDictionary(folder => folder.Key, folder => folder.Value.Exclude));
    }

    private long Now => (long)(_clock.UtcNow - _start).TotalMilliseconds;

    /// <returns>What was read, logged and stored, and when, as the golden files write it.</returns>
    public static JToken Play(JToken @case, PathRules rules, Func<ManualClock, ICoverageSink, ISequenceRuns> makeRuns)
    {
        using var sequence = new WatcherSequence(@case, rules, makeRuns);
        return sequence.Play(@case["events"]!);
    }

    public static ParsedReport ReportOf(JToken report, PathRules rules)
    {
        var files = ((JObject)report["files"]!).Properties().Select(file =>
        {
            var builder = new FileBuilder(rules.Join([Golden.Place("root", rules), .. file.Name.Split('/')]));
            foreach (var line in file.Value) builder.AddLine((double)line[0]!, (double)line[1]!);
            return builder.Build();
        });
        return new ParsedReport(files.ToArray(), (string?)report["signature"] ?? "", (int?)report["dropped"] ?? 0);
    }

    public ParsedReport Load(string reportPath, IReadOnlyList<string> roots, CancellationToken cancellationToken = default)
    {
        _reads.Add(new JObject { ["at"] = Now, ["path"] = reportPath });
        if (!_readings.TryGetValue(reportPath, out var readings)) throw new InvalidOperationException("Nothing is said about reading it.");
        var reading = readings.Count > 1 ? readings.Dequeue() : readings.Peek();
        // Whatever happens meanwhile happens inside this call.
        if (reading["takes"] is { } takes) _clock.Advance(TimeSpan.FromMilliseconds((int)takes));
        if (reading["error"] is not { } error) return ReportOf(reading, _rules);
        var message = (string)error["message"]!;
        throw (string)error["type"]! switch
        {
            "ReportParseError" => new ReportParseException(message),
            "NotCoverageReportError" => new NotCoverageReportException(message),
            "Error" => new IOException(message),
            var other => new NotSupportedException(other),
        };
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _runs.Dispose();
        _events.Dispose();
    }

    private JToken Play(JToken events)
    {
        foreach (var happening in events)
        {
            // Behind the timers that fall due at the same time.
            _clock.After(TimeSpan.FromMilliseconds((int)happening["at"]!), () => _clock.After(TimeSpan.Zero, () => Happen(happening)));
        }
        _clock.Advance(TimeSpan.FromMilliseconds((int)events.Last!["at"]!) + TheEnd);
        Assert.Equal(0, _clock.Waiting);
        return Golden.Portable(new JObject { ["reads"] = _reads, ["log"] = _log, ["coverage"] = _coverage }, _rules);
    }

    private void Happen(JToken happening)
    {
        if (happening["written"] is { } written)
        {
            Write((string)written!, Now, happening["reads"]);
            _events.Raise(FileEventKind.Created, _files.At((string)written!));
        }
        else if (happening["folder"] is { } folder)
        {
            foreach (var file in ((JObject)happening["holding"]!).Properties()) Write(file.Name, (long)file.Value["written"]!, file.Value["reads"]);
            _events.Raise(FileEventKind.Created, _files.At((string)folder!));
        }
        else if (happening["deleted"] is { } deleted)
        {
            _files.Remove((string)deleted!);
            _events.Raise(FileEventKind.Deleted, _files.At((string)deleted!));
        }
        else if (happening["run"] is { } run)
        {
            _runs.Start(
                _projects.Single(project => project.Key == (string)run!),
                (string)happening["target"]! == "partial",
                ReportOf(happening["report"]!, _rules),
                TimeSpan.FromMilliseconds((long)happening["until"]! - Now));
        }
        else if (happening["found"] is { } found)
        {
            _known = _projects.Where(project => found.Any(key => (string)key! == project.Key)).ToArray();
            _watcher.ProjectsChanged();
        }
        else if (happening["cleared"] is not null)
        {
            _watcher.Forget();
            _store.Clear();
        }
        else if (happening["dispose"] is not null)
        {
            _watcher.Dispose();
        }
        else
        {
            throw new InvalidOperationException($"No such event: {happening}");
        }
    }

    private void Write(string relative, long at, JToken? reads)
    {
        _files.Write(relative, "", _start + TimeSpan.FromMilliseconds(at));
        if (reads is null) _readings.Remove(_files.At(relative));
        else _readings[_files.At(relative)] = new Queue<JToken>(reads);
    }

    private void RecordCoverage()
    {
        var snapshot = _store.Snapshot();
        if (_coverage.Last is { } last && (long)last["at"]! == Now) last.Remove();
        _coverage.Add(new JObject
        {
            ["at"] = Now,
            ["projects"] = new JObject(snapshot.Projects
                .OrderBy(project => project.Key, StringComparer.Ordinal)
                .Select(project => new JProperty(project.Key, new JArray(project.Summary.Statements.Covered, project.Summary.Statements.Total)))),
            ["files"] = new JObject(snapshot.Files.Select(file => new JProperty(
                file.Path, new JArray(file.Union().Statements.Select(statement => new JArray(statement.StartLine, statement.Count)))))),
        });
    }
}

/// <summary>Runs as far as the watcher sees them, without what runs them.</summary>
internal sealed class PlainRuns(ManualClock clock, ICoverageSink coverage) : ISequenceRuns
{
    private readonly Dictionary<string, int> _suppressed = [];

    public bool IsSuppressed(string projectKey) => _suppressed.GetValueOrDefault(projectKey) > 0;

    public void Start(Project project, bool isPartial, ParsedReport report, TimeSpan takes)
    {
        _suppressed[project.Key] = _suppressed.GetValueOrDefault(project.Key) + 1;
        clock.After(takes, () =>
        {
            if (isPartial) coverage.Union(project.Key, report.Files);
            else coverage.Replace(project.Key, report.Files);
            clock.After(TimeSpan.FromSeconds(2), () => _suppressed[project.Key]--);
        });
    }

    public void Dispose()
    {
    }
}
