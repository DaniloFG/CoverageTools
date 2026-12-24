using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Tests.Parsers;

public class FileCollectorTests
{
    [Fact]
    public void The_disk_is_asked_once_for_each_path()
    {
        var asked = new List<string>();
        var collector = new FileCollector(new ParseContext(
            "/w/coverage", ["/w"], path => { asked.Add(path); return path == "/w/src/a.js"; }, PathRules.Posix));

        for (var i = 0; i < 100; i++)
        {
            collector.BuilderFor("/w/src/a.js").AddLine(i, 1);
            collector.Add(Record("/w/src/gone.js", (i, 1)));
        }

        Assert.Equal(["/w/src/a.js", "/w/src/gone.js"], asked);
        Assert.Equal(1, collector.Finish("").Dropped);
    }

    [Fact]
    public void Entries_of_one_file_share_a_builder_whatever_they_call_it()
    {
        var collector = new FileCollector(ParserCases.Context("/w/coverage", ["/w"], ["/w/src/a.js"]));

        collector.BuilderFor("src/a.js").AddLine(1, 1);
        collector.BuilderFor("/w/src/../src/a.js").AddLine(1, 2);

        var file = Assert.Single(collector.Finish("").Files);
        Assert.Equal("/w/src/a.js", file.Path);
        Assert.Equal([(1, 1), (1, 2)], ParserCases.Lines(file));
    }

    [Fact]
    public void Records_of_one_file_are_added_up()
    {
        var collector = new FileCollector(ParserCases.Context("/w/coverage", ["/w"], ["/w/src/a.js"]));

        foreach (var raw in new[] { "src/a.js", "/w/src/a.js", "src/a.js" }) collector.Add(Record(raw, (1, 2), (raw.Length, 1)));

        var file = Assert.Single(collector.Finish("").Files);
        Assert.Equal("/w/src/a.js", file.Path);
        Assert.Equal([(1, 6), (8, 2), (11, 1)], ParserCases.Lines(file));
    }

    /// <summary>However many there are, and whichever of them have a record twice: a tracefile has one for each test.</summary>
    [Fact]
    public void Many_records_of_one_file_give_what_adding_them_up_at_once_gives()
    {
        var collector = new FileCollector(ParserCases.Context("/w", ["/w"], ["/w/a.js"]));
        var records = Enumerable.Range(0, 200).Select(i => Record("a.js", (1, 1), (i % 7, 2), (i % 7, i), (i, 1))).ToList();

        foreach (var record in records) collector.Add(record);

        var file = Assert.Single(collector.Finish("").Files);
        Assert.Equal(Merge.UnionFiles(records, PathRules.Posix).Statements, file.Statements);
        Assert.Equal(200u, file.Statements.First(statement => statement.StartLine == 1).Count);
    }

    [Fact]
    public void Files_come_out_in_ordinal_order_with_the_missing_ones_among_them()
    {
        var collector = new FileCollector(ParserCases.Context("/w", ["/w"], ["/w/b.js"]));
        foreach (var raw in new[] { "é.js", "b.js", "a.js", "_.js", "B.js", "a/x.js", "a-b.js", "\ud83d\ude00.js", "\uff21.js" }) collector.BuilderFor(raw);

        var report = collector.Finish("it");

        Assert.Equal(
            ["/w/B.js", "/w/_.js", "/w/a-b.js", "/w/a.js", "/w/a/x.js", "/w/b.js", "/w/é.js", "/w/\ud83d\ude00.js", "/w/\uff21.js"],
            ParserCases.Paths(report));
        Assert.Equal("it", report.Signature);
        Assert.Equal(8, report.Dropped);
    }

    [Fact]
    public void Without_any_file_that_exists_none_is_left()
    {
        var collector = new FileCollector(ParserCases.Context("/w/coverage", ["/w"], []));
        collector.BuilderFor("src/a.js").AddLine(1, 1);
        collector.Add(Record("src/b.js", (1, 1)));

        var report = collector.Finish("s");

        Assert.Empty(report.Files);
        Assert.Equal(("s", 2), (report.Signature, report.Dropped));
    }

    [Fact]
    public void On_Windows_two_spellings_of_a_path_are_one_file_under_the_first()
    {
        var context = ParserCases.Context(
            @"C:\w\coverage", [@"C:\w"], [@"C:\w\Src\a.js", @"C:\w\src\A.js", @"C:\w\src\b.js"], PathRules.Windows);

        var lines = new FileCollector(context);
        lines.BuilderFor(@"Src\a.js").AddLine(1, 1);
        lines.BuilderFor("src/A.js").AddLine(1, 2);
        var file = Assert.Single(lines.Finish("").Files);
        Assert.Equal(@"C:\w\Src\a.js", file.Path);
        Assert.Equal([(1, 1), (1, 2)], ParserCases.Lines(file));

        var records = new FileCollector(context);
        records.Add(Record(@"Src\a.js", (1, 1)));
        records.Add(Record("src/A.js", (1, 2)));
        file = Assert.Single(records.Finish("").Files);
        Assert.Equal(@"C:\w\Src\a.js", file.Path);
        Assert.Equal([(1, 3)], ParserCases.Lines(file));
    }

    [Fact]
    public void Finishing_stops_when_it_is_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var collector = new FileCollector(ParserCases.Context("/w", ["/w"], ["/w/a.js"]));
        collector.BuilderFor("a.js").AddLine(1, 1);
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => collector.Finish("", cancellation.Token));
    }
    private static FileCoverage Record(string raw, params (int Line, int Count)[] lines)
    {
        var builder = new FileBuilder(raw);
        foreach (var (line, count) in lines) builder.AddLine(line, count);
        return builder.Build();
    }
}
