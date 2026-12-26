using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

public sealed class ReportWatcherTests : IDisposable
{
    private static readonly RootFolder One = new("/w/one", "one");
    private static readonly RootFolder Two = new("/w/two", "two");

    private readonly ManualClock _clock = new();
    private readonly MemoryReader _files = new(PathRules.Posix, "/w");
    private readonly ConcurrentQueue<string> _asked = new();
    private readonly FakeFileEvents _events;
    private readonly CoverageStore _coverage = new(rules: PathRules.Posix);
    private readonly ConcurrentQueue<string> _log = new();
    private readonly List<(string Report, string[] Roots)> _loaded = [];
    private readonly HashSet<string> _running = [];
    private readonly ReportWatcher _watcher;
    private Func<string, ParsedReport> _load = path => Report(path + ".js");

    /// <summary>Null while the first search is under way.</summary>
    private Project[]? _projects = [];
    private Action _onAsked = () => { };
    private Action<CancellationToken> _onFind = _ => { };
    private Action<CancellationToken> _onLoad = _ => { };

    public ReportWatcherTests()
    {
        _events = new FakeFileEvents(PathRules.Posix, path =>
        {
            _asked.Enqueue(path);
            return _files.KindOf(path);
        });
        _watcher = new ReportWatcher(Services());
        Watch(Settings.Default, One, Two);
    }

    private IEnumerable<string> Loaded => _loaded.Select(load => load.Report);

    private IEnumerable<string> Keys => _coverage.Snapshot().Projects.Select(project => project.Key);

    public void Dispose() => _watcher.Dispose();

    [Fact]
    public void Nothing_is_read_and_no_timer_runs_until_something_happens()
    {
        _files.Write("one/coverage/lcov.info", "");
        Advance(60_000);

        Assert.Empty(_loaded);
        Assert.Empty(_files.Searched);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void A_file_that_is_no_coverage_report_is_dropped_without_a_word()
    {
        _load = _ => throw new NotCoverageReportException("not a report");
        Written("one/coverage.xml");
        Advance(5000);

        Assert.Equal(["/w/one/coverage.xml"], Loaded);
        Assert.Empty(_log);
        Assert.Empty(Keys);
    }

    [Fact]
    public void A_report_that_cannot_be_read_is_told_and_tried_once_more_after_a_second()
    {
        _load = _ => throw new ReportParseException("unexpected end");
        Written("one/coverage/lcov.info");
        Advance(750);
        Assert.Single(_loaded);
        Advance(1000);
        Assert.Equal(2, _loaded.Count);
        Advance(5000);
        Assert.Equal(2, _loaded.Count);
        Assert.Equal(Enumerable.Repeat("Could not read the coverage report /w/one/coverage/lcov.info yet: unexpected end", 2), _log);
    }

    [Fact]
    public void Any_other_failure_is_told_once_and_the_report_dropped()
    {
        _load = _ => throw new IOException("the disk is gone");
        Written("one/coverage/lcov.info");
        Advance(5000);

        Assert.Single(_loaded);
        Assert.Equal(["Could not load the coverage report /w/one/coverage/lcov.info: the disk is gone"], _log);
    }

    [Fact]
    public void A_coverage_data_file_of_Python_is_left_alone_whatever_the_globs_say()
    {
        Watch(Settings.Default with { WatchGlobs = ["**/.coverage", "**/*"] }, One);
        Written("one/.coverage");
        Written("one/api/.COVERAGE");
        Assert.Equal(0, _clock.Waiting);
        _files.Write("one/moved/.coverage", "", _clock.UtcNow);
        _files.Write("one/moved/lcov.info", "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/.coverage"));
        _events.Raise(FileEventKind.Created, _files.At("one/moved"));
        Advance(5000);

        Assert.Equal(["/w/one/moved/lcov.info"], Loaded);
        Assert.Empty(_files.Read);
    }

    [Fact]
    public void A_folder_with_the_name_of_that_file_is_searched_like_any_other()
    {
        _files.Write("one/.coverage/coverage/lcov.info", "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/.coverage"));
        Advance(5000);
        Assert.Equal(["/w/one/.coverage/coverage/lcov.info"], Loaded);
    }

    [Fact]
    public void What_is_in_no_folder_or_excluded_starts_nothing()
    {
        Written("elsewhere/coverage/lcov.info");
        Written("one/node_modules/pkg/coverage/lcov.info");

        Assert.Equal(0, _clock.Waiting);
        Advance(5000);
        Assert.Empty(_loaded);
    }

    [Fact]
    public void The_settings_of_a_folder_are_told_where_they_are_excluded_but_neither_read_nor_searched()
    {
        Watch(Settings.Default with { WatchGlobs = ["**/*.json"], Exclude = ["**/.*/**"] }, One);
        Written("one/.vscode/settings.json");
        _files.Write("one/.vscode/coverage/coverage-final.json", "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/.vscode"));
        Advance(5000);
        Assert.Empty(_loaded);
        Assert.Empty(_files.Searched);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void A_failure_that_nobody_expects_in_a_search_is_logged_and_the_next_one_goes_well()
    {
        _onFind = _ => throw new InvalidOperationException("no luck");
        _files.Write("one/moved/coverage/lcov.info", "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/moved"));
        Advance(5000);
        Assert.StartsWith("Unexpected error: System.InvalidOperationException: no luck", Assert.Single(_log));
        Assert.Equal(0, _clock.Waiting);

        _onFind = _ => { };
        _events.Raise(FileEventKind.Created, _files.At("one/moved"));
        Advance(5000);
        Assert.Equal(["/w/one/moved/coverage/lcov.info"], Loaded);
    }

    [Fact]
    public void A_report_that_is_deleted_starts_nothing()
    {
        _events.Raise(FileEventKind.Deleted, _files.At("one/coverage/lcov.info"));
        _events.Raise(FileEventKind.Deleted, _files.At("one/coverage"));
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void The_reports_are_read_with_the_paths_of_every_folder()
    {
        Watch(new Dictionary<string, Settings> { ["/w/one"] = Settings.Default, ["/w/two"] = Settings.Default with { WatchEnabled = false } }, One, Two);
        Written("one/coverage/lcov.info");
        Advance(750);
        Assert.Equal(["/w/one", "/w/two"], Assert.Single(_loaded).Roots);
    }

    [Fact]
    public void Two_results_folders_under_one_TestResults_that_cover_the_same_share_a_key()
    {
        _load = _ => Report("/w/one/api/A.cs") with { Signature = "Api" };
        Written("one/api/TestResults/1111/coverage.cobertura.xml");
        Written("one/api/TestResults/2222/coverage.cobertura.xml");
        Advance(750);

        Assert.Equal(
            ["/w/one/api/TestResults/1111/coverage.cobertura.xml", "/w/one/api/TestResults/2222/coverage.cobertura.xml"], Loaded);
        Assert.Equal(["unowned:/w/one/api/TestResults#Api"], Keys);
    }

    [Fact]
    public void Two_projects_nobody_knows_that_write_in_one_TestResults_are_both_taken_in()
    {
        _load = path => path.Contains("1111") ? Report("/w/one/api/A.cs") with { Signature = "Api" } : Report("/w/one/web/B.cs") with { Signature = "Web" };
        Written("one/TestResults/1111/coverage.cobertura.xml");
        Written("one/TestResults/2222/coverage.cobertura.xml");
        Advance(750);
        Assert.Equal(["unowned:/w/one/TestResults#Api", "unowned:/w/one/TestResults#Web"], Keys);
    }

    [Fact]
    public void A_report_none_of_whose_files_is_found_keeps_the_earlier_coverage_and_says_why()
    {
        Written("one/coverage/lcov.info");
        Advance(750);
        Assert.Single(_coverage.Snapshot().Files);

        _load = _ => new ParsedReport([], "", 4);
        Written("one/coverage/lcov.info");
        Advance(750);
        Assert.Single(_coverage.Snapshot().Files);
        Assert.Single(_log, line => line.Contains("4 file(s)"));
        Assert.Single(_log, line => line.StartsWith("Loaded"));
    }

    [Theory]
    [InlineData("TestResults/1/coverage.cobertura.xml", "dotnet")]
    [InlineData("coverage/coverage-final.json", "node")]
    [InlineData("coverage/lcov.info", "node")]
    [InlineData("coverage/cobertura-coverage.xml", "node")]
    [InlineData("coverage.xml", "python")]
    [InlineData("coverage.lcov", "python")]
    public void Of_three_projects_in_one_directory_a_report_waits_only_for_the_run_of_its_own_and_replaces_what_that_run_gave(string report, string owner)
    {
        _projects = [Sharing("dotnet"), Sharing("node"), Sharing("python")];
        _coverage.Replace(owner, Report("/w/one/a.js").Files);
        _running.Add(owner);
        Written("one/" + report);
        Advance(5000);
        Assert.Empty(_loaded);

        _running.Clear();
        _running.UnionWith(_projects.Select(project => project.Key).Where(key => key != owner));
        Written("one/" + report);
        Advance(750);
        Assert.Single(_loaded);
        Assert.Equal([owner], Keys);
    }

    [Theory]
    [InlineData("coverage/coverage-final.json coverage/lcov.info coverage/cobertura-coverage.xml", "coverage/coverage-final.json")]
    [InlineData(".coverage coverage.xml", "coverage.xml")]
    [InlineData("coverage/cobertura-coverage.xml coverage.xml", "coverage/cobertura-coverage.xml coverage.xml")]
    public void Of_two_projects_in_one_directory_one_report_each_is_read_however_many_formats_they_write(string written, string read)
    {
        _projects = [Sharing("node"), Sharing("python")];
        foreach (var report in written.Split(' ')) Written("one/" + report);
        Advance(5000);
        Assert.Equal(read.Split(' ').Select(report => $"Loaded /w/one/{report} (1 file(s))."), _log);
    }

    [Fact]
    public void A_report_replaces_the_one_before_it_when_other_projects_come_to_the_directory_or_leave_it()
    {
        foreach (var found in new[] { "python", "node python", "python node", "dotnet node python", "python" })
        {
            _projects = found.Split(' ').Select(Sharing).ToArray();
            Written("one/coverage.xml");
            Advance(750);
            Assert.Equal(["python"], Keys);
        }
        Assert.Equal(5, _loaded.Count);
    }

    [Fact]
    public void A_report_of_a_project_is_stored_under_its_key_and_left_alone_while_the_project_is_run()
    {
        _projects = [WatcherProject.Of("web", "/w/one/web", "node")];
        _running.Add("web");
        Written("one/web/coverage/lcov.info");
        Assert.Equal(0, _clock.Waiting);
        Advance(5000);
        Assert.Empty(_loaded);

        _running.Clear();
        Written("one/web/coverage/lcov.info");
        Advance(750);
        Assert.Equal(["web"], Keys);
        Assert.Equal(["Loaded /w/one/web/coverage/lcov.info (1 file(s))."], _log);
    }

    [Theory]
    [InlineData("coverage.xml", "node", "dotnet")] // A name that no tool of theirs gives.
    [InlineData("TestResults/1/coverage.cobertura.xml", "dotnet", "dotnet")]
    public void A_report_that_may_be_of_either_of_two_projects_is_left_alone_while_one_of_them_is_run(string report, string first, string second)
    {
        _projects = [WatcherProject.Of("first", "/w/one", first), WatcherProject.Of("second", "/w/one", second)];
        foreach (var running in new[] { "first", "second" })
        {
            _running.Add(running);
            Written("one/" + report);
            Assert.Equal(0, _clock.Waiting);
            Advance(5000);
            Assert.Empty(_loaded);
            _running.Clear();
        }
        Written("one/" + report);
        Advance(750);
        Assert.Single(_loaded);
        Assert.Equal(["first#cobertura"], Keys);
    }

    [Fact]
    public void A_file_that_is_no_report_is_not_read_and_a_name_without_extension_is_looked_at_once()
    {
        _files.Write("one/README", "");
        _events.Raise(FileEventKind.Created, _files.At("one/src/a.js"));
        _events.Raise(FileEventKind.Created, _files.At("one/README"));
        _events.Raise(FileEventKind.Changed, _files.At("one/LICENSE"));
        Advance(5000);

        Assert.Empty(_loaded);
        Assert.Equal(["/w/one/README"], _asked);
        Assert.Empty(_files.Searched);
    }

    [Theory]
    [InlineData("a.ts")]
    [InlineData("a.TS")]
    [InlineData("a.b.json")]
    [InlineData("package-lock.json")]
    [InlineData("app.csproj")]
    [InlineData("x.tmp")]
    public void A_name_that_is_certainly_that_of_a_file_starts_nothing(string name)
    {
        _events.Raise(FileEventKind.Created, _files.At("one/src/" + name));
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void A_folder_that_is_created_with_reports_in_it_is_searched_for_their_names()
    {
        _files.Write("one/coverage/lcov.info", "", _clock.UtcNow);
        _files.Write("one/coverage/lcov-report/index.html", "", _clock.UtcNow);
        // Its name is that of a report, but not its place.
        _files.Write("one/coverage/lcov-report/lcov.info", "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/coverage"));
        Advance(749);
        Assert.Empty(_files.Searched);
        Advance(1);
        Assert.Equal(["/w/one/coverage"], _files.Searched);
        Assert.Empty(_loaded);
        Advance(750);

        Assert.Equal(["/w/one/coverage/lcov.info"], Loaded);
        Assert.Equal(["Loaded /w/one/coverage/lcov.info (1 file(s))."], _log);
        Assert.Equal(0, _clock.Waiting);
    }

    [Theory]
    [InlineData("**/{out,dist}/*.xml", "moved/out/r.xml")]
    [InlineData("**/{coverage/lcov.info,out/r.xml}", "moved/out/r.xml")]
    [InlineData("**/{coverage/lcov.info,out/r.xml}", "moved/coverage/lcov.info")]
    [InlineData("reports/**", "reports/a/r.xml")]
    [InlineData("**/*", "reports/a/r.xml")]
    [InlineData("**/reports/", "reports/a/r.xml", false)]
    [InlineData(@"moved\*.xml", "moved/r.xml")]
    [InlineData("moved/{r,s}.{xml,info}", "moved/s.info")]
    public void A_created_folder_is_searched_for_whatever_the_globs_name(string glob, string report, bool found = true)
    {
        Watch(Settings.Default with { WatchGlobs = [glob] }, One);
        _files.Write("one/" + report, "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/" + report.Split('/')[0]));
        Advance(5000);
        Assert.Equal(found ? ["/w/one/" + report] : [], Loaded);
    }

    [Fact]
    public void Folders_created_together_are_searched_once_from_the_outermost()
    {
        _files.Write("one/out/coverage/lcov.info", "", _clock.UtcNow);
        _files.Write("one/out2/coverage/lcov.info", "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/out/coverage"));
        _events.Raise(FileEventKind.Created, _files.At("one/out"));
        _events.Raise(FileEventKind.Created, _files.At("one/out2"));
        Advance(1500);

        Assert.Equal(["/w/one/out", "/w/one/out2"], _files.Searched);
        Assert.Equal(["/w/one/out", "/w/one/out2"], _asked);
        Assert.Equal(["/w/one/out/coverage/lcov.info", "/w/one/out2/coverage/lcov.info"], Loaded.Order());
    }

    [Fact]
    public void The_old_reports_of_a_folder_that_is_moved_in_are_not_read()
    {
        _files.Write("one/moved/a/coverage/lcov.info", "", _clock.UtcNow.AddMinutes(-5));
        _files.Write("one/moved/b/coverage/lcov.info", "", _clock.UtcNow.AddMilliseconds(-59_250));
        _files.Write("one/moved/c/coverage/lcov.info", "", _clock.UtcNow.AddMilliseconds(-59_251));
        _events.Raise(FileEventKind.Created, _files.At("one/moved"));
        Advance(5000);

        Assert.Single(_files.Searched);
        // A minute old to the millisecond when the folder is searched, and one more.
        Assert.Equal(["/w/one/moved/b/coverage/lcov.info"], Loaded);
    }

    [Fact]
    public void A_folder_in_an_excluded_one_or_in_that_of_git_is_neither_looked_at_nor_searched()
    {
        foreach (var folder in (string[])["one/node_modules/pkg/coverage", "one/.git/refs/heads/x", "one/.git/FETCH_HEAD", "one/sub/.git/objects/ab"])
        {
            _files.Write(folder + "/lcov.info", "", _clock.UtcNow);
            _events.Raise(FileEventKind.Created, _files.At(folder));
        }
        Assert.Equal(0, _clock.Waiting);
        Advance(5000);
        Assert.Empty(_asked);
        Assert.Empty(_files.Searched);
        Assert.Empty(_loaded);
    }

    [Fact]
    public void The_excluded_folders_and_that_of_git_in_a_created_one_are_not_searched()
    {
        Watch(Settings.Default with { WatchGlobs = ["**/lcov.info"], Exclude = ["**/node_modules/**", "moved/gen/**"] }, One);
        foreach (var report in (string[])["node_modules/p/lcov.info", ".git/lcov.info", "sub/.git/lcov.info", "gen/lcov.info", "lcov.info"])
            _files.Write("one/moved/" + report, "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/moved"));
        Advance(5000);
        Assert.Equal(["/w/one/moved/lcov.info"], Loaded);
    }

    [Fact]
    public void A_fresh_report_is_found_among_many_old_ones()
    {
        for (var i = 0; i < 60; i++) _files.Write($"one/cov/old{i}/coverage/lcov.info", "", _clock.UtcNow.AddMinutes(-5));
        _files.Write("one/cov/recent/coverage/lcov.info", "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/cov"));
        Advance(1500);
        Assert.Equal(["/w/one/cov/recent/coverage/lcov.info"], Loaded);
    }

    [Fact]
    public void A_created_folder_with_a_dot_in_its_name_is_searched_like_any_other()
    {
        _files.Write("one/my.results/coverage/lcov.info", "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/my.results"));
        _events.Raise(FileEventKind.Created, _files.At("one/src/a.ts"));
        Advance(1500);
        Assert.Equal(["/w/one/my.results"], _files.Searched);
        Assert.Single(_loaded);
    }

    [Fact]
    public void Of_a_long_stream_of_created_paths_at_most_200_are_looked_at()
    {
        for (var i = 0; i < 3000; i++) _events.Raise(FileEventKind.Created, _files.At($"one/gen/d{i}"));
        Assert.Equal(1, _clock.Waiting);
        Advance(5000);
        Assert.Equal(Enumerable.Range(0, 200).Select(i => $"/w/one/gen/d{i}"), _asked);
    }

    [Fact]
    public void The_folder_that_holds_a_long_stream_of_created_paths_is_searched_when_it_came_first()
    {
        _files.Write("one/gen/d2999/coverage/lcov.info", "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/gen"));
        for (var i = 0; i < 3000; i++) _events.Raise(FileEventKind.Created, _files.At($"one/gen/d{i}"));
        Advance(5000);
        Assert.Equal(["/w/one/gen/d2999/coverage/lcov.info"], Loaded);
    }

    [Fact]
    public void A_folder_that_is_deleted_and_created_again_is_looked_at_as_it_is_in_the_end()
    {
        _events.Raise(FileEventKind.Created, _files.At("one/coverage"));
        // Someone else who listens asked at once, when it was gone again.
        Assert.Equal(PathKind.Missing, _files.KindOf("/w/one/coverage"));
        _files.Write("one/coverage/lcov.info", "", _clock.UtcNow);
        _events.Raise(FileEventKind.Created, _files.At("one/coverage"));
        Advance(5000);
        Assert.Equal(["/w/one/coverage/lcov.info"], Loaded);
    }

    [Fact]
    public void When_events_were_lost_the_reports_written_since_a_minute_before_are_read()
    {
        _files.Write("one/api/coverage/lcov.info", "", _clock.UtcNow.AddMinutes(-1));
        _files.Write("one/web/coverage/lcov.info", "", _clock.UtcNow.AddMinutes(-1).AddMilliseconds(-1));
        _files.Write("one/node_modules/p/coverage/lcov.info", "", _clock.UtcNow);
        _files.Write("two/coverage/lcov.info", "", _clock.UtcNow);
        _events.Lose(One);
        Advance(749);
        Assert.Empty(_files.Searched);
        Advance(5000);

        Assert.Equal(["/w/one"], _files.Searched);
        Assert.Equal(["/w/one/api/coverage/lcov.info"], Loaded);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void Losses_that_follow_each_other_are_one_search_for_the_reports_since_the_first()
    {
        _files.Write("one/coverage/lcov.info", "", _clock.UtcNow.AddSeconds(-30));
        _events.Lose(One);
        for (var i = 0; i < 200; i++)
        {
            Advance(500);
            _events.Lose(One);
            _events.Raise(FileEventKind.Created, _files.At("one/obj2/" + i));
        }
        Assert.Empty(_files.Searched);
        Assert.Equal(1, _clock.Waiting);
        Advance(5000);
        Assert.Equal(["/w/one"], _files.Searched);
        Assert.Equal(["/w/one/coverage/lcov.info"], Loaded);
    }

    [Fact]
    public void Of_a_folder_whose_events_were_lost_every_recent_report_is_read()
    {
        // More than of a folder that is moved in: each may be of a project of its own.
        for (var i = 0; i < 300; i++) _files.Write($"one/old/{i}/coverage/lcov.info", "", _clock.UtcNow.AddDays(-1));
        for (var i = 0; i < 70; i++) _files.Write($"one/p{i}/coverage/lcov.info", "", _clock.UtcNow);
        _events.Lose(One);
        Advance(5000);
        Assert.Equal(70, _loaded.Count);
    }

    [Fact]
    public void After_a_loss_a_report_is_read_again_only_when_it_was_written_after_its_last_event()
    {
        Written("one/a/coverage/lcov.info");
        Written("one/b/coverage/lcov.info");
        Advance(5000);
        Assert.Equal(2, _loaded.Count);

        // This event is among those that were lost.
        _files.Write("one/b/coverage/lcov.info", "", _clock.UtcNow);
        _events.Lose(One);
        Advance(5000);
        Assert.Equal(["/w/one/a/coverage/lcov.info", "/w/one/b/coverage/lcov.info", "/w/one/b/coverage/lcov.info"], Loaded);
    }

    [Fact]
    public void A_report_that_was_left_alone_during_a_run_is_not_read_after_a_loss_either()
    {
        _projects = [WatcherProject.Of("web", "/w/one/web", "node")];
        _running.Add("web");
        Written("one/web/coverage/lcov.info");
        Advance(5000);
        _running.Clear();
        _events.Lose(One);
        Advance(5000);
        Assert.Single(_files.Searched);
        Assert.Empty(_loaded);
    }

    [Fact]
    public void A_loss_where_no_reports_are_watched_starts_nothing()
    {
        Watch(Settings.Default with { WatchEnabled = false }, One);
        _events.Lose(One);
        _events.Lose(Two);
        Assert.Equal(0, _clock.Waiting);
        Watch(Settings.Default with { WatchGlobs = [] }, One);
        _events.Lose(One);
        _events.Raise(FileEventKind.Created, "/w/one/coverage");
        _events.Raise(FileEventKind.Created, "/w/one/coverage/lcov.info");
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void What_waits_when_the_folders_change_is_read_when_it_is_still_in_one_of_them()
    {
        _files.Write("one/moved/coverage/lcov.info", "", _clock.UtcNow);
        _files.Write("two/moved/coverage/lcov.info", "", _clock.UtcNow);
        Written("one/coverage/lcov.info");
        Written("two/coverage/lcov.info");
        _events.Raise(FileEventKind.Created, "/w/one/moved");
        _events.Raise(FileEventKind.Created, "/w/two/moved");
        Advance(100);
        Watch(Settings.Default, One, new RootFolder("/w/three", "three"));
        Advance(5000);

        Assert.Equal(["/w/one/coverage/lcov.info", "/w/one/moved/coverage/lcov.info"], Loaded.Order());
        Assert.Equal(["/w/one", "/w/three"], _loaded[0].Roots);
        Assert.Equal(["/w/one/moved"], _files.Searched);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void What_waits_when_the_settings_change_is_read_when_they_still_ask_for_it()
    {
        Written("one/coverage/lcov.info");
        Written("one/coverage.xml");
        Written("one/sub/coverage.xml");
        Advance(100);
        Watch(Settings.Default with { WatchGlobs = ["**/*.xml"], Exclude = ["sub/**"] }, One);
        Advance(5000);
        Assert.Equal(["/w/one/coverage.xml"], Loaded);

        Written("one/coverage.xml");
        Watch(Settings.Default with { WatchEnabled = false }, One);
        Advance(5000);
        Assert.Single(_loaded);
        Assert.All(_log, line => Assert.StartsWith("Loaded", line));
    }

    [Fact]
    public void A_report_that_is_read_while_everything_is_closed_is_not_stored()
    {
        _load = path =>
        {
            _watcher.Watch([], new Dictionary<string, Settings>());
            return Report(path);
        };
        Written("one/coverage/lcov.info");
        Advance(5000);
        Assert.Single(_loaded);
        Assert.Empty(Keys);
        Assert.Empty(_log);
    }

    [Fact]
    public void A_report_that_is_read_while_its_folder_is_closed_and_opened_again_is_not_stored()
    {
        _load = path =>
        {
            _watcher.Watch([], new Dictionary<string, Settings>());
            Watch(Settings.Default, One, Two);
            return Report(path);
        };
        Written("one/coverage/lcov.info");
        Advance(5000);
        Assert.Single(_loaded);
        Assert.Empty(Keys);
    }

    [Fact]
    public void Reading_a_report_is_cancelled_when_everything_is_closed_and_at_the_end()
    {
        var seen = new List<CancellationToken>();
        _onLoad = seen.Add;
        Written("one/coverage/lcov.info");
        Advance(750);
        _watcher.Watch([], new Dictionary<string, Settings>());
        Watch(Settings.Default, One);
        Written("one/coverage/lcov.info");
        Advance(750);
        Assert.Equal([true, false], seen.Select(token => token.IsCancellationRequested));
        _watcher.Dispose();
        Assert.Equal([true, true], seen.Select(token => token.IsCancellationRequested));
    }

    [Fact]
    public void What_fails_while_everything_is_closed_is_not_told_nor_tried_again()
    {
        _load = _ =>
        {
            _watcher.Watch([], new Dictionary<string, Settings>());
            throw new ReportParseException("unexpected end");
        };
        Written("one/coverage/lcov.info");
        Advance(5000);
        Assert.Single(_loaded);
        Assert.Empty(_log);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void A_search_stops_when_everything_is_closed()
    {
        for (var i = 0; i < 3; i++)
        {
            _files.Write($"one/moved{i}/coverage/lcov.info", "", _clock.UtcNow);
            _events.Raise(FileEventKind.Created, _files.At($"one/moved{i}"));
        }
        CancellationToken search = default;
        _onFind = token =>
        {
            search = token;
            Assert.False(token.IsCancellationRequested);
            _watcher.Watch([], new Dictionary<string, Settings>());
        };
        Advance(5000);

        Assert.True(search.IsCancellationRequested);
        Assert.Equal(["/w/one/moved0"], _files.Searched);
        Assert.Empty(_loaded);

        // What is opened next is searched again.
        _onFind = token => Assert.False(token.IsCancellationRequested);
        Watch(Settings.Default, One);
        _events.Raise(FileEventKind.Created, _files.At("one/moved1"));
        Advance(5000);
        Assert.Single(_loaded);
    }

    [Fact]
    public void A_report_waits_without_a_timer_until_the_projects_are_known()
    {
        _projects = null;
        Written("one/web/coverage/lcov.info");
        Advance(60_000);
        Assert.Empty(_loaded);
        Assert.Equal(0, _clock.Waiting);

        Found(Web);
        Advance(750);
        Assert.Equal(["web"], Keys);
    }

    [Fact]
    public void A_report_that_comes_at_the_moment_the_projects_become_known_is_not_left_waiting()
    {
        _projects = null;
        _onAsked = () =>
        {
            _onAsked = () => { };
            Found(Web);
        };

        Written("one/web/coverage/lcov.info");
        Advance(750);

        Assert.Equal(["web"], Keys);
    }

    [Fact]
    public void Of_what_waits_for_the_projects_that_is_read_which_is_asked_for_when_they_are_known()
    {
        _projects = null;
        // Of one project, the first of these would be the one to read.
        Written("one/web/coverage/coverage-final.json");
        Written("one/web/coverage.xml");
        Written("two/coverage/coverage.xml");
        Watch(Settings.Default with { WatchGlobs = ["**/coverage.xml"] }, One);

        Found(Web);
        Advance(5000);

        Assert.Equal(["/w/one/web/coverage.xml"], Loaded);
    }

    [Fact]
    public void Of_what_a_project_wrote_during_the_first_search_the_last_report_counts_as_if_the_project_had_been_known()
    {
        static ParsedReport Covering(params int[] hits)
        {
            var file = new FileBuilder("/w/one/web/a.js");
            for (var i = 0; i < hits.Length; i++) file.AddLine(i + 1, hits[i]);
            return new ParsedReport([file.Build()], "", 0);
        }

        _load = path => path.Contains("lcov") ? Covering(1, 0, 0, 0) : Covering(1, 1, 1, 1);
        _projects = null;
        Written("one/web/coverage/coverage-final.json");
        Advance(3000);
        Written("one/web/coverage/lcov.info");
        Found(Web);
        Advance(5000);

        Assert.Equal(["web"], Keys);
        Assert.Equal(new CoverageCount(1, 4), _coverage.Snapshot().Projects[0].Summary.Statements);
    }

    [Fact]
    public void What_waited_is_handed_over_in_the_order_it_came_also_when_another_thread_brings_a_newer_report_meanwhile()
    {
        _projects = null;
        Written("one/web/b/coverage/lcov.info");
        Written("one/web/a/coverage/lcov.info");
        // Asked for the first of them. The other thread would wait forever for a lock that is held meanwhile.
        _onAsked = () =>
        {
            _onAsked = () => { };
            Elsewhere.Run(() => Written("one/web/c/coverage/lcov.info"));
        };

        Found(Web);
        Advance(750);

        Assert.Equal(["/w/one/web/c/coverage/lcov.info"], Loaded);
    }

    [Fact]
    public void A_failure_while_reports_are_handed_over_does_not_keep_the_next_ones_from_being_read()
    {
        _projects = null;
        Written("one/web/coverage/lcov.info");
        _onAsked = () =>
        {
            _onAsked = () => { };
            throw new InvalidOperationException("broken");
        };
        Assert.Throws<InvalidOperationException>(() => Found(Web));

        Written("one/web/coverage/lcov.info");
        Advance(750);

        Assert.Equal(["web"], Keys);
    }

    [Fact]
    public void A_project_that_is_found_while_the_coverage_of_its_report_is_stored_gets_it()
    {
        _coverage.Changed += (_, _) =>
        {
            if (_projects is []) Found(Web);
        };

        Written("one/web/coverage/lcov.info");
        Advance(750);

        Assert.Equal(["web"], Keys);
    }

    [Fact]
    public void Nothing_that_waits_for_the_projects_outlives_the_folders_or_the_watcher()
    {
        _projects = null;
        Written("one/web/coverage/lcov.info");
        Watch(Settings.Default);
        Watch(Settings.Default, One, Two);
        Found(Web);
        Advance(5000);

        _projects = null;
        Written("one/web/coverage/lcov.info");
        _watcher.Dispose();
        Found(Web);
        Advance(5000);

        Assert.Empty(_loaded);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public async Task Projects_that_are_found_while_reports_are_read_have_them_all_in_the_end()
    {
        _projects = null;
        var projects = Enumerable.Range(0, 40).Select(i => WatcherProject.Of($"p{i}", $"/w/one/p{i}", "node")).ToArray();
        var finding = Task.Run(() =>
        {
            for (var i = 0; i < 2000; i++) Found(projects.Take(i / 50).ToArray());
            Found(projects);
        });
        while (!finding.IsCompleted)
        {
            for (var i = 0; i < projects.Length; i++) _events.Raise(FileEventKind.Changed, $"/w/one/p{i}/coverage/lcov.info");
            Advance(750);
        }
        await finding;
        Advance(5000);

        Assert.Equal(projects.Select(project => project.Key).Order(), Keys.Order());
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void Nothing_is_read_and_nobody_listens_after_the_end()
    {
        _files.Write("one/moved/coverage/lcov.info", "", _clock.UtcNow);
        Written("one/coverage/lcov.info");
        _events.Raise(FileEventKind.Created, "/w/one/moved");
        _watcher.Dispose();
        Assert.Equal(0, _clock.Waiting);
        Assert.Equal(0, _events.Listeners);

        Watch(Settings.Default, One);
        Written("one/coverage/lcov.info");
        Advance(5000);
        Assert.Empty(_loaded);
        Assert.Empty(_asked);
        _watcher.Dispose();
    }

    [Fact]
    public void The_others_are_called_with_no_lock_held()
    {
        var called = new ConcurrentDictionary<string, bool>();
        ReportWatcher? watcher = null;
        // Another thread can use the watcher meanwhile: it would wait forever for a lock held around the call.
        T Free<T>(string call, T result)
        {
            if (watcher is null) return result;
            called[call] = true;
            Elsewhere.Run(() => watcher.Watch([One], new Dictionary<string, Settings> { [One.Path] = Settings.Default }));
            return result;
        }

        var events = new FakeFileEvents(PathRules.Posix, path => Free("KindOnDisk", _files.KindOf(path)));
        events.Watch([One], new Dictionary<string, IReadOnlyList<string>>());
        _onFind = _ => Free("Find", 0);
        _load = path => Free("Load", path.Contains("bad") ? throw new ReportParseException("bad") : Report(path));
        using (watcher = new ReportWatcher(Services() with
        {
            Events = events,
            Coverage = new HookedSink(() => Free("Replace", 0)),
            Move = (_, _) => Free("Move", 0),
            MakeReader = () => Free("MakeReader", new Reader(this)),
            Projects = () => Free("Projects", _projects),
            IsSuppressed = _ => Free("IsSuppressed", false),
            Log = _ => Free("Log", 0),
        }))
        {
            watcher.Watch([One], new Dictionary<string, Settings> { [One.Path] = Settings.Default });
            _files.Write("one/moved/coverage/lcov.info", "", _clock.UtcNow);
            events.Raise(FileEventKind.Created, _files.At("one/moved"));
            events.Raise(FileEventKind.Created, _files.At("one/bad/coverage/lcov.info"));
            events.Lose(One);
            Advance(5000);
            events.Raise(FileEventKind.Created, _files.At("one/moved"));
            Advance(5000);
            _projects = [WatcherProject.At("/w/one/moved")];
            watcher.ProjectsChanged();
        }
        Assert.Equal(["Find", "IsSuppressed", "KindOnDisk", "Load", "Log", "MakeReader", "Move", "Projects", "Replace"], called.Keys.Order());
    }

    [Fact]
    public async Task Events_searches_and_changes_of_the_settings_at_the_same_time_end_with_the_last_report_and_at_rest()
    {
        var other = Settings.Default with { WatchGlobs = ["**/lcov.info"], Exclude = [] };
        for (var i = 0; i < 20; i++) _files.Write($"one/moved{i}/coverage/lcov.info", "", _clock.UtcNow);
        var changing = Task.Run(() =>
        {
            for (var i = 0; i < 2000; i++)
            {
                var settings = new Dictionary<string, Settings> { [One.Path] = i % 2 == 0 ? other : Settings.Default, [Two.Path] = other };
                _watcher.Watch([One, Two], settings);
            }
        });
        var happening = Task.Run(() =>
        {
            for (var i = 0; i < 6000; i++)
            {
                _events.Raise(FileEventKind.Changed, $"/w/one/p{i % 13}/coverage/lcov.info");
                _events.Raise(FileEventKind.Created, $"/w/one/moved{i % 20}");
                if (i % 100 == 0) _events.Lose(Two);
            }
        });
        var both = Task.WhenAll(changing, happening);
        while (!both.IsCompleted) Advance(300);
        await both;

        Watch(Settings.Default, One, Two);
        _load = _ => Report("/w/one/last.js");
        Written("one/coverage/lcov.info");
        Advance(10_000);
        Assert.Equal(0, _clock.Waiting);
        Assert.NotNull(_coverage.Snapshot().Find("/w/one/last.js"));
        Assert.All(_log, line => Assert.StartsWith("Loaded", line));
    }

    private static Project Web { get; } = WatcherProject.Of("web", "/w/one/web", "node");

    /// <summary>One of the projects that share a directory, with its ecosystem for a key.</summary>
    private static Project Sharing(string ecosystem) => WatcherProject.Of(ecosystem, "/w/one", ecosystem);

    private static ParsedReport Report(string file)
    {
        var builder = new FileBuilder(file);
        builder.AddLine(1, 1);
        return new ParsedReport([builder.Build()], "", 0);
    }

    private ReportWatcherServices Services() => new()
    {
        Events = _events,
        Reports = new Loader(this),
        Coverage = _coverage,
        Move = _coverage.Move,
        MakeReader = () => new Reader(this),
        Projects = () =>
        {
            var known = _projects;
            _onAsked();
            return known;
        },
        IsSuppressed = _running.Contains,
        Log = _log.Enqueue,
        Clock = _clock,
    };

    private void Watch(Settings settings, params RootFolder[] folders) =>
        Watch(folders.ToDictionary(folder => folder.Path, _ => settings), folders);

    private void Watch(Dictionary<string, Settings> settings, params RootFolder[] folders)
    {
        _watcher.Watch(folders, settings);
        _events.Watch(folders, settings.ToDictionary(entry => entry.Key, entry => entry.Value.Exclude));
    }

    /// <summary>A search for projects ends with these.</summary>
    private void Found(params Project[] projects)
    {
        _projects = projects;
        _watcher.ProjectsChanged();
    }

    private void Written(string relative)
    {
        _files.Write(relative, "", _clock.UtcNow);
        _events.Raise(FileEventKind.Changed, _files.At(relative));
    }

    private void Advance(int milliseconds) => _clock.Advance(TimeSpan.FromMilliseconds(milliseconds));

    private sealed class Loader(ReportWatcherTests test) : IReportLoader
    {
        public ParsedReport Load(string reportPath, IReadOnlyList<string> roots, CancellationToken cancellationToken = default)
        {
            test._loaded.Add((reportPath, roots.ToArray()));
            test._onLoad(cancellationToken);
            return test._load(reportPath);
        }
    }
    private sealed class Reader(ReportWatcherTests test) : IFileReader
    {
        public PathRules Rules => test._files.Rules;

        public string? ReadText(string path) => test._files.ReadText(path);

        public PathKind KindOf(string path) => test._files.KindOf(path);

        public IReadOnlyList<string> Find(
            string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default)
        {
            var found = test._files.Find(directory, include, exclude, cancellationToken);
            test._onFind(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return found;
        }

        public DateTime? LastWriteTimeUtc(string path) => test._files.LastWriteTimeUtc(path);
    }
    private sealed class HookedSink(Action onReplace) : ICoverageSink
    {
        public void Replace(string key, IReadOnlyList<FileCoverage> files) => onReplace();

        public void Union(string key, IReadOnlyList<FileCoverage> files) => throw new NotSupportedException();
    }
}
