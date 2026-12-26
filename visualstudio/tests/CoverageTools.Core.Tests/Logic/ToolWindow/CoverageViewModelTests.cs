using System.Collections;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class CoverageViewModelTests
{
    private static readonly NamedFolder[] Folders = [new("w", "/w")];

    private readonly FakeCoverageToolsService _service = new() { Folders = Folders, Discovery = Found("a") };

    // What it says without coverage.

    [Fact]
    public void With_nothing_open_there_is_only_a_text() => Run(async factory =>
    {
        _service.Folders = [];
        _service.Discovery = DiscoveryStatus.None;
        using var window = await OpenAsync(factory);

        Assert.Equal("Coverage", window.Title);
        Assert.Null(window.Total);
        Assert.Empty(window.Rows);
        Assert.Empty(window.Notices);
        Assert.Equal("Open a solution or a folder to see its coverage.", window.Empty?.Text);
    });

    [Fact]
    public void The_text_follows_what_is_open_what_was_found_and_whether_something_runs() => Run(async factory =>
    {
        _service.Folders = [];
        _service.Discovery = DiscoveryStatus.None;
        using var window = await OpenAsync(factory);
        var told = Told(window);

        _service.Folders = Folders;
        _service.Discovery = new DiscoveryStatus(DiscoveryPhase.Searching, [], PathSet.Empty);
        await RaiseAsync(window, StateParts.Folders | StateParts.Discovery);
        Assert.Equal("Looking for test projects…", window.Empty?.Text);

        _service.Discovery = Found();
        await RaiseAsync(window, StateParts.Discovery);
        Assert.Equal("No test projects found in this workspace.", window.Empty?.Text);

        _service.Discovery = Found("a");
        await RaiseAsync(window, StateParts.Discovery);
        Assert.Equal(new EmptyState("There is no coverage to show yet.", EmptyAction.RunAll), window.Empty);

        _service.IsRunning = true;
        await RaiseAsync(window, StateParts.Running);
        Assert.Equal("Running coverage…", window.Empty?.Text);
        Assert.Equal(Enumerable.Repeat(nameof(window.Empty), 4), told);
    });

    [Fact]
    public void The_button_of_an_empty_list_runs_everything() => Run(async factory =>
    {
        using var window = await OpenAsync(factory);

        await window.RunEmptyActionAsync();

        Assert.Equal(["RunAll"], _service.Calls);
    });

    [Fact]
    public void The_button_of_a_filter_that_finds_nothing_clears_it() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 2));
        using var window = await OpenAsync(factory);
        window.Filter = "zzz";
        await window.UpToDate;
        Assert.Empty(window.Rows);
        Assert.Null(window.Total);
        Assert.Equal(EmptyState.NoMatch, window.Empty);

        await window.RunEmptyActionAsync();
        await window.UpToDate;

        Assert.Equal("", window.Filter);
        Assert.Equal(["a.cs"], Names(window));
        Assert.Null(window.Empty);
        Assert.Empty(_service.Calls);
    });

    // What it shows of the coverage.

    [Fact]
    public void Coverage_gives_a_title_a_total_and_the_rows() => Run(async factory =>
    {
        using var window = await OpenAsync(factory);
        var told = Told(window);

        Cover(Sample.File("/w/src/Calculator.cs", 5, 7, 1, 2), Sample.File("/w/tests/Test.cs", 1, 1));
        await RaiseAsync(window, StateParts.Coverage);

        Assert.Equal("Coverage - 75.00%", window.Title);
        Assert.Equal(new FileSummary(new CoverageCount(6, 8), new CoverageCount(1, 2), default), window.Total);
        Assert.Equal(["src", "> Calculator.cs", "tests", "> Test.cs"], Names(window));
        Assert.Null(window.Empty);
        Assert.Equal([nameof(window.Empty), nameof(window.Rows), nameof(window.Title), nameof(window.Total)], told.OrderBy(name => name));
        // The columns of the rows are as wide as the numbers of the total.
        Assert.True(told.IndexOf(nameof(window.Total)) < told.IndexOf(nameof(window.Rows)), $"What was told of, in order: {string.Join(", ", told)}.");
    });

    [Fact]
    public void A_window_opened_when_there_is_coverage_shows_it_and_never_says_that_there_is_none() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 2));

        using var window = new CoverageViewModel(_service, factory, PathRules.Posix);

        Assert.Equal("Coverage - 50.00%", window.Title);
        Assert.Null(window.Empty);
        await window.UpToDate;
        Assert.Null(window.Empty);
        Assert.Equal(["a.cs"], Names(window));
    });

    /// <summary>The tree takes a moment, and the run is over before it is there.</summary>
    [Fact]
    public void The_text_of_a_run_gives_way_to_the_coverage_with_nothing_in_between() => Run(async factory =>
    {
        _service.IsRunning = true;
        using var window = await OpenAsync(factory);
        var texts = new List<string?>();
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(window.Empty)) texts.Add(window.Empty?.Text);
        };

        Cover(Sample.File("/w/a.cs", 1, 2));
        _service.Raise(StateParts.Coverage);
        _service.IsRunning = false;
        _service.Raise(StateParts.Running);
        await window.UpToDate;

        Assert.Equal([null], texts);
    });

    [Fact]
    public void When_the_coverage_is_cleared_the_window_is_as_before_the_first_run() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 2));
        using var window = await OpenAsync(factory);

        _service.Coverage = CoverageSnapshot.Empty;
        await RaiseAsync(window, StateParts.Coverage);

        Assert.Equal("Coverage", window.Title);
        Assert.Null(window.Total);
        Assert.Empty(window.Rows);
        Assert.Equal("There is no coverage to show yet.", window.Empty?.Text);
    });

    [Fact]
    public void Another_folder_gives_another_tree_of_the_same_files() => Run(async factory =>
    {
        Cover(Sample.File("/w/src/a.cs", 1, 2), Sample.File("/w/src/b.cs", 1, 2));
        using var window = await OpenAsync(factory);
        Assert.Equal(["src", "> a.cs", "> b.cs"], Names(window));

        _service.Folders = [new("src", "/w/src")];
        await RaiseAsync(window, StateParts.Folders);

        Assert.Equal(["a.cs", "b.cs"], Names(window));
    });

    // The filter and the order.

    [Fact]
    public void The_filter_leaves_the_files_it_finds_with_their_total_and_the_title_as_it_was() => Run(async factory =>
    {
        Cover(Sample.File("/w/src/Api/User.cs", 1, 4), Sample.File("/w/src/Web/Page.cs", 4, 4));
        using var window = await OpenAsync(factory);
        var told = Told(window);

        window.Filter = "user";
        await window.UpToDate;

        Assert.Equal("user", window.Filter);
        Assert.Equal(["src/Api", "> User.cs"], Names(window));
        Assert.Equal(new CoverageCount(1, 4), window.Total?.Statements);
        Assert.Equal("Coverage - 62.50%", window.Title);
        Assert.Contains(nameof(window.Filter), told);
        Assert.DoesNotContain(nameof(window.Title), told);

        window.Filter = "";
        await window.UpToDate;
        Assert.Equal(["src", "> Api", "> > User.cs", "> Web", "> > Page.cs"], Names(window));
    });

    [Fact]
    public void The_same_filter_again_asks_for_nothing() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 4), Sample.File("/w/b.cs", 1, 4));
        using var window = await OpenAsync(factory);
        window.Filter = "a";
        await window.UpToDate;
        var rows = window.Rows;
        var told = Told(window);

        window.Filter = "a";
        await window.UpToDate;
        Assert.Empty(told);

        // Only spaces more: the text is another one, what it finds is not.
        window.Filter = " a ";
        await window.UpToDate;
        Assert.Same(rows, window.Rows);
        Assert.Equal([nameof(window.Filter)], told);
    });

    [Fact]
    public void Sorts_by_percentage_the_lowest_first_and_again_the_other_way_around() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 3, 4), Sample.File("/w/b.cs", 1, 4), Sample.File("/w/c.cs", 2, 4));
        using var window = await OpenAsync(factory);
        Assert.Equal((TreeOrder.Name, false), (window.Order, window.IsDescending));

        await SortAsync(TreeOrder.Percent);
        Assert.Equal((TreeOrder.Percent, false), (window.Order, window.IsDescending));
        Assert.Equal(["b.cs", "c.cs", "a.cs"], Names(window));

        await SortAsync(TreeOrder.Percent);
        Assert.Equal((TreeOrder.Percent, true), (window.Order, window.IsDescending));
        Assert.Equal(["a.cs", "c.cs", "b.cs"], Names(window));

        await SortAsync(TreeOrder.Name);
        Assert.Equal((TreeOrder.Name, false), (window.Order, window.IsDescending));
        Assert.Equal(["a.cs", "b.cs", "c.cs"], Names(window));

        await SortAsync(TreeOrder.Name);
        Assert.Equal(["c.cs", "b.cs", "a.cs"], Names(window));

        async Task SortAsync(TreeOrder order)
        {
            var told = Told(window);
            window.SortBy(order);
            await window.UpToDate;
            Assert.Contains(nameof(window.Order), told);
        }
    });

    /// <summary>The percentage in the column is that of lines, whatever the branches are like.</summary>
    [Fact]
    public void Sorts_by_the_percentage_that_is_shown() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 3, 4, 0, 40), Sample.File("/w/b.cs", 2, 4, 40, 40));
        using var window = await OpenAsync(factory);

        window.SortBy(TreeOrder.Percent);
        await window.UpToDate;

        Assert.Equal(["b.cs", "a.cs"], Names(window));
    });

    [Fact]
    public void The_order_and_the_filter_stay_when_other_coverage_comes() => Run(async factory =>
    {
        Cover(Sample.File("/w/a1.cs", 3, 4), Sample.File("/w/a2.cs", 1, 4), Sample.File("/w/b.cs", 0, 4));
        using var window = await OpenAsync(factory);
        window.Filter = "a";
        window.SortBy(TreeOrder.Percent);
        await window.UpToDate;
        Assert.Equal(["a2.cs", "a1.cs"], Names(window));

        Cover(Sample.File("/w/a1.cs", 0, 4), Sample.File("/w/a2.cs", 1, 4), Sample.File("/w/a3.cs", 4, 4), Sample.File("/w/b.cs", 0, 4));
        await RaiseAsync(window, StateParts.Coverage);

        Assert.Equal(["a1.cs", "a2.cs", "a3.cs"], Names(window));
    });

    // Folders.

    [Fact]
    public void A_closed_folder_stays_closed_from_one_coverage_to_the_next() => Run(async factory =>
    {
        Cover(Sample.File("/w/src/a.cs", 1, 2), Sample.File("/w/src/b.cs", 1, 2), Sample.File("/w/tests/t.cs", 1, 1));
        using var window = await OpenAsync(factory);

        window.Toggle(Row(window, "src").Node);
        Assert.Equal(["src", "tests", "> t.cs"], Names(window));

        Cover(Sample.File("/w/src/a.cs", 2, 2), Sample.File("/w/src/c.cs", 1, 2), Sample.File("/w/lib/l.cs", 1, 1));
        await RaiseAsync(window, StateParts.Coverage);
        Assert.Equal(["lib", "> l.cs", "src"], Names(window));

        _service.Coverage = CoverageSnapshot.Empty;
        await RaiseAsync(window, StateParts.Coverage);
        Cover(Sample.File("/w/src/a.cs", 1, 2), Sample.File("/w/x.cs", 1, 2));
        await RaiseAsync(window, StateParts.Coverage);
        Assert.Equal(["src", "x.cs"], Names(window));

        window.Toggle(Row(window, "src").Node);
        Assert.Equal(["src", "> a.cs", "x.cs"], Names(window));
    });

    [Fact]
    public void What_a_filter_finds_is_in_sight_and_afterwards_the_folders_are_as_they_were() => Run(async factory =>
    {
        Cover(Sample.File("/w/src/a.cs", 1, 2), Sample.File("/w/src/b.cs", 1, 2), Sample.File("/w/tests/a.cs", 1, 1));
        using var window = await OpenAsync(factory);
        window.Toggle(Row(window, "src").Node);

        await FilterAsync("a.cs");
        Assert.Equal(["src", "> a.cs", "tests", "> a.cs"], Names(window));

        // One that is closed among the results stays so while they do.
        window.Toggle(Row(window, "tests").Node);
        Assert.Equal(["src", "> a.cs", "tests"], Names(window));
        Cover(Sample.File("/w/src/a.cs", 2, 2), Sample.File("/w/src/b.cs", 1, 2), Sample.File("/w/tests/a.cs", 1, 1));
        await RaiseAsync(window, StateParts.Coverage);
        Assert.Equal(["src", "> a.cs", "tests"], Names(window));
        // With more space around its words it is the same filter.
        await FilterAsync(" a.cs ");
        Assert.Equal(["src", "> a.cs", "tests"], Names(window));

        await FilterAsync("a");
        Assert.Equal(["src", "> a.cs", "tests", "> a.cs"], Names(window));
        await FilterAsync("a.cs");
        Assert.Equal(["src", "> a.cs", "tests", "> a.cs"], Names(window));

        await FilterAsync("");
        Assert.Equal(["src", "tests", "> a.cs"], Names(window));

        async Task FilterAsync(string text)
        {
            window.Filter = text;
            await window.UpToDate;
        }
    });

    [Fact]
    public void A_folder_that_is_closed_while_a_tree_is_being_built_is_closed_in_it() => Run(async factory =>
    {
        Cover(Sample.File("/w/src/a.cs", 1, 2), Sample.File("/w/x.cs", 1, 2));
        using var window = await OpenAsync(factory);

        Cover(Sample.File("/w/src/a.cs", 2, 2), Sample.File("/w/x.cs", 1, 2));
        _service.Raise(StateParts.Coverage);
        window.Toggle(Row(window, "src").Node);
        Assert.Equal(["src", "x.cs"], Names(window));
        await window.UpToDate;

        Assert.Equal(["src", "x.cs"], Names(window));
        Assert.Equal(new CoverageCount(2, 2), Row(window, "src").Node.Summary.Statements);
    });

    [Fact]
    public void A_file_is_no_folder_to_open() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 2));
        using var window = await OpenAsync(factory);
        var told = Told(window);

        window.Toggle(window.Rows[0].Node);

        Assert.Empty(told);
    });

    // Updates.

    [Fact]
    public void Trees_are_built_on_the_pool_and_shown_on_the_main_thread() => Run(async factory =>
    {
        var main = Environment.CurrentManagedThreadId;
        var files = new SpyList<CoveredFile>([Sample.File("/w/a.cs", 1, 2), Sample.File("/w/b.cs", 1, 2)]);
        using var window = await OpenAsync(factory);
        var tellers = new HashSet<int>();
        window.PropertyChanged += (_, _) => tellers.Add(Environment.CurrentManagedThreadId);
        _service.Coverage = new CoverageSnapshot(1, files, [], PathRules.Posix);
        files.Readers.Clear();

        await RaiseAsync(window, StateParts.Coverage);

        Assert.Equal(["a.cs", "b.cs"], Names(window));
        Assert.NotEmpty(files.Readers);
        Assert.DoesNotContain(main, files.Readers.Keys);
        Assert.Equal([main], tellers);
    });

    [Fact]
    public void Another_filter_or_order_does_not_go_through_the_files_again() => Run(async factory =>
    {
        var files = new SpyList<CoveredFile>([Sample.File("/w/a.cs", 1, 2), Sample.File("/w/b.cs", 1, 2)]);
        _service.Coverage = new CoverageSnapshot(1, files, [], PathRules.Posix);
        using var window = await OpenAsync(factory);
        files.Readers.Clear();

        window.Filter = "a.cs";
        await window.UpToDate;
        Assert.Equal(["a.cs"], Names(window));
        window.SortBy(TreeOrder.Percent);
        await window.UpToDate;

        Assert.Empty(files.Readers);
    });

    [Fact]
    public void Of_several_trees_asked_for_only_the_last_is_shown() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 2), Sample.File("/w/ab.cs", 1, 2), Sample.File("/w/abc.cs", 1, 2));
        using var window = await OpenAsync(factory);
        var seen = new List<string>();
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(window.Rows)) seen.Add(string.Join(" ", Names(window)));
        };

        window.Filter = "a";
        var upToDate = window.UpToDate;
        foreach (var text in new[] { "ab", "abc" }) window.Filter = text;
        // Trees do not pile up: the one that is being built is followed by that of the last filter.
        Assert.Same(upToDate, window.UpToDate);
        await upToDate;

        Assert.Equal(["abc.cs"], seen);
    });

    [Fact]
    public void What_is_asked_for_while_a_tree_is_on_its_way_to_the_screen_replaces_it() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 2));
        using var window = await OpenAsync(factory);
        var seen = new List<string>();
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(window.Rows)) seen.Add(string.Join(" ", Names(window)));
        };

        var files = new SpyList<CoveredFile>([Sample.File("/w/b.cs", 1, 2)]);
        _service.Coverage = new CoverageSnapshot(2, files, [], PathRules.Posix);
        files.Readers.Clear();
        _service.Raise(StateParts.Coverage);
        // The tree is under way, or done and waiting for this thread.
        Assert.True(SpinWait.SpinUntil(() => !files.Readers.IsEmpty, TimeSpan.FromSeconds(20)), "Nobody read the files.");
        Cover(Sample.File("/w/c.cs", 1, 2));
        _service.Raise(StateParts.Coverage);
        await window.UpToDate;

        Assert.Equal(["c.cs"], seen);
    });

    /// <summary>Otherwise the filter box goes away while the window has neither rows nor a text, and the user is no longer in it.</summary>
    [Fact]
    public void Whoever_is_told_of_a_change_finds_the_rows_the_total_and_the_text_in_step() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 2));
        using var window = await OpenAsync(factory);
        var told = new List<string>();
        window.PropertyChanged += (_, e) =>
        {
            told.Add(e.PropertyName!);
            Assert.True(
                window.Rows.Count > 0 == window.Total is not null && window.Rows.Count > 0 == window.Empty is null,
                $"When told of {e.PropertyName} there are {window.Rows.Count} rows, the total is {window.Total} and the text is {window.Empty}.");
        };

        window.Filter = "zzz";
        await window.UpToDate;
        window.Filter = "";
        await window.UpToDate;
        Cover();
        await RaiseAsync(window, StateParts.Coverage);

        Assert.Empty(window.Notices);
        Assert.Equal((3, 3, 3), (told.Count(IsRows), told.Count(IsTotal), told.Count(IsEmpty)));

        static bool IsRows(string name) => name == nameof(CoverageViewModel.Rows);
        static bool IsTotal(string name) => name == nameof(CoverageViewModel.Total);
        static bool IsEmpty(string name) => name == nameof(CoverageViewModel.Empty);
    });

    [Fact]
    public void An_update_that_changes_nothing_leaves_the_rows_alone() => Run(async factory =>
    {
        var files = new[] { Sample.File("/w/src/a.cs", 1, 2), Sample.File("/w/src/b.cs", 1, 2) };
        Cover(files);
        using var window = await OpenAsync(factory);
        var rows = window.Rows;
        var told = Told(window);

        Cover(files);
        await RaiseAsync(window, StateParts.Coverage | StateParts.Folders | StateParts.Discovery | StateParts.Running | StateParts.Notices);

        Assert.Same(rows, window.Rows);
        Assert.Empty(told);
    });

    [Fact]
    public void A_folder_that_changed_only_inside_and_is_closed_leaves_the_rows_alone_and_opens_on_what_is_new() => Run(async factory =>
    {
        Cover(Sample.File("/w/src/a.cs", 1, 2), Sample.File("/w/src/b.cs", 2, 3), Sample.File("/w/x.cs", 1, 1));
        using var window = await OpenAsync(factory);
        window.Toggle(Row(window, "src").Node);
        var rows = window.Rows;

        Cover(Sample.File("/w/src/a.cs", 2, 2), Sample.File("/w/src/b.cs", 1, 3), Sample.File("/w/x.cs", 1, 1));
        // The file that did not change is the same object, as those of the store are.
        _service.Coverage = new CoverageSnapshot(9, [.. _service.Coverage.Files.Take(2), rows[1].Node.File!], [], PathRules.Posix);
        await RaiseAsync(window, StateParts.Coverage);
        Assert.Same(rows, window.Rows);

        window.Toggle(Row(window, "src").Node);
        Assert.Equal(new CoverageCount(2, 2), Row(window, "a.cs").Node.Summary.Statements);
    });

    [Fact]
    public void A_closed_folder_says_what_is_new_in_it() => Run(async factory =>
    {
        var other = Sample.File("/w/x.cs", 1, 1);
        Cover(Sample.File("/w/src/a.cs", 1, 2), other);
        using var window = await OpenAsync(factory);
        window.Toggle(Row(window, "src").Node);

        Cover(Sample.File("/w/src/a.cs", 2, 2), other);
        await RaiseAsync(window, StateParts.Coverage);
        Assert.Equal(new CoverageCount(2, 2), Row(window, "src").Node.Summary.Statements);

        // A file with nothing to cover changes only how many there are.
        Cover(Sample.File("/w/src/a.cs", 2, 2), Sample.File("/w/src/b.cs", 0, 0), other);
        await RaiseAsync(window, StateParts.Coverage);
        Assert.Equal(2, Row(window, "src").Node.FileCount);
    });

    [Fact]
    public void A_folder_of_the_workspace_that_gets_another_name_is_called_by_it() => Run(async factory =>
    {
        _service.Folders = [new("w", "/w"), new("v", "/v")];
        Cover(Sample.File("/v/b.cs", 1, 2), Sample.File("/w/a.cs", 1, 2));
        using var window = await OpenAsync(factory);
        Assert.Equal(["v", "> b.cs", "w", "> a.cs"], Names(window).OrderBy(name => name.TrimStart('>', ' ') is "v" or "b.cs" ? 0 : 1));

        _service.Folders = [new("w", "/w"), new("other", "/v")];
        await RaiseAsync(window, StateParts.Folders);

        Assert.Contains("other", Names(window));
        Assert.DoesNotContain("v", Names(window));
    });

    /// <summary>Its totals are the same ones, and it opens at another line.</summary>
    [Fact]
    public void A_file_with_other_lines_covered_takes_the_place_of_the_one_before() => Run(async factory =>
    {
        Cover(Lines("/w/a.cs", 1, 0));
        using var window = await OpenAsync(factory);

        Cover(Lines("/w/a.cs", 0, 1));
        await RaiseAsync(window, StateParts.Coverage);
        await window.ActivateAsync(window.Rows[0].Node);

        Assert.Equal(["OpenFile /w/a.cs 1"], _service.Calls);
    });

    // What it does.

    [Fact]
    public void A_file_opens_at_its_first_line_that_is_not_covered() => Run(async factory =>
    {
        Cover(Lines("/w/a.cs", 1, 1, 0, 1, 0), Lines("/w/b.cs", 1, 1));
        using var window = await OpenAsync(factory);

        await window.ActivateAsync(Row(window, "a.cs").Node);
        await window.ActivateAsync(Row(window, "b.cs").Node);

        Assert.Equal(["OpenFile /w/a.cs 3", "OpenFile /w/b.cs"], _service.Calls);
    });

    /// <summary>What several projects cover of a file is added up each time.</summary>
    [Fact]
    public void The_line_a_file_opens_at_is_looked_for_on_the_pool() => Run(async factory =>
    {
        var main = Environment.CurrentManagedThreadId;
        var parts = new SpyList<FileCoverage>(Lines("/w/a.cs", 1, 0).Parts);
        Cover(new CoveredFile(parts, PathRules.Posix));
        using var window = await OpenAsync(factory);
        parts.Readers.Clear();

        await window.ActivateAsync(window.Rows[0].Node);

        Assert.Equal(["OpenFile /w/a.cs 2"], _service.Calls);
        Assert.NotEmpty(parts.Readers);
        Assert.DoesNotContain(main, parts.Readers.Keys);
    });

    [Fact]
    public void A_folder_opens_and_closes() => Run(async factory =>
    {
        Cover(Sample.File("/w/src/a.cs", 1, 2), Sample.File("/w/x.cs", 1, 2));
        using var window = await OpenAsync(factory);

        await window.ActivateAsync(Row(window, "src").Node);
        Assert.Equal(["src", "x.cs"], Names(window));
        await window.ActivateAsync(Row(window, "src").Node);
        Assert.Equal(["src", "> a.cs", "x.cs"], Names(window));
        Assert.Empty(_service.Calls);
    });

    [Fact]
    public void Notices_are_those_of_the_service_and_its_to_dismiss() => Run(async factory =>
    {
        var failed = new Notice(NoticeSeverity.Error, "Coverage failed for 1 project(s): a.", ShowOutput: true);
        var hint = new Notice(NoticeSeverity.Information, "No tests to run here.");
        _service.Notices = [failed];
        using var window = await OpenAsync(factory);
        Assert.Equal([failed], window.Notices);

        var told = Told(window);
        _service.Notices = [failed with { }];
        await RaiseAsync(window, StateParts.Notices);
        Assert.Empty(told);

        _service.Notices = [failed, hint];
        await RaiseAsync(window, StateParts.Notices);
        Assert.Equal([failed, hint], window.Notices);
        Assert.Equal([nameof(window.Notices)], told);

        window.Dismiss(hint);
        await window.ShowOutputAsync();
        Assert.Equal(["Dismiss No tests to run here.", "ShowOutput"], _service.Calls);
    });

    // When something goes wrong, and at the end.

    [Fact]
    public void A_tree_that_cannot_be_built_is_told_and_leaves_the_rows_and_the_next_one_comes() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 2));
        using var window = await OpenAsync(factory);
        var files = new SpyList<CoveredFile>([Sample.File("/w/b.cs", 1, 2)]);
        _service.Coverage = new CoverageSnapshot(2, files, [], PathRules.Posix);
        files.Failure = new InvalidOperationException("no such thing");

        await RaiseAsync(window, StateParts.Coverage);
        Assert.Equal(["a.cs"], Names(window));
        var notice = Assert.Single(window.Notices);
        Assert.Equal(new Notice(NoticeSeverity.Error, "The coverage could not be shown: no such thing", ShowOutput: true), notice);
        Assert.StartsWith("Log The coverage could not be shown: System.InvalidOperationException: no such thing", Assert.Single(_service.Calls));

        // It is the window's own, so the service is not asked to dismiss it.
        window.Dismiss(notice);
        Assert.Empty(window.Notices);
        Assert.Single(_service.Calls);

        await RaiseAsync(window, StateParts.Coverage);
        Assert.Single(window.Notices);
        Cover(Sample.File("/w/c.cs", 1, 2));
        await RaiseAsync(window, StateParts.Coverage);
        Assert.Equal(["c.cs"], Names(window));
        Assert.Empty(window.Notices);
    });

    [Fact]
    public void What_was_asked_for_while_a_tree_failed_is_shown_all_the_same() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 2));
        using var window = await OpenAsync(factory);
        var files = new SpyList<CoveredFile>([Sample.File("/w/b.cs", 1, 2)]);
        _service.Coverage = new CoverageSnapshot(2, files, [], PathRules.Posix);
        files.Failure = new InvalidOperationException("no such thing");

        _service.Raise(StateParts.Coverage);
        Cover(Sample.File("/w/c.cs", 1, 2));
        _service.Raise(StateParts.Coverage);
        await window.UpToDate;

        Assert.Equal(["c.cs"], Names(window));
        Assert.Empty(window.Notices);
    });

    [Fact]
    public void A_file_that_cannot_be_opened_is_told() => Run(async factory =>
    {
        var parts = new SpyList<FileCoverage>(Sample.File("/w/a.cs", 1, 2).Parts);
        Cover(new CoveredFile(parts, PathRules.Posix));
        using var window = await OpenAsync(factory);
        parts.Failure = new InvalidOperationException("no such thing");

        await window.ActivateAsync(window.Rows[0].Node);

        Assert.Equal("/w/a.cs could not be opened: no such thing", Assert.Single(window.Notices).Text);
        Assert.StartsWith("Log /w/a.cs could not be opened: System.InvalidOperationException", Assert.Single(_service.Calls));
    });

    [Fact]
    public void What_a_key_or_a_click_asks_for_may_fail_and_is_told() => Run(async factory =>
    {
        using var window = await OpenAsync(factory);
        var done = false;

        window.Try(() => done = true);
        Assert.True(done);
        Assert.Empty(window.Notices);

        window.Try(() => throw new InvalidOperationException("no such thing"));
        Assert.Equal("Something went wrong in the coverage window: no such thing", Assert.Single(window.Notices).Text);
        Assert.StartsWith("Log Something went wrong in the coverage window: System.InvalidOperationException", Assert.Single(_service.Calls));
    });

    [Fact]
    public void Once_closed_the_window_hears_nothing_and_shows_nothing_more() => Run(async factory =>
    {
        Cover(Sample.File("/w/a.cs", 1, 2));
        var window = await OpenAsync(factory);
        var told = Told(window);

        Cover(Sample.File("/w/b.cs", 1, 2));
        _service.Raise(StateParts.Coverage);
        window.Dispose();
        await window.UpToDate;
        Cover(Sample.File("/w/c.cs", 1, 2));
        await RaiseAsync(window, StateParts.Coverage | StateParts.Notices);
        window.Filter = "a";
        window.SortBy(TreeOrder.Percent);
        window.Dispose();

        Assert.DoesNotContain(nameof(window.Rows), told);
        Assert.Equal(["a.cs"], Names(window));
    });

    /// <summary>The service lives as long as Visual Studio does, and the window does not.</summary>
    [Fact]
    public void Once_closed_the_window_is_let_go_by_the_service() => Run(factory =>
    {
        var window = OpenAndClose();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(window.IsAlive, "The service still holds it.");
        return Task.CompletedTask;

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference OpenAndClose()
        {
            var opened = new CoverageViewModel(_service, factory, PathRules.Posix);
            opened.Dispose();
            return new WeakReference(opened);
        }
    });

    private static void Run(Func<JoinableTaskFactory, Task> test) => MainThread.Run(test);

    private static DiscoveryStatus Found(params string[] names) => new(
        DiscoveryPhase.Ready,
        names.Select(name => new Project { Key = $"project:/w/{name}", Adapter = AdapterId.Jest, Directory = $"/w/{name}", Name = name }).ToArray(),
        PathSet.Empty);

    /// <summary>A file with these counts, one line each.</summary>
    private static CoveredFile Lines(string path, params int[] counts)
    {
        var builder = new FileBuilder(path);
        for (var i = 0; i < counts.Length; i++) builder.AddLine(i + 1, counts[i]);
        return new CoveredFile([builder.Build()], PathRules.Posix);
    }

    private static CoverageRow Row(CoverageViewModel window, string name) => window.Rows.Single(row => row.Node.Name == name);

    /// <summary>The rows as they look: what is inside a folder behind a "> ".</summary>
    private static IEnumerable<string> Names(CoverageViewModel window) =>
        window.Rows.Select(row => string.Concat(Enumerable.Repeat("> ", row.Depth)) + row.Node.Name);

    private static List<string?> Told(CoverageViewModel window)
    {
        var told = new List<string?>();
        window.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        return told;
    }

    private void Cover(params CoveredFile[] files) => _service.Coverage = new CoverageSnapshot(
        _service.Coverage.Version + 1, files.OrderBy(file => file.Path, StringComparer.Ordinal).ToArray(), [], PathRules.Posix);

    private async Task<CoverageViewModel> OpenAsync(JoinableTaskFactory factory)
    {
        var window = new CoverageViewModel(_service, factory, PathRules.Posix);
        await window.UpToDate;
        return window;
    }

    private async Task RaiseAsync(CoverageViewModel window, StateParts parts)
    {
        _service.Raise(parts);
        await window.UpToDate;
    }

    /// <summary>A list that knows which threads go through it, and that can fail there.</summary>
    private sealed class SpyList<T>(IReadOnlyList<T> items) : IReadOnlyList<T>
    {
        public ConcurrentDictionary<int, bool> Readers { get; } = new();

        public Exception? Failure { get; set; }

        public int Count => items.Count;

        public T this[int index] => Read()[index];

        public IEnumerator<T> GetEnumerator() => Read().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private IReadOnlyList<T> Read()
        {
            if (Failure is not null) throw Failure;
            Readers[Environment.CurrentManagedThreadId] = true;
            return items;
        }
    }
}
