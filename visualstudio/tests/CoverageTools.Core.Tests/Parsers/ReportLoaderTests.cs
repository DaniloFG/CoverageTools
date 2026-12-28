using System.Collections;
using System.Text;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Runner;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Parsers;

public sealed class ReportLoaderTests : IDisposable
{
    private const string Tracefile = "TN:\nSF:src/a.js\nDA:1,3\nDA:2,0\nend_of_record\n";

    private readonly TemporaryFolder _folder = new();
    private readonly string _source;

    public ReportLoaderTests() => _source = _folder.Write("src/a.js", "a();\nb();\n");

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void A_report_is_read_from_the_disk_and_its_files_are_found_under_the_roots()
    {
        var report = Load("coverage/lcov.info", Tracefile);
        var file = Assert.Single(report.Files);
        Assert.Equal(_source, file.Path);
        Assert.Equal([(1, 3), (2, 0)], ParserCases.Lines(file));
        Assert.Equal(0, report.Dropped);
    }

    [Fact]
    public void A_directory_with_the_name_of_a_file_is_not_that_file()
    {
        Directory.CreateDirectory(_folder.At("src/b.js"));
        var report = Load("coverage/lcov.info", Tracefile + "SF:src/b.js\nDA:1,1\nend_of_record\n");
        Assert.Equal((2, 1), (report.Files.Count, report.Dropped));
    }

    /// <summary>There is so much of it that some characters are cut in two by the ends of what is read at a time.</summary>
    [Theory]
    [InlineData("utf-8", false)]
    [InlineData("utf-8", true)]
    [InlineData("utf-16", true)]
    [InlineData("utf-16BE", true)]
    public void Names_in_any_script_are_read_in_each_encoding(string name, bool withMark)
    {
        var text = "SF:src/a.js\n" + string.Concat(Enumerable.Range(1, 20_000).Select(i => $"FN:{i},é日本語😀{i}\n")) + "end_of_record\n";
        var encoding = Encoding.GetEncoding(name);
        var path = _folder.Write("lcov.info", [.. withMark ? encoding.GetPreamble() : [], .. encoding.GetBytes(text)]);

        var file = Assert.Single(new ReportLoader().Load(path, [_folder.Path]).Files);

        Assert.Equal(20_000, file.Declarations.Count);
        Assert.All(file.Declarations, function => Assert.Equal($"é日本語😀{function.StartLine}", function.Name));
    }

    [Theory]
    [InlineData("coverage/coverage-final.json", "")]
    [InlineData("coverage/coverage-final.json", "{\"src/a.js\":{\"statementMap\":")]
    [InlineData("coverage.xml", "  \n")]
    [InlineData("coverage.xml", "<?xml version=\"1.0\"?><cover")]
    [InlineData("coverage.xml", "<coverage><packages>")]
    [InlineData("coverage/lcov.info", "")]
    [InlineData("coverage/lcov.info", " \n\n")]
    [InlineData("coverage/lcov.info", "TN:\nSF:src/a.js\nDA:1,3\n")]
    [InlineData("coverage/lcov.info", Tracefile + "SF:src/a.js\nDA:1,1\n")]
    [InlineData(".coverage", "SQLite format 3\0")]
    public void One_that_is_empty_or_cut_short_is_worth_another_try(string file, string text) =>
        Assert.Throws<ReportParseException>(() => Load(file, text));

    /// <summary>Tools delete a report and write it again.</summary>
    [Theory]
    [InlineData("src/lcov.info")]
    [InlineData("nowhere/at/all/lcov.info")]
    public void So_is_one_that_is_gone(string file)
    {
        var path = _folder.At(file);
        var error = Assert.Throws<ReportParseException>(() => new ReportLoader().Load(path, [_folder.Path]));
        Assert.Equal($"The report disappeared before it was read: {path}", error.Message);
    }

    [Theory]
    [InlineData("coverage.xml", "<?xml version=\"1.0\"?>\n<!-- c -->\n<project/>")]
    [InlineData("coverage.xml", "not xml at all")]
    [InlineData("coverage/coverage-summary.json", "{\"total\":{\"lines\":{\"pct\":50}}}")]
    [InlineData("coverage/x.json", "{\"src/a.js\":{\"path\":\"src/a.js\"}}")]
    [InlineData("coverage.lcov", "hello world\n")]
    [InlineData("notes.txt", "x")]
    public void What_is_something_else_is_no_report(string file, string text) =>
        Assert.Throws<NotCoverageReportException>(() => Load(file, text));

    [Theory]
    [InlineData("coverage/lcov.info", "TN:\n")]
    [InlineData("coverage.lcov", "TN:test")]
    public void A_tracefile_without_records_is_a_report_without_files(string file, string text)
    {
        var report = Load(file, text);
        Assert.Empty(report.Files);
        Assert.Equal(("", 0), (report.Signature, report.Dropped));
    }

    [Fact]
    public void Other_failures_of_the_disk_come_as_they_are()
    {
        Directory.CreateDirectory(_folder.At("directory.json"));
        Assert.Throws<UnauthorizedAccessException>(() => new ReportLoader().Load(_folder.At("directory.json"), [_folder.Path]));

        var held = _folder.Write("lcov.info", Tracefile);
        using var writer = new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Throws<IOException>(() => new ReportLoader().Load(held, [_folder.Path]));
    }

    [Fact]
    public void The_tool_that_writes_a_report_and_its_reader_do_not_stand_in_the_way_of_each_other()
    {
        var path = _folder.Write("lcov.info", Tracefile);
        using (new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read)) Assert.Single(new ReportLoader().Load(path, [_folder.Path]).Files);

        var report = new ReportLoader().Load(path, new Roots(_folder.Path, () =>
        {
            File.WriteAllText(path, Tracefile);
            File.Delete(path);
        }));
        Assert.Single(report.Files);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Reading_stops_when_it_is_cancelled()
    {
        var path = _folder.Write("lcov.info", Tracefile);
        using var cancellation = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(
            () => new ReportLoader().Load(path, new Roots(_folder.Path, cancellation.Cancel), cancellation.Token));

        Assert.ThrowsAny<OperationCanceledException>(() => new ReportLoader().Load(_folder.At("gone.info"), [_folder.Path], cancellation.Token));
    }

    [Fact]
    public void One_loader_serves_many_threads()
    {
        var loader = new ReportLoader();
        var paths = Enumerable.Range(1, 64).Select(i => _folder.Write($"{i}/lcov.info", $"SF:src/a.js\nDA:1,{i}\nend_of_record\n")).ToArray();
        var counts = new uint[paths.Length];

        Parallel.For(0, paths.Length, i => counts[i] = Assert.Single(Assert.Single(loader.Load(paths[i], [_folder.Path]).Files).Statements).Count);

        Assert.Equal(Enumerable.Range(1, 64).Select(i => (uint)i), counts);
    }

    /// <summary>To ask a server for a file is to tell it who is asking, and a report can name any server.</summary>
    [Theory]
    [InlineData(@"C:\w\src\a.cs", true)]
    [InlineData(@"E:\elsewhere\a.cs", true)]
    [InlineData(@"\\nas\dev\w\src\a.cs", true)]
    [InlineData(@"\\NAS\other\a.cs", true)]
    [InlineData(@"\\wsl.localhost\Ubuntu\w\a.cs", true)]
    [InlineData(@"\\nas2\dev\w\src\a.cs", false)]
    [InlineData(@"\\elsewhere\dev\w\src\a.cs", false)]
    [InlineData(@"\\?\UNC\elsewhere\dev\a.cs", false)]
    [InlineData(@"\\.\UNC\elsewhere\dev\a.cs", false)]
    [InlineData(@"\\.\pipe\a.cs", false)]
    [InlineData(@"\\.\C:\w\src\a.cs", false)]
    [InlineData(@"\\?\C:w\src\a.cs", false)]
    [InlineData(@"\\?\Volume{5b1b1c5e-0000-0000-0000-100000000000}\w\src\a.cs", false)]
    [InlineData(@"\\?\UNC\.\pipe\a.cs", false)]
    [InlineData(@"\\?\UNC\?\UNC\elsewhere\dev\a.cs", false)]
    [InlineData("/w/src/a.cs", true)]
    public void A_server_is_asked_for_files_only_if_the_report_or_a_root_is_there(string path, bool expected)
    {
        Assert.Equal(expected, ReportLoader.IsWithinReach(path, "//nas/dev/w/TestResults", [@"C:\w", @"\\wsl.localhost\Ubuntu\w"], PathRules.Windows));
        Assert.Equal(!path.StartsWith(@"\\", StringComparison.Ordinal), ReportLoader.IsWithinReach(path, @"C:\w\TestResults", [@"C:\w"], PathRules.Windows));
    }

    [Theory]
    [InlineData(@"\\?\C:\w", @"\\?\C:\w\src\a.cs", true)]
    [InlineData(@"\\?\C:\w", @"\\?\UNC\elsewhere\share\a.cs", false)]
    [InlineData(@"\\?\UNC\nas\dev\w", @"\\?\UNC\nas\dev\w\src\a.cs", true)]
    [InlineData(@"\\?\UNC\nas\dev\w", @"\\?\UNC\elsewhere\dev\w\src\a.cs", false)]
    [InlineData(@"C:\w", @"\\?\C:\w\src\a.cs", true)]
    [InlineData(@"\\nas\dev\w", @"\\?\UNC\NAS\dev\w\src\a.cs", true)]
    [InlineData(@"\\?\UNC\nas\dev\w", @"\\nas\dev\w\src\a.cs", true)]
    public void So_it_is_with_the_long_form_of_a_path(string root, string path, bool expected) =>
        Assert.Equal(expected, ReportLoader.IsWithinReach(path, root + @"\TestResults", [root], PathRules.Windows));

    [Theory]
    [InlineData(@"\\server\share\lib\a.cs", true)]
    [InlineData(@"\\?\UNC\server\share\lib\a.cs", true)]
    [InlineData(@"\\elsewhere\share\repo\a.cs", false)]
    public void And_with_a_root_that_was_opened_by_the_letter_of_a_network_drive(string path, bool expected)
    {
        var real = new Lazy<IReadOnlyList<string>>(() => [@"C:\w", @"\\server\share\repo"]);
        Assert.Equal(expected, ReportLoader.IsWithinReach(path, @"C:\tmp\run", [@"C:\w", @"Z:\repo"], PathRules.Windows, real));
    }

    [Fact]
    public void Where_the_roots_really_are_is_asked_once_and_only_for_a_server_that_none_of_them_was_opened_on()
    {
        var asked = 0;
        var real = new Lazy<IReadOnlyList<string>>(() => { asked++; return []; });
        foreach (var path in new[] { @"D:\a.cs", @"\\?\C:\a.cs", @"\\nas\a\a.cs" }) Assert.True(ReportLoader.IsWithinReach(path, @"C:\tmp", [@"\\nas\dev"], PathRules.Windows, real));
        Assert.Equal(0, asked);
        foreach (var path in new[] { @"\\x\a\a.cs", @"\\y\a\a.cs" }) Assert.False(ReportLoader.IsWithinReach(path, @"C:\tmp", [@"\\nas\dev"], PathRules.Windows, real));
        Assert.Equal(1, asked);
    }

    [Fact]
    public void A_folder_that_was_opened_through_a_link_has_the_files_that_the_report_names_by_where_they_really_are()
    {
        var link = _folder.At("link");
        Links.Make(link, _folder.At("src"));
        var asked = new List<string>();
        var loader = new ReportLoader(folder => { asked.Add(folder); return folder == link ? _folder.At("src") : folder; });
        var gone = _folder.At("src/gone.js");

        var report = loader.Load(_folder.Write("lcov.info", $"SF:{_source}\nDA:1,1\nend_of_record\nSF:{gone}\nDA:1,1\nend_of_record\n"), [_folder.At("other"), link]);

        Assert.Equal([_folder.At("link/a.js"), _folder.At("link/gone.js")], ParserCases.Paths(report));
        Assert.Equal(1, report.Dropped);
        Assert.Equal([_folder.At("other"), link], asked);
    }

    [Fact]
    public void Where_the_folders_really_are_is_not_asked_for_files_in_them()
    {
        var loader = new ReportLoader(_ => throw new InvalidOperationException("asked"));
        var path = _folder.Write("lcov.info", Tracefile + $"SF:{_source}\nDA:1,1\nend_of_record\n");
        Assert.Equal([_source], ParserCases.Paths(loader.Load(path, [_folder.Path])));
    }

    [WindowsFact]
    public void Windows_tells_where_a_folder_really_is()
    {
        var link = _folder.At("link");
        Links.Make(link, _folder.At("src"));
        var real = RealPath.Of(link);

        Assert.Equal(RealPath.Of(_folder.At("src")), real);
        Assert.EndsWith(@"\src", real, StringComparison.Ordinal);
        Assert.Matches(@"^[A-Z]:\\", real);
        Assert.Equal(_folder.At("gone"), RealPath.Of(_folder.At("gone")));

        var report = new ReportLoader().Load(_folder.Write("lcov.info", $"SF:{real}\\a.js\nDA:1,1\nend_of_record\n"), [link]);
        Assert.Equal([_folder.At("link/a.js")], ParserCases.Paths(report));
    }

    private ParsedReport Load(string file, string text) => new ReportLoader().Load(_folder.Write(file, text), [_folder.Path]);

    /// <summary>One root, and what happens when it is first asked for: at that moment the report is open.</summary>
    private sealed class Roots(string root, Action whenAsked) : IReadOnlyList<string>
    {
        private Action? _whenAsked = whenAsked;

        public int Count => 1;

        public string this[int index] => index == 0 ? root : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<string> GetEnumerator()
        {
            Interlocked.Exchange(ref _whenAsked, null)?.Invoke();
            yield return root;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
