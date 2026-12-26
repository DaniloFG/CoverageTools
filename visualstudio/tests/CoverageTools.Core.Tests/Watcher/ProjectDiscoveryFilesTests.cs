using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

/// <summary>What is known while files and folders come and go. The search is that of the extension, and the disk is in memory.</summary>
public sealed class ProjectDiscoveryFilesTests : IDisposable
{
    private const string TestProject =
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /></ItemGroup></Project>""";

    private readonly ManualClock _clock = new();
    private readonly MemoryReader _files = new(PathRules.Posix, "/w");
    private readonly ConcurrentQueue<string> _asked = new();
    private readonly ConcurrentQueue<string> _log = new();
    private readonly FakeFileEvents _events;
    private readonly ProjectDiscovery _discovery;

    /// <summary>While it is closed, the disk does not tell what a path is.</summary>
    private readonly ManualResetEventSlim _disk = new(true);
    private IReadOnlyList<RootFolder> _folders = [];

    /// <summary>Called when a search has found what there is, before it gives that.</summary>
    private volatile Action? _onFound;

    /// <summary>Each look at a path and each search makes one.</summary>
    private int _readers;

    public ProjectDiscoveryFilesTests()
    {
        _files.Write("web/package.json", PackageOf("web"));
        _files.Write("web/a.test.js", "");
        _files.Write("T/T.csproj", TestProject);
        _events = new FakeFileEvents(PathRules.Posix, path =>
        {
            _asked.Enqueue(path);
            _disk.Wait(Limits.Long);
            return _files.KindOf(path);
        });
        Open(".");
        _discovery = new ProjectDiscovery(new ProjectDiscoveryServices
        {
            Discovery = new Discovery(),
            Events = _events,
            MakeReader = () =>
            {
                Interlocked.Increment(ref _readers);
                return new Reader(_files, () => _onFound?.Invoke());
            },
            Request = () => new DiscoveryRequest
            {
                Folders = _folders,
                Settings = new Dictionary<string, Settings>(),
                Adapters = AdapterRegistry.ForDiscovery,
            },
            Changed = _ => { },
            Log = _log.Enqueue,
            Clock = _clock,
        });
    }

    private int Discoveries => _log.Count(line => line.StartsWith("Discovery finished", StringComparison.Ordinal));

    private IEnumerable<string> Names => _discovery.Current!.Projects.Select(project => project.Name);

    /// <summary>The tests that are known of the project in "web", relative to it.</summary>
    private IEnumerable<string> TestsOfWeb =>
        _discovery.Current!.TestFiles[Project.KeyOf("/w/web/package.json")].Select(path => PathRules.Posix.Relative("/w/web", path));

    public void Dispose()
    {
        _disk.Set();
        _discovery.Dispose();
    }

    [Fact]
    public async Task What_is_deleted_and_was_not_known_costs_nothing_however_many_tests_there_are()
    {
        for (var i = 0; i < 10_000; i++) _files.Write($"web/src/m{i % 100}/t{i}.test.js", "");
        await StartAsync();
        Assert.Equal(10_001, TestsOfWeb.Count());

        for (var i = 0; i < 150; i++) Raise(FileEventKind.Deleted, $"web/src/m{i % 100}/__snapshots__/t{i}.test.js.snap");
        string[] others = ["web/src/m1/Old.Parts", "web/src/m1/old", "web/src/m1/other.test.js", "web/tools/test_x.py", "T/Helper.cs", "docs"];
        foreach (var path in others) Raise(FileEventKind.Deleted, path);
        var isBusy = _discovery.IsBusy;
        await AdvanceAsync(5000);
        Assert.Empty(_asked);
        Assert.Equal(0, _readers);
        Assert.Equal(1, Discoveries);
        Assert.False(isBusy);
    }

    [Fact]
    public async Task A_test_that_is_deleted_or_a_folder_with_tests_in_it_is_no_longer_known_without_a_search()
    {
        foreach (var path in new[] { "src/x/b.test.js", "src/x/c.test.js", "src/d.test.js" }) _files.Write($"web/{path}", "");
        await StartAsync();
        Assert.Equal(["a.test.js", "src/d.test.js", "src/x/b.test.js", "src/x/c.test.js"], TestsOfWeb);

        Delete("web/a.test.js");
        await IdleAsync();
        Assert.Equal(["src/d.test.js", "src/x/b.test.js", "src/x/c.test.js"], TestsOfWeb);
        Delete("web/src/x");
        await AdvanceAsync(5000);
        Assert.Equal(["src/d.test.js"], TestsOfWeb);
        Assert.Empty(_files.Searched);
        Assert.Equal(1, Discoveries);
    }

    [Theory]
    [InlineData("Acme.Json", "Loja.Json")]
    [InlineData("Acme.Xml", "Loja.Xml")]
    [InlineData("Acme.Db", "Loja.Db")]
    [InlineData("Acme.Tests", "Loja.Tests")]
    [InlineData("acme", "loja")]
    public async Task The_project_in_a_folder_that_is_renamed_is_where_it_is_now(string before, string after)
    {
        _files.Write($"{before}/tests/Acme.csproj", TestProject);
        await StartAsync();
        Assert.Contains($"/w/{before}/tests/Acme.csproj", _discovery.Current!.Projects.Select(project => project.DefiningFile));

        // Two events, and none for what is in it.
        _files.Write($"{after}/tests/Acme.csproj", TestProject);
        Delete(before);
        Raise(FileEventKind.Created, after);
        await AdvanceAsync(750);
        var acme = _discovery.Current!.Projects.Where(project => project.Name == "Acme");
        Assert.Equal([$"/w/{after}/tests/Acme.csproj"], acme.Select(project => project.DefiningFile));
        Assert.Equal(2, Discoveries);
    }

    [Fact]
    public async Task A_deleted_folder_with_a_solution_or_with_an_open_folder_that_has_projects_makes_a_search()
    {
        Open(".", "more/Inner.Json");
        _files.Write("sols/All.sln", "Project(\"{1}\") = \"T\", \"..\\T\\T.csproj\", \"{2}\"\r\nEndProject\r\n");
        _files.Write("more/Inner.Json/api/package.json", PackageOf("api"));
        await StartAsync();
        Assert.Equal(["/w/sols/All.sln"], _discovery.Current!.Solutions.Keys);
        Assert.Equal(["T", "web", "api"], Names);

        Delete("sols");
        await AdvanceAsync(750);
        Assert.Empty(_discovery.Current!.Solutions);

        Delete("more");
        await AdvanceAsync(750);
        Assert.Equal(["T", "web"], Names);
        Assert.Equal(3, Discoveries);
    }

    [Fact]
    public async Task A_solution_is_gone_once_another_folder_has_taken_the_place_of_its_own()
    {
        _files.Write("sols/All.sln", "Project(\"{1}\") = \"T\", \"..\\T\\T.csproj\", \"{2}\"\r\nEndProject\r\n");
        await StartAsync();
        Assert.Equal(["/w/sols/All.sln"], _discovery.Current!.Solutions.Keys);

        // Two events, and none for what is in them.
        _files.Remove("sols");
        _files.Write("sols/notes.txt", "");
        Raise(FileEventKind.Deleted, "sols");
        Raise(FileEventKind.Created, "sols");
        await AdvanceAsync(750);
        Assert.Empty(_discovery.Current!.Solutions);
        Assert.Equal(["T", "web"], Names);
        Assert.Equal(2, Discoveries);
    }

    [Fact]
    public async Task What_is_deleted_while_a_search_that_found_it_still_runs_does_not_stay()
    {
        // The first search: until it ends nothing is known. More changes than are looked at one by one are left to it.
        await WhileSearchingAsync(() => _ = _discovery.DiscoverAsync(), () =>
        {
            Delete("web/a.test.js");
            for (var i = 0; i < 1000; i++) Raise(FileEventKind.Changed, $"T/F{i}.cs");
        });
        Assert.Equal(["T", "web"], Names);
        Assert.Empty(TestsOfWeb);

        // A later one, which finds a test that was not known until then.
        _files.Write("web/b.test.js", "");
        await WhileSearchingAsync(() => _ = _discovery.DiscoverAsync(), () => Delete("web/b.test.js"));
        Assert.Empty(TestsOfWeb);

        // The search of a folder that was moved in.
        _files.Write("web/more/c.test.js", "");
        _files.Write("web/more/d.test.js", "");
        await WhileSearchingAsync(() => Raise(FileEventKind.Created, "web/more"), () => Delete("web/more/c.test.js"));
        Assert.Equal(["more/d.test.js"], TestsOfWeb);
        Assert.Equal(2, Discoveries);
    }

    [Fact]
    public async Task What_was_deleted_while_a_search_ran_is_looked_at_before_what_was_created_since()
    {
        // On Windows both may be one file, renamed in letter case only: it is there under either name, and the new one has the last word.
        await WhileSearchingAsync(() => _ = _discovery.DiscoverAsync(), () =>
        {
            Delete("web/a.test.js");
            Create("web/b.test.js");
        });
        Assert.Equal(["/w/web/a.test.js", "/w/web/b.test.js"], _asked);
        Assert.Equal(["b.test.js"], TestsOfWeb);
    }

    [Fact]
    public async Task A_test_that_is_created_while_a_search_finds_its_project_for_the_first_time_is_known()
    {
        await StartAsync();
        _files.Write("api/package.json", PackageOf("api"));
        await WhileSearchingAsync(() => _ = _discovery.DiscoverAsync(), () => Create("api/a.test.js"));
        Assert.Equal(["T", "api", "web"], Names);
        Assert.Equal(["/w/api/a.test.js"], _discovery.Current!.TestFiles[Project.KeyOf("/w/api/package.json")]);
        Assert.Equal(2, Discoveries);
    }

    [Fact]
    public async Task What_is_deleted_when_the_first_search_has_failed_is_forgotten()
    {
        await WhileSearchingAsync(() => _ = _discovery.DiscoverAsync(), () =>
        {
            Delete("web/a.test.js");
            throw new InvalidOperationException("no luck");
        });
        Assert.Null(_discovery.Current);
        Delete("web");
        Assert.False(_discovery.IsBusy);
        Assert.Equal(["Project discovery failed: no luck"], _log);
    }

    [Fact]
    public async Task A_folder_that_is_moved_in_while_a_search_runs_is_found()
    {
        await WhileSearchingAsync(() => _ = _discovery.DiscoverAsync(), () => Create("web/more", "/b.test.js"));
        Assert.Equal(["a.test.js", "more/b.test.js"], TestsOfWeb);

        await WhileSearchingAsync(() => _ = _discovery.DiscoverAsync(), () => Create("tests/App.Tests", "/App.Tests.csproj", TestProject));
        Assert.Equal(["T", "App.Tests", "web"], Names);
    }

    [Fact]
    public async Task The_disk_is_asked_once_what_a_new_path_is_when_its_name_leaves_it_open_and_only_a_folder_is_looked_into()
    {
        await StartAsync();
        Create("web/photo.webp");
        Create("web/LICENSE");
        await AdvanceAsync(5000);
        Assert.Equal(["/w/web/photo.webp", "/w/web/LICENSE"], _asked);
        Assert.Equal(0, _readers);

        Create("web/New.Parts", "/b.test.js");
        await AdvanceAsync(5000);
        Assert.Equal(["/w/web/photo.webp", "/w/web/LICENSE", "/w/web/New.Parts"], _asked);
        Assert.Equal(["New.Parts/b.test.js", "a.test.js"], TestsOfWeb);
        Assert.Equal(1, Discoveries);
    }

    [Fact]
    public async Task Of_25_000_images_that_are_created_500_at_a_time_each_is_asked_about_once_and_none_gives_a_look_or_a_search()
    {
        await StartAsync();
        for (var i = 0; i < 25_000; i += 500)
        {
            CreateMany(i, 500, "web/images/{0}.webp");
            await AdvanceAsync(200);
        }
        await AdvanceAsync(5000);
        Assert.Equal(0, _readers);
        Assert.Equal(1, Discoveries);
        Assert.Equal(25_000, _asked.Count);
        Assert.Equal(25_000, _asked.Distinct().Count());
    }

    [Fact]
    public async Task A_thousand_new_paths_may_wait_for_the_disk()
    {
        await StartAsync();
        _disk.Reset();
        CreateMany(0, 1, "web/images/{0}.webp");
        await Eventually.TrueAsync(() => _asked.Count == 1);
        CreateMany(1, 1000, "web/images/{0}.webp");
        Assert.Equal(0, _clock.Waiting);
        _disk.Set();
        await AdvanceAsync(5000);
        Assert.Equal(1001, _asked.Count);
        Assert.Equal(1, Discoveries);
    }

    [Theory]
    [InlineData("web/images/{0}.webp", "", true)]
    [InlineData("web/images/{0}.webp", "", false)]
    [InlineData("web/parts/p{0}", "/index.html", true)]
    [InlineData("web/parts/p{0}", "/index.html", false)]
    public async Task A_burst_that_the_disk_does_not_keep_up_with_gives_one_search_when_it_is_over(string path, string file, bool isToldInTheBurst)
    {
        await StartAsync();
        _disk.Reset();
        CreateMany(0, 1, path, file);
        await Eventually.TrueAsync(() => _asked.Count == 1);
        for (var i = 1; i < 25_000; i += 500)
        {
            CreateMany(i, 500, path, file);
            _clock.Advance(TimeSpan.FromMilliseconds(200));
        }
        // What the disk tells only now is seen by the search, too.
        if (isToldInTheBurst)
        {
            _disk.Set();
            await IdleAsync();
        }
        Create("tests/App.Tests", "/App.Tests.csproj", TestProject);
        _clock.Advance(TimeSpan.FromMilliseconds(749));
        Assert.Equal(1, _clock.Waiting);
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(0, _clock.Waiting);
        _disk.Set();
        await AdvanceAsync(5000);
        Assert.Single(_asked);
        Assert.Equal(1, _readers);
        Assert.Equal(2, Discoveries);
        Assert.Equal(["T", "App.Tests", "web"], Names);

        // The burst is over: the next path is asked about again.
        CreateMany(30_000, 1, path, file);
        await AdvanceAsync(5000);
        Assert.Equal(["/w/" + string.Format(path, 0), "/w/" + string.Format(path, 30_000)], _asked);
        Assert.Equal(2, Discoveries);
    }

    [Fact]
    public async Task Thousands_of_folders_that_are_created_give_one_search_when_the_burst_is_over()
    {
        await StartAsync();
        // What each of them is, is told before any of them is looked into.
        _disk.Reset();
        CreateMany(0, 500, "web/parts/p{0}", "/index.html");
        _disk.Set();
        for (var i = 500; i < 5000; i += 500)
        {
            await AdvanceAsync(200);
            CreateMany(i, 500, "web/parts/p{0}", "/index.html");
        }
        await AdvanceAsync(5000);
        Assert.Equal(2, Discoveries);
        Assert.Equal(1, _readers);
    }

    [Fact]
    public async Task During_such_a_burst_a_test_is_looked_at_as_ever_and_a_project_file_is_not_kept_waiting()
    {
        await StartAsync();
        _disk.Reset();
        CreateMany(0, 1500, "web/images/{0}.webp");
        _disk.Set();
        await IdleAsync();
        Assert.Equal(1, _clock.Waiting);
        Create("web/b.test.js");
        Delete("web/a.test.js");
        await IdleAsync();
        Assert.Equal(["b.test.js"], TestsOfWeb);
        Assert.Equal(1, Discoveries);

        Create("new/package.json", "", PackageOf("new"));
        for (var i = 0; i < 4; i++)
        {
            CreateMany(2000 + i, 1, "web/images/{0}.webp");
            await AdvanceAsync(200);
        }
        Assert.Equal(["T", "new", "web"], Names);
        Assert.Equal(2, Discoveries);
    }

    [Theory]
    [InlineData("js")]
    [InlineData("jsx")]
    [InlineData("ts")]
    [InlineData("tsx")]
    [InlineData("mjs")]
    [InlineData("cjs")]
    [InlineData("mts")]
    [InlineData("cts")]
    public async Task A_test_that_is_created_is_known_at_once_in_every_language_of_Node(string extension)
    {
        await StartAsync();
        Create($"web/b.test.{extension}");
        await IdleAsync();
        Assert.Equal(["a.test.js", $"b.test.{extension}"], TestsOfWeb);
        Assert.Equal(1, Discoveries);
    }

    private static string PackageOf(string name) => $$"""{ "name": "{{name}}", "scripts": { "test": "jest" } }""";

    private void Open(params string[] folders)
    {
        _folders = folders.Select(folder => new RootFolder(_files.At(folder), folder)).ToArray();
        _events.Watch(_folders, _folders.ToDictionary(folder => folder.Path, _ => Settings.Default.Exclude));
    }

    private void Raise(FileEventKind kind, string path) => _events.Raise(kind, _files.At(path));

    /// <param name="file">What there is in it, when the path is a folder.</param>
    private void Create(string path, string file = "", string text = "")
    {
        _files.Write(path + file, text);
        Raise(FileEventKind.Created, path);
    }

    private void CreateMany(int from, int count, string path, string file = "")
    {
        for (var i = from; i < from + count; i++) Create(string.Format(path, i), file);
    }

    private void Delete(string path)
    {
        _files.Remove(path);
        Raise(FileEventKind.Deleted, path);
    }

    /// <summary>Does something once the search that <paramref name="start"/> brings about has found what there is, before it gives that.</summary>
    private async Task WhileSearchingAsync(Action start, Action act)
    {
        _onFound = () =>
        {
            _onFound = null;
            act();
        };
        start();
        await AdvanceAsync(5000);
        Assert.Null(_onFound);
    }

    private Task IdleAsync() => Eventually.TrueAsync(() => !_discovery.IsBusy);

    private async Task StartAsync()
    {
        await _discovery.DiscoverAsync().WaitAsync(Limits.Long);
        await IdleAsync();
        _readers = 0;
        _files.Searched.Clear();
    }

    /// <summary>Lets time pass once what has happened until now was followed.</summary>
    private async Task AdvanceAsync(double milliseconds)
    {
        await IdleAsync();
        _clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
        await IdleAsync();
    }

    private sealed class Reader(IFileReader files, Action onFound) : IFileReader
    {
        public PathRules Rules => files.Rules;

        public string? ReadText(string path) => files.ReadText(path);

        public PathKind KindOf(string path) => files.KindOf(path);

        public IReadOnlyList<string> Find(
            string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default)
        {
            var found = files.Find(directory, include, exclude, cancellationToken);
            onFound();
            return found;
        }

        public DateTime? LastWriteTimeUtc(string path) => files.LastWriteTimeUtc(path);
    }
}
