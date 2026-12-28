using System.Globalization;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Model;

namespace CoverageTools.Core.Tests.Parsers;

public class LcovTests
{
    private const uint EndOfLine = CoverageCounts.EndOfLine;

    private const string Sample = """
        TN:
        SF:src/a.js
        FN:1,add
        FN:5,9,divide
        FNDA:2,add
        FNDA:0,divide
        DA:2,2
        DA:6,0
        BRDA:6,0,0,-
        BRDA:6,0,1,3
        end_of_record

        """;

    private static readonly ParseContext Context = ParserCases.Context("/w/coverage", ["/w"], ["/w/src/a.js", "/w/src/b.js"]);

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Lines_branches_and_functions_with_either_line_end(string lineEnd)
    {
        var report = Lcov.Parse(Sample.ReplaceLineEndings(lineEnd), Context);

        var file = Assert.Single(report.Files);
        Assert.Equal("/w/src/a.js", file.Path);
        Assert.Equal([(2, 2), (6, 0)], ParserCases.Lines(file));
        Assert.Equal([new(6, 0, 0, 0), new(6, 0, 1, 3)], file.Branches);
        // Without an end line there is no range; with one it goes to the end of that line.
        Assert.Equal([new("add", 1, 0, 0, 0, 2), new("divide", 5, 0, 9, EndOfLine, 0)], file.Declarations);
        Assert.Equal(("", 0), (report.Signature, report.Dropped));
    }

    [Fact]
    public void A_function_name_with_commas_stays_whole() => Assert.Equal(
        [("a(b,c)", 1, 5), ("d(e,f)", 3, 1)],
        ParserCases.Declarations(OneRecord("FN:1,a(b,c)", "FN:3,4,d(e,f)", "FNDA:5,a(b,c)", "FNDA:1,d(e,f)")));

    [Fact]
    public void Two_records_of_a_file_are_added_up()
    {
        var file = Assert.Single(Read(
            "SF:src/a.js", "DA:1,1", "DA:2,0", "BRDA:2,0,0,0", "BRDA:2,0,1,1", "end_of_record",
            "SF:/w/src/a.js", "DA:2,4", "DA:3,0", "BRDA:2,0,0,2", "BRDA:2,0,1,0", "end_of_record", "").Files);
        Assert.Equal([(1, 1), (2, 4), (3, 0)], ParserCases.Lines(file));
        Assert.Equal([new(2, 0, 0, 2), new(2, 0, 1, 1)], file.Branches);
    }

    [Fact]
    public void Blocks_on_one_line_keep_their_arms_apart() => Assert.Equal(
        [new(4, 0, 0, 1), new(4, 0, 1, 0), new(4, 0, 2, 2), new(4, 0, 3, 0)],
        OneRecord("BRDA:4,0,0,1", "BRDA:4,0,1,0", "BRDA:4,1,0,2", "BRDA:4,1,1,0").Branches);

    [Fact]
    public void Functions_of_lcov_2_2_go_by_index_with_the_hits_of_their_aliases_added_up() => Assert.Equal(
        [new("add", 3, 0, 8, EndOfLine, 5), new("map(a,b)", 10, 0, 0, 0, 0)],
        OneRecord("FNL:0,3,8", "FNA:0,4,add", "FNL:1,10", "FNA:1,0,map(a,b)", "FNA:0,1,add_alias").Declarations);

    [Fact]
    public void An_expression_with_commas_may_name_an_arm() => Assert.Equal(
        [new(7, 0, 0, 4), new(7, 0, 1, 0)],
        OneRecord("BRDA:7,e0,(a,b) == 1,4", "BRDA:7,e0,(a,b) != 1,-").Branches);

    [Fact]
    public void A_function_name_that_comes_twice_has_its_hits_once_on_the_first() =>
        Assert.Equal([("f", 1, 3)], ParserCases.Declarations(OneRecord("FN:1,f", "FN:5,f", "FNDA:3,f")));

    [Fact]
    public void Each_function_of_a_name_counts_when_the_record_counts_them_so() => Assert.Equal(
        [("f", 1, 3), ("f", 5, 0)],
        ParserCases.Declarations(OneRecord("FN:1,f", "FN:5,f", "FNDA:3,f", "FNDA:0,f", "FNF:2")));

    [Fact]
    public void A_line_that_comes_twice_has_the_hits_of_both() =>
        Assert.Equal([(1, 1), (2, 7), (3, 1)], ParserCases.Lines(OneRecord("DA:3,1", "DA:2,3", "DA:1,1", "DA:2,4,abc")));

    [Fact]
    public void A_last_record_without_an_end_is_still_there()
    {
        var report = Lcov.Parse(Sample + "SF:src/b.js\nFN:1,f\nFNDA:1,f\nDA:1,7", Context);
        Assert.Equal(["/w/src/a.js", "/w/src/b.js"], ParserCases.Paths(report));
        Assert.Equal([(1, 7)], ParserCases.Lines(report.Files[1]));
        Assert.Equal([("f", 1, 1)], ParserCases.Declarations(report.Files[1]));
    }

    /// <summary>Blanks do not hide the beginning of a record, nor its end, from the question whether the file is all there.</summary>
    [Fact]
    public void A_file_whose_last_record_has_no_end_is_still_being_written()
    {
        Assert.Equal([(1, 1)], ParserCases.Lines(Assert.Single(ReadFile("SF:src/a.js\nDA:1,1\n end_of_record \t\n").Files)));
        Assert.Throws<ReportParseException>(() => ReadFile("SF:src/a.js\nDA:1,1\nend_of_"));
        Assert.Throws<ReportParseException>(() => ReadFile("  SF:src/a.js\nDA:1,1\n"));
    }

    [Theory]
    [InlineData(":1,1\n")]
    [InlineData("SF\n")]
    [InlineData("sf:src/a.js\nend_of_record\n")]
    [InlineData("S1:src/a.js\nend_of_record\n")]
    public void A_file_that_begins_with_anything_but_a_tag_is_no_tracefile(string text) =>
        Assert.Throws<NotCoverageReportException>(() => ReadFile(text));

    [Fact]
    public void A_file_that_does_not_exist_keeps_its_place_in_the_totals()
    {
        var report = Lcov.Parse("SF:src/gone.js\nDA:1,1\nend_of_record\nSF:src/gone.js\nDA:2,1\nend_of_record\n" + Sample, Context);
        Assert.Equal(["/w/src/a.js", "/w/src/gone.js"], ParserCases.Paths(report));
        Assert.Equal(1, report.Dropped);
    }

    [Fact]
    public void Of_two_roots_with_the_file_the_one_that_holds_the_report_has_it()
    {
        var context = ParserCases.Context(
            "/w/samples/node-nyc/coverage", ["/w/samples/node-mocha", "/w/samples/node-nyc"],
            ["/w/samples/node-mocha/src/calc.js", "/w/samples/node-nyc/src/calc.js"]);
        Assert.Equal(["/w/samples/node-nyc/src/calc.js"], ParserCases.Paths(Lcov.Parse("SF:src/calc.js\nDA:1,1\nend_of_record\n", context)));
    }

    [Fact]
    public void Text_without_anything_is_a_report_without_files()
    {
        var report = Lcov.Parse("", Context);
        Assert.Empty(report.Files);
        Assert.Equal(("", 0), (report.Signature, report.Dropped));
    }

    /// <summary>Counts are written with digits only, whatever the computer calls a number.</summary>
    [Fact]
    public void Every_culture_reads_the_same()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            foreach (var culture in new[] { "pt-BR", "ar-SA", "tr-TR", "sv-SE" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                var file = OneRecord("DA:1,1", "DA:2,-5", "DA:3,1.9", "DA:\u0664,1", "BRDA:1,0,0,-", "FN:1,\u0131i", "FNDA:2,\u0131i", "FNDA:3,Ii");
                Assert.Equal([(1, 1), (2, 0), (3, 1)], ParserCases.Lines(file));
                Assert.Equal([("\u0131i", 1, 2)], ParserCases.Declarations(file));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>Hostile texts of 400 KB, in one record or in as many as there can be.</summary>
    [Theory]
    [InlineData("SF:a\n")]
    [InlineData("SF:a\nDA:1,1\n")]
    [InlineData("SF:a\nFN:1,f\nend_of_record\n")]
    [InlineData("SF:a")]
    [InlineData("end_of_record\n")]
    [InlineData("DA:1,1\n")]
    [InlineData("DA:9,1\nDA:8,1\n")]
    [InlineData("BRDA:1,0,0,1\n")]
    [InlineData("BRDA:1,")]
    [InlineData("FN:1,f\n")]
    [InlineData("FNDA:1,f\n")]
    [InlineData("FN:1,f\nFNDA:1,f\n")]
    [InlineData("FNL:0,1\nFNA:0,1,f\n")]
    [InlineData("FN:1,")]
    [InlineData(",")]
    [InlineData(":")]
    [InlineData("\n")]
    [InlineData("9")]
    [InlineData("DA:")]
    public void A_hostile_report_takes_no_long_time(string piece)
    {
        Bounded.Run(() => Lcov.Parse("SF:a\n" + Bounded.Repeat(piece), Context));
        Bounded.Run(() => Lcov.Parse(string.Concat(Enumerable.Range(0, 20_000).Select(i => $"SF:a\nFN:{i},f{i}\n{piece}")), Context));
    }

    [Fact]
    public void Reading_stops_when_it_is_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var files = 0;
        var context = new ParseContext("/w", ["/w"], _ =>
        {
            if (++files == 3) cancellation.Cancel();
            return true;
        }, PathRules.Posix);
        var text = string.Concat(Enumerable.Range(0, 1000).Select(i => $"SF:/w/{i}.js\nDA:1,1\nend_of_record\n"));

        Assert.ThrowsAny<OperationCanceledException>(() => Lcov.Parse(text, context, cancellation.Token));

        Assert.Equal(3, files);
        Assert.ThrowsAny<OperationCanceledException>(() => Lcov.Parse(text, Context, cancellation.Token));
    }

    private static ParsedReport Read(params string[] lines) => Lcov.Parse(string.Join("\n", lines), Context);

    private static ParsedReport ReadFile(string text) =>
        Lcov.ParseFile(new ReportText(new StringReader(text), CancellationToken.None), Context, CancellationToken.None);

    private static FileCoverage OneRecord(params string[] lines) => Assert.Single(Read(["SF:src/a.js", .. lines, "end_of_record", ""]).Files);
}
