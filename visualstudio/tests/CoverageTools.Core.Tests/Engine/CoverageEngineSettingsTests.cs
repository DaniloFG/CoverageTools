using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Tests.Watcher;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Engine;

/// <summary>The options of the user, and what each folder sets over them.</summary>
public sealed class CoverageEngineSettingsTests : IDisposable
{
    private const string OfFolder = "/w/.vscode/settings.json";

    private static readonly EngineSettings User = new(
        Settings.Default with { Exclude = ["**/user/**"], NodeExtraArgs = ["--user"] }, new RunSettings(RunMode.Sequential, 7));

    private readonly EngineBench _bench = new();

    private CoverageEngine Engine => _bench.Engine;

    /// <summary>The settings the last search was made with, by folder.</summary>
    private IReadOnlyDictionary<string, Settings> Searched => _bench.Discovery.Requests.Last().Settings;

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task Each_folder_has_its_own_settings_over_those_of_the_user()
    {
        const string Home = """{ "coverageTools.exclude": ["**/home/**"], "coverageTools.commands": { "tool": "make" } }""";
        const string Lib = """{ "coverageTools.exclude": ["**/lib/**"] }""";
        _bench.Write(OfFolder, Home);
        _bench.Write("/x/lib/.vscode/settings.json", Lib);
        Engine.Configure(User);
        await _bench.OpenAsync(EngineBench.Solution("/w/api", "/x/lib", "/y/other"));

        Assert.Equal(WorkspaceSettings.Apply(Home, User).Settings, Searched["/w"]);
        Assert.Equal(WorkspaceSettings.Apply(Lib, User).Settings, Searched["/x/lib"]);
        // The folder of a project outside that of the solution, without a file of its own.
        Assert.Equal(Searched["/w"], Searched["/y/other"]);
        var exclude = Assert.Single(_bench.Events.Watched);
        Assert.Equal(["**/home/**"], exclude["/w"]);
        Assert.Equal(["**/lib/**"], exclude["/x/lib"]);
        Assert.Equal(["**/home/**"], exclude["/y/other"]);
    }

    [Fact]
    public async Task Without_a_file_the_settings_are_those_of_the_user_now()
    {
        Engine.Configure(User);
        await _bench.OpenAsync(EngineBench.Folder);
        Assert.Equal(User.Settings, Searched["/w"]);

        Engine.Configure(User with { Settings = User.Settings with { Exclude = ["**/other/**"] } });
        await Eventually.TrueAsync(() => _bench.Searches == 2);
        Assert.Equal(["**/other/**"], Searched["/w"].Exclude);
        Assert.Equal(["**/other/**"], _bench.Events.Watched.Last()["/w"]);
    }

    [Fact]
    public async Task Only_a_change_that_may_give_other_projects_starts_a_search()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        var settings = Settings.Default;
        Settings[] others =
        [
            settings,
            settings with { WatchEnabled = false },
            settings with { WatchGlobs = ["a.xml"] },
            settings with { DotnetCollector = "x", DotnetExtraArgs = ["x"], NodeExtraArgs = ["x"], PythonExtraArgs = ["x"], PythonInterpreter = "x" },
            settings,
        ];
        foreach (var other in others) Engine.Configure(new EngineSettings(other, new RunSettings(RunMode.Parallel, 2)));
        Engine.Configure(EngineSettings.Default);
        // Each time the file is read, too, and by the last time all but that one are over.
        await Eventually.TrueAsync(() => _bench.Files.Read.Count == others.Length + 2);
        await _bench.SearchAgainAsync();
        Assert.Equal(2, _bench.Discovery.Requests.Count);

        Settings[] searched =
        [
            settings with { Exclude = [] },
            settings with { NestedProjects = NestedProjects.Outer },
            settings with { Commands = [new("a", "b")] },
        ];
        foreach (var other in searched)
        {
            var count = _bench.Searches;
            Engine.Configure(EngineSettings.Default with { Settings = other });
            await Eventually.TrueAsync(() => _bench.Searches == count + 1);
            Assert.Equal(other, Searched["/w"]);
        }
        Assert.Equal(0, _bench.Clock.Waiting);
    }

    [Fact]
    public async Task The_file_is_read_again_once_it_has_been_quiet_after_a_change()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        _bench.WriteNow(OfFolder, "{ ");
        _bench.Advance(700);
        _bench.WriteNow(OfFolder, """{ "coverageTools.exclude": ["a"] }""");
        _bench.Advance(749);
        Assert.Equal(1, _bench.Clock.Waiting);
        Assert.Equal(1, _bench.Searches);
        _bench.Advance(1);
        await Eventually.TrueAsync(() => _bench.Searches == 2);
        Assert.Equal(["a"], Searched["/w"].Exclude);
        Assert.Equal(["a"], _bench.Events.Watched.Last()["/w"]);
        Assert.DoesNotContain(_bench.Output, line => line.StartsWith("Could not", StringComparison.Ordinal));

        _bench.RemoveNow(OfFolder);
        _bench.Advance(750);
        await Eventually.TrueAsync(() => _bench.Searches == 3);
        Assert.Equal(Settings.Default, Searched["/w"]);
        Assert.Equal(0, _bench.Clock.Waiting);
    }

    [Theory]
    [InlineData("**/.*/**")]
    [InlineData("**/.vscode/**")]
    [InlineData("**/*.json")]
    public async Task The_file_is_read_again_also_when_it_leaves_itself_out(string exclude)
    {
        var itself = $$"""{ "coverageTools.exclude": ["{{exclude}}"] }""";
        _bench.Write(OfFolder, itself);
        await _bench.OpenAsync(EngineBench.Folder);
        Assert.Equal([exclude], Searched["/w"].Exclude);

        _bench.WriteNow(OfFolder, """{ "coverageTools.exclude": ["a"] }""");
        _bench.Advance(750);
        await Eventually.TrueAsync(() => Searched["/w"].Exclude is ["a"]);

        _bench.WriteNow(OfFolder, itself);
        _bench.Advance(750);
        await Eventually.TrueAsync(() => _bench.Events.Watched.Last()["/w"].SequenceEqual([exclude]) && _bench.Searches == 3);
        _bench.RemoveNow("/w/.vscode");
        _bench.Advance(750);
        await Eventually.TrueAsync(() => Searched["/w"].Exclude.SequenceEqual(Settings.Default.Exclude));
    }

    [Theory]
    [InlineData("/w/.vscode", FileEventKind.Created, true)] // Moved in, or created faster than it can be watched.
    [InlineData("/w/.vscode", FileEventKind.Deleted, true)]
    [InlineData("/w/.vscode", FileEventKind.Changed, false)]
    [InlineData("/w/.vscode/launch.json", FileEventKind.Changed, false)]
    [InlineData("/w/web/.vscode/settings.json", FileEventKind.Changed, false)]
    [InlineData("/w/settings.json", FileEventKind.Changed, false)]
    [InlineData("/w/.VSCODE/settings.json", FileEventKind.Changed, false)]
    public async Task What_makes_the_settings_be_read(string path, FileEventKind kind, bool isRead)
    {
        await _bench.OpenAsync(EngineBench.Folder);
        _bench.Files.Read.Clear();
        _bench.Events.Raise(kind, path);
        _bench.Advance(5000);
        await _bench.SettleAsync(); // Which reads them, too.
        Assert.Equal(isRead ? [OfFolder, OfFolder] : [OfFolder], _bench.Files.Read);
    }

    [Fact]
    public async Task The_settings_are_read_again_when_events_were_lost()
    {
        await _bench.OpenAsync(EngineBench.Folder);
        _bench.Write(OfFolder, """{ "coverageTools.exclude": ["a"] }""");
        _bench.Events.Lose(EngineBench.Folder.Folders[0]);
        _bench.Advance(750);
        await Eventually.TrueAsync(() => Searched["/w"].Exclude is ["a"]);
    }

    [Fact]
    public async Task A_file_that_is_broken_or_cannot_be_read_leaves_what_it_set_before()
    {
        _bench.Write(OfFolder, """{ "coverageTools.exclude": ["a"], "coverageTools.run.mode": "parallel" }""");
        await _bench.OpenAsync(EngineBench.Folder);
        string[] Problems() => _bench.Output.Where(line => line.StartsWith("Could not", StringComparison.Ordinal)).ToArray();
        async Task ReadAsync()
        {
            _bench.Advance(750);
            await _bench.SettleAsync();
            Assert.Equal(["a"], Searched["/w"].Exclude);
            Assert.Equal(RunMode.Parallel, Engine.RunSettings.Mode);
        }

        _bench.WriteNow(OfFolder, """{ "coverageTools.exclude": ["b" """);
        await ReadAsync();
        Assert.Equal([$"Could not read {OfFolder}: Unexpected end of the text."], Problems());

        // The same text again is not told again.
        _bench.WriteNow(OfFolder, """{ "coverageTools.exclude": ["b" """);
        await ReadAsync();
        Assert.Single(Problems());

        _bench.Locked[OfFolder] = true;
        _bench.WriteNow(OfFolder, "{}");
        await ReadAsync();
        Assert.Equal($"Could not read {OfFolder}.", Problems().Last());
        Assert.Equal(2, Problems().Length);

        _bench.Locked.Clear();
        _bench.WriteNow(OfFolder, "{}");
        _bench.Advance(750);
        await Eventually.TrueAsync(() => Searched["/w"].Exclude.SequenceEqual(Settings.Default.Exclude));
        Assert.Equal(RunMode.Sequential, Engine.RunSettings.Mode);
        Assert.Equal(2, Problems().Length);
    }

    [Fact]
    public async Task What_the_file_of_a_folder_sets_wrongly_is_told_with_its_path_once()
    {
        const string OfLib = "/x/lib/.vscode/settings.json";
        _bench.Write(OfLib, $$"""{ "coverageTools.exclude": 1, "coverageTools.watch.globs": ["a.xml", "{{new string('b', 10_000)}}"] }""");
        await _bench.OpenAsync(EngineBench.Solution("/w/api", "/x/lib"));
        Engine.Open(EngineBench.Solution("/w/api", "/x/lib", "/y/other"));
        await Eventually.TrueAsync(() => _bench.Searches == 2);
        Engine.Configure(User);
        await Eventually.TrueAsync(() => _bench.Searches == 3);
        Assert.Single(_bench.Output, $"Ignored coverageTools.exclude in {OfLib}: it must be an array of strings.");
        var tooMany = $"Ignored \"{new string('b', 40)}…\" in coverageTools.watch.globs in {OfLib}: the globs of a setting can have 10,000 characters in all.";
        Assert.Single(_bench.Output, tooMany);
        Assert.Equal(User.Settings with { WatchGlobs = ["a.xml"] }, Searched["/x/lib"]);
    }

    [Fact]
    public async Task How_runs_are_scheduled_is_set_by_the_user_and_over_that_by_the_first_folder()
    {
        Engine.Configure(User);
        Assert.Equal(User.Run, Engine.RunSettings);
        _bench.Write(OfFolder, """{ "coverageTools.run.mode": "parallel" }""");
        _bench.Write("/x/lib/.vscode/settings.json", """{ "coverageTools.run.maxParallel": 3 }""");
        await _bench.OpenAsync(EngineBench.Solution("/w/api", "/x/lib"));
        Assert.Equal(new RunSettings(RunMode.Parallel, 7), Engine.RunSettings);

        Engine.Configure(User with { Run = new RunSettings(RunMode.Sequential, 2) });
        Assert.Equal(new RunSettings(RunMode.Parallel, 2), Engine.RunSettings);
        Engine.Close();
        Assert.Equal(new RunSettings(RunMode.Sequential, 2), Engine.RunSettings);
    }

    [Fact]
    public async Task The_mode_that_was_asked_for_last_holds_until_the_user_or_the_repository_changes_its_own()
    {
        _bench.Write(OfFolder, """{ "coverageTools.run.mode": "sequential" }""");
        await _bench.OpenAsync(EngineBench.Folder);
        async Task AskAsync()
        {
            Assert.Empty(await Engine.RunProjectsAsync([], RunMode.Parallel).WaitAsync(Limits.Long));
            Assert.Equal(RunMode.Parallel, Engine.RunSettings.Mode);
        }

        await AskAsync();
        await Engine.RunProjectsAsync([]).WaitAsync(Limits.Long);
        Engine.Configure(EngineSettings.Default with { Run = new RunSettings(RunMode.Sequential, 3) });
        Assert.Equal(new RunSettings(RunMode.Parallel, 3), Engine.RunSettings);
        _bench.WriteNow(OfFolder, """{ "coverageTools.run.mode": "sequential", "coverageTools.exclude": ["a"] }""");
        _bench.Advance(750);
        await Eventually.TrueAsync(() => Searched["/w"].Exclude is ["a"]);
        Assert.Equal(new RunSettings(RunMode.Parallel, 3), Engine.RunSettings);

        // The options of the user may only be keeping what was asked for; when they say something else, they count again.
        Engine.Configure(EngineSettings.Default with { Run = new RunSettings(RunMode.Parallel, 3) });
        Assert.Equal(new RunSettings(RunMode.Parallel, 3), Engine.RunSettings);
        Engine.Configure(EngineSettings.Default);
        Assert.Equal(RunSettings.Default, Engine.RunSettings);

        await AskAsync();
        _bench.WriteNow(OfFolder, """{ "coverageTools.run.mode": "parallel", "coverageTools.exclude": ["b"] }""");
        _bench.Advance(750);
        await Eventually.TrueAsync(() => Searched["/w"].Exclude is ["b"]);
        _bench.WriteNow(OfFolder, """{ "coverageTools.run.mode": "sequential", "coverageTools.exclude": ["c"] }""");
        _bench.Advance(750);
        await Eventually.TrueAsync(() => Searched["/w"].Exclude is ["c"]);
        Assert.Equal(RunMode.Sequential, Engine.RunSettings.Mode);

        await AskAsync();
        _bench.RemoveNow(OfFolder);
        _bench.Advance(750);
        await Eventually.TrueAsync(() => Searched["/w"].Exclude.SequenceEqual(Settings.Default.Exclude));
        Assert.Equal(RunMode.Sequential, Engine.RunSettings.Mode);

        // It is of what is open.
        await AskAsync();
        Engine.Close();
        await _bench.OpenAsync(EngineBench.Folder);
        Assert.Equal(RunMode.Sequential, Engine.RunSettings.Mode);
        Assert.Empty(_bench.Notices);
    }

    [Fact]
    public async Task On_Windows_the_file_is_found_whatever_its_letter_case()
    {
        var files = new MemoryReader(PathRules.Windows, @"C:\W");
        files.Write(".vscode/settings.json", """{ "coverageTools.exclude": ["a"] }""");
        var discovery = new FakeDiscovery();
        var events = new FakeFileEvents(PathRules.Windows, files.KindOf);
        var clock = new ManualClock();
        using var engine = new CoverageEngine(new EngineOptions { C8Bin = "c8.js" }, new EngineServices
        {
            Clock = clock,
            MakeReader = () => files,
            Discovery = discovery,
            MakeFileEvents = _ => events,
        });
        engine.Open(WorkspaceRoots.ForFolder(@"C:\W", PathRules.Windows));
        await engine.WhenReadyAsync().WaitAsync(Limits.Long);
        Assert.Equal(["a"], discovery.Requests.Last().Settings[@"C:\W"].Exclude);

        files.Write(".vscode/settings.json", """{ "coverageTools.exclude": ["b"] }""");
        events.Raise(FileEventKind.Changed, @"C:\W\.VSCode\Settings.JSON");
        clock.Advance(TimeSpan.FromMilliseconds(750));
        await Eventually.TrueAsync(() => discovery.Requests.Last().Settings[@"C:\W"].Exclude is ["b"]);
    }
}
