using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Tests.Watcher;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Engine;

/// <summary>An engine whose files, file events, projects, runs and time are what the test makes them, and all that it tells.</summary>
internal sealed class EngineBench : IDisposable
{
    public static readonly Project Api = ProjectIn("/w", "api", "dotnet");
    public static readonly Project Web = ProjectIn("/w", "web", "node");
    public static readonly Project Tool = ProjectIn("/w", "tool", "python");

    /// <summary>A folder, <c>/w</c>.</summary>
    public static readonly WorkspaceRoots Folder = WorkspaceRoots.ForFolder("/w", PathRules.Posix);

    private readonly ConcurrentQueue<string> _told = new();
    private readonly ManualResetEventSlim _mayWatch = new(true);
    private int _readers;
    private int _settled;

    public EngineBench()
    {
        Discovery = new FakeDiscovery { Projects = [Api, Web] };
        Runs = new FakeRuns();
        Engine = new CoverageEngine(new EngineOptions { C8Bin = "/ext/c8.js", TempDirectory = "/tmp" }, new EngineServices
        {
            Clock = Clock,
            MakeReader = () =>
            {
                Interlocked.Increment(ref _readers);
                return new ObservedReader(this);
            },
            Discovery = Discovery,
            Reports = new FakeReports(this),
            Machine = () => new Machine(16, 64L << 30, 64L << 30),
            MakeFileEvents = _ =>
            {
                var events = new FakeFileEvents(PathRules.Posix, Files.KindOf)
                {
                    OnWatch = () =>
                    {
                        _mayWatch.Wait(Limits.Long);
                        OnWatch?.Invoke();
                    },
                };
                AllEvents.Enqueue(events);
                return events;
            },
            MakeProjectRunner = Runs.With,
            MakeProcessRunner = () => new NoProcesses(),
        });
        Engine.DiscoveryChanged += (_, _) => Tell($"discovery {Engine.Discovery.Phase}: {string.Join(" ", Engine.Discovery.Projects.Select(p => p.Name))}");
        Engine.CoverageChanged += (_, _) => Tell($"coverage {string.Join(" ", Engine.Coverage.Files.Select(file => file.Path))}");
        Engine.BusyChanged += (_, _) => Tell(Engine.IsBusy ? "busy" : "idle");
        Engine.NoticeRaised += (_, notice) => Tell($"notice {notice.Severity}: {notice.Text}");
        Engine.OutputWritten += (_, line) => Tell($"output {line}");
    }

    public CoverageEngine Engine { get; }

    public ManualClock Clock { get; } = new();

    /// <summary>With absolute paths, without their first slash: <c>w/web/package.json</c>.</summary>
    public MemoryReader Files { get; } = new(PathRules.Posix, "/");

    public FakeDiscovery Discovery { get; }

    public FakeRuns Runs { get; }

    /// <summary>One for each time something was opened.</summary>
    public ConcurrentQueue<FakeFileEvents> AllEvents { get; } = new();

    public FakeFileEvents Events => AllEvents.Last();

    /// <summary>Called before a file is read or looked up, with its path.</summary>
    public Action<string>? OnRead { get; set; }

    public Action? OnWatch { get; set; }

    /// <summary>The files that are there, but cannot be read.</summary>
    public ConcurrentDictionary<string, bool> Locked { get; } = new();

    /// <summary>What a report says.</summary>
    public Func<string, ParsedReport> Load { get; set; } = path => new ParsedReport([FileAt(path + ".js")], "", 0);

    public int Readers => Volatile.Read(ref _readers);

    /// <summary>What was told, in order: <c>discovery Ready: api web</c>, <c>output one line</c>.</summary>
    public string[] Told => _told.ToArray();

    public string[] Output => Of("output ");

    public string[] Notices => Of("notice ");

    public string[] Coverages => Of("coverage ");

    public string[] Discoveries => Of("discovery ");

    /// <summary>How many searches have ended.</summary>
    public int Searches => Output.Count(line => line.StartsWith("Discovery finished", StringComparison.Ordinal));

    /// <summary>A solution, <c>/w/App.sln</c>, with the project files of these directories.</summary>
    public static WorkspaceRoots Solution(params string[] directories) =>
        WorkspaceRoots.ForSolution("/w/App.sln", directories.Select(directory => $"{directory}/{directory.Split('/').Last()}.csproj"), PathRules.Posix);

    public static Project ProjectIn(string root, string name, string ecosystem) =>
        WatcherProject.Of(name, $"{root}/{name}", ecosystem) with { WorkspaceFolder = root };

    public static FileCoverage FileAt(string path, int hits = 1)
    {
        var file = new FileBuilder(path);
        file.AddLine(1, hits);
        return file.Build();
    }

    /// <summary>Opens it and waits until its projects are known and that is told.</summary>
    public async Task OpenAsync(WorkspaceRoots roots)
    {
        var (searches, isFirst, told) = (Searches, Engine.Roots is null, Discoveries.Length);
        if (isFirst) _mayWatch.Reset();
        Engine.Open(roots);
        if (isFirst)
        {
            // An event tells what there is when it is raised: that nothing is known yet, only if the search has not ended.
            await Eventually.TrueAsync(() => Discoveries.Length > told);
            _mayWatch.Set();
        }
        await Eventually.TrueAsync(() => Searches > searches);
        await Engine.WhenReadyAsync().WaitAsync(Limits.Long);
    }

    /// <summary>
    /// The end of all that was asked for before: the settings are read, the folders watched and searched. For that, the user's options become the defaults
    /// with a command that they did not have.
    /// </summary>
    public async Task SettleAsync()
    {
        var command = new KeyValuePair<string, string>("settle", $"{++_settled}");
        Engine.Configure(EngineSettings.Default with { Settings = Settings.Default with { Commands = [command] } });
        await Eventually.TrueAsync(() =>
            Discovery.Requests.Last().Settings.Values.First().Commands.Contains(command) && Searches == Discovery.Requests.Count);
    }

    /// <summary>Another search, and so the end of those that were asked for before it.</summary>
    public async Task SearchAgainAsync()
    {
        var searches = Searches;
        Engine.Rediscover();
        await Eventually.TrueAsync(() => Searches > searches);
    }

    public Task ToldAsync(string what) => Eventually.TrueAsync(() => Told.Contains(what));

    public void Write(string path, string text = "") => Files.Write(path.Substring(1), text, Clock.UtcNow);

    /// <summary>Writes a file and raises the event about it.</summary>
    public void WriteNow(string path, string text = "")
    {
        var kind = Files.KindOf(path) == PathKind.File ? FileEventKind.Changed : FileEventKind.Created;
        Write(path, text);
        Events.Raise(kind, path);
    }

    /// <summary>Removes a file or a folder and raises the event about it.</summary>
    public void RemoveNow(string path)
    {
        Files.Remove(path.Substring(1));
        Events.Raise(FileEventKind.Deleted, path);
    }

    public void Advance(double milliseconds) => Clock.Advance(TimeSpan.FromMilliseconds(milliseconds));

    public void Dispose()
    {
        _mayWatch.Set();
        Engine.Dispose();
    }

    private string[] Of(string kind) =>
        _told.Where(told => told.StartsWith(kind, StringComparison.Ordinal)).Select(told => told.Substring(kind.Length)).ToArray();

    private void Tell(string what) => _told.Enqueue(what);

    private sealed class ObservedReader(EngineBench bench) : IFileReader
    {
        public PathRules Rules => bench.Files.Rules;

        public string? ReadText(string path)
        {
            bench.OnRead?.Invoke(path);
            return bench.Locked.ContainsKey(path) ? null : bench.Files.ReadText(path);
        }

        public PathKind KindOf(string path)
        {
            bench.OnRead?.Invoke(path);
            return bench.Files.KindOf(path);
        }

        public IReadOnlyList<string> Find(
            string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default) =>
            bench.Files.Find(directory, include, exclude, cancellationToken);

        public DateTime? LastWriteTimeUtc(string path) => bench.Files.LastWriteTimeUtc(path);
    }

    private sealed class NoProcesses : IProcessRunner
    {
        public Task<int?> RunAsync(CommandSpec spec, Action<string> onOutput, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Nothing here starts a process.");
    }

    private sealed class FakeReports(EngineBench bench) : IReportLoader
    {
        public ParsedReport Load(string reportPath, IReadOnlyList<string> roots, CancellationToken cancellationToken = default) => bench.Load(reportPath);
    }
}

/// <summary>Runs that do what the test says, and what each was started with. As a real one does, each keeps the watcher from its reports.</summary>
internal sealed class FakeRuns
{
    /// <summary>What a run does; one that covers the file <c>a.js</c> of its project once when it is not set.</summary>
    public Func<StartedRun, Task<RunOutcome>>? OnRun { get; set; }

    /// <summary>What each run prints before that.</summary>
    public string? Output { get; set; }

    public ConcurrentQueue<StartedRun> Started { get; } = new();

    public IEnumerable<string> Names => Started.Select(run => run.Item.Project.Name);

    public IProjectRunner With(ProjectRunnerServices services) => new Runner(this, services);

    private sealed class Runner(FakeRuns runs, ProjectRunnerServices services) : IProjectRunner
    {
        public async Task<RunOutcome> RunAsync(RunItem item, RunContext context, CancellationToken cancellationToken)
        {
            var run = new StartedRun(item, context, services, cancellationToken);
            runs.Started.Enqueue(run);
            using (services.Suppress(item.Project.Key))
            {
                if (runs.Output is { } output) context.Output(output);
                if (runs.OnRun is { } onRun) return await onRun(run);
                run.Cover();
                return new RunOutcome(RunStatus.Ok);
            }
        }
    }
}

internal sealed record StartedRun(RunItem Item, RunContext Context, ProjectRunnerServices Services, CancellationToken Cancellation)
{
    /// <summary>Stores coverage for a file of the project.</summary>
    public void Cover(string file = "a.js", int hits = 1) =>
        Services.Coverage.Replace(Item.Project.Key, [EngineBench.FileAt($"{Item.Project.Directory}/{file}", hits)]);
}
