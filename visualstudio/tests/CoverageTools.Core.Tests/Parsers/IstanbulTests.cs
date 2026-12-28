using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Model;
using Newtonsoft.Json;

namespace CoverageTools.Core.Tests.Parsers;

public class IstanbulTests
{
    private const uint EndOfLine = CoverageCounts.EndOfLine;

    private static readonly ParseContext Context = ParserCases.Context("/w/coverage", ["/w"], ["/w/src/a.ts", "/w/src/b.ts"]);

    private static readonly string Final = ParserCases.Fixture("reports", "coverage-final.json");

    [Fact]
    public void Statements_keep_their_places_and_counts()
    {
        var report = Istanbul.Parse(Final, Context);
        Assert.Equal(["/w/src/a.ts", "/w/src/b.ts"], ParserCases.Paths(report));
        Assert.Equal([new(1, 0, 1, 24, 3), new(3, 2, 3, 14, 2), new(4, 2, 6, 3, 2)], report.Files[0].Statements);
        Assert.Equal(("", 0), (report.Signature, report.Dropped));
    }

    [Fact]
    public void A_branch_is_at_its_location_with_an_arm_for_each_count() =>
        Assert.Equal([new(4, 2, 0, 2), new(4, 2, 1, 0)], Istanbul.Parse(Final, Context).Files[0].Branches);

    /// <summary><c>a &amp;&amp; b ? c : d</c>: both the condition and the choice begin at <c>a</c>.</summary>
    [Fact]
    public void Branches_that_begin_at_one_place_keep_their_arms_apart()
    {
        var file = OneEntry("""
            "statementMap": {}, "b": {"0": [1, 0], "1": [0, 1]},
            "branchMap": {"0": {"loc": {"start": {"line": 3, "column": 4}}}, "1": {"loc": {"start": {"line": 3, "column": 4}}}}
            """);
        Assert.Equal([new(3, 4, 0, 1), new(3, 4, 1, 0), new(3, 4, 2, 0), new(3, 4, 3, 1)], file.Branches);
    }

    [Fact]
    public void Functions_have_their_name_and_their_whole_place()
    {
        var file = Istanbul.Parse(Final, Context).Files[0];
        Assert.Equal([("(anonymous_1)", 9, 0), ("add", 2, 2)], ParserCases.Declarations(file));
        Assert.Equal(new DeclarationRecord("add", 2, 0, 7, 1, 2), file.Declarations[1]);
    }

    [Fact]
    public void An_end_column_that_is_null_is_the_end_of_the_line()
    {
        var report = Istanbul.Parse(Final, Context);
        Assert.Equal([new(1, 0, 1, EndOfLine, 0)], report.Files[1].Statements);
        Assert.Equal(EndOfLine, report.Files[0].Declarations[0].EndColumn);
    }

    [Fact]
    public void A_file_that_does_not_exist_keeps_its_place_in_the_totals()
    {
        var report = Istanbul.Parse(Final, ParserCases.Context("/w/coverage", ["/w"], ["/w/src/b.ts"]));
        Assert.Equal(["/w/src/a.ts", "/w/src/b.ts"], ParserCases.Paths(report));
        Assert.Equal(1, report.Dropped);
    }

    [Fact]
    public void The_key_is_the_path_when_the_entry_has_none()
    {
        var report = Istanbul.Parse(
            """{"src/a.ts": {"statementMap": {"0": {"start": {"line": 2, "column": 0}, "end": {"line": 2, "column": 5}}}, "s": {"0": 1}}}""", Context);
        var file = Assert.Single(report.Files);
        Assert.Equal("/w/src/a.ts", file.Path);
        Assert.Equal([new(2, 0, 2, 5, 1)], file.Statements);
    }

    [Fact]
    public void A_report_cut_short_anywhere_is_malformed()
    {
        var whole = Final.TrimEnd();
        for (var length = 0; length < whole.Length; length++)
        {
            var error = Assert.Throws<ReportParseException>(() => Istanbul.Parse(whole.Substring(0, length), Context));
            Assert.StartsWith("Malformed or truncated JSON: ", error.Message);
        }
    }

    [Theory]
    [InlineData("[1, 2]", "the top level is not an object")]
    [InlineData("7", "the top level is not an object")]
    [InlineData("""{"name": "pkg", "version": "1.0.0"}""", "entry \"name\" is not a file entry with a statementMap")]
    [InlineData("""{"total": {"lines": {"pct": 50}}}""", "entry \"total\" is not a file entry with a statementMap")]
    [InlineData("""{"a": {"statementMap": {}}, "b": {"statementMap": {}, "statementMap": null}}""", "entry \"b\" is not a file entry with a statementMap")]
    [InlineData("""{"z": 1, "10": 1, "9": 1}""", "entry \"9\" is not a file entry with a statementMap")]
    [InlineData("""{"z": 1, "a": 1, "z": {"statementMap": {}}}""", "entry \"a\" is not a file entry with a statementMap")]
    // The largest index there is, and two names that are none.
    [InlineData("""{"z": 1, "4294967294": 1}""", "entry \"4294967294\" is not a file entry with a statementMap")]
    [InlineData("""{"z": 1, "4294967295": 1}""", "entry \"z\" is not a file entry with a statementMap")]
    [InlineData("""{"z": 1, "01": 1}""", "entry \"z\" is not a file entry with a statementMap")]
    public void Other_JSON_is_no_coverage_report(string json, string expected) =>
        Assert.Equal("Not an Istanbul report: " + expected, Assert.Throws<NotCoverageReportException>(() => Istanbul.Parse(json, Context)).Message);

    /// <summary>It may be a report that is not finished, over an older one.</summary>
    [Theory]
    [InlineData("""{"name": "pkg", "version": """)]
    [InlineData("[1, 2")]
    [InlineData("""{"name": "pkg"}}""")]
    [InlineData("""{"src/a.ts": {"statementMap": {}}} "b":""")]
    public void What_is_not_even_JSON_is_malformed_whatever_it_begins_with(string text) =>
        Assert.Throws<ReportParseException>(() => Istanbul.Parse(text, Context));

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    public void So_is_what_has_something_else_far_behind_it(string json) =>
        Assert.Throws<ReportParseException>(() => Istanbul.Parse(json + new string(' ', 1_000_000) + "x", Context));

    [Fact]
    public void A_report_without_entries_has_no_files()
    {
        var report = Istanbul.Parse("{}", Context);
        Assert.Empty(report.Files);
        Assert.Equal(("", 0), (report.Signature, report.Dropped));
    }

    [Fact]
    public void The_functions_that_esbuild_adds_count_but_have_no_place_by_name_only()
    {
        string[] helpers = ["__export", "__toCommonJS", "__copyProps", "__name", "__defProp", "__getOwnPropDesc", "__getOwnPropNames", "__hasOwnProp"];
        string[] names = [.. helpers, "get", "divide", "add", "__exportStar_like", "real"];
        var functions = names.Select((name, i) =>
        {
            var line = name == "real" ? 7 : 1;
            return $$$$"""
                "{{{{i}}}}": {"name": "{{{{name}}}}", "loc": {"start": {"line": {{{{line}}}}, "column": 0}, "end": {"line": {{{{line + 1}}}}, "column": 1}}}
                """;
        });
        var file = OneEntry($$"""
            "statementMap": {}, "fnMap": { {{string.Join(",", functions)}} }, "f": { {{string.Join(",", names.Select((_, i) => $"\"{i}\": 1"))}} }
            """);
        Assert.Equal(names.Length, file.Summary.Declarations.Total);
        Assert.Equal(
            ["__exportStar_like", "add", "divide", "get", "real"],
            file.Declarations.Where(function => function.StartLine > 0).Select(function => function.Name));
    }

    [Fact]
    public void Functions_of_one_name_on_a_line_count_one_by_one_and_so_does_what_has_no_place()
    {
        var file = OneEntry("""
            "statementMap": {"0": {"start": {"line": null}, "end": {}}}, "s": {"0": 1},
            "fnMap": {"0": {"name": "f", "loc": {"start": {"line": 3, "column": 0}}}, "1": {"name": "f", "loc": {"start": {"line": 3, "column": 10}}}},
            "f": {"0": 1, "1": 0}, "branchMap": {"0": {}}, "b": {"0": [1, 0]}
            """);
        Assert.Equal(new FileSummary(new(1, 1), new(1, 2), new(1, 2)), file.Summary);
    }

    [Fact]
    public void The_order_of_the_sections_and_what_else_there_is_do_not_matter()
    {
        const string Counts = """ "f": {"0": 3}, "s": {"1": 2, "0": 1}, "b": {"0": [0, [7, {"x": 1}], 4]} """;
        const string Places = """
            "branchMap": {"0": {"type": "if", "locations": [{"end": {}, "start": {"column": 1, "line": 8}}, {"start": {"line": 9}}], "line": 7}},
            "fnMap": {"0": {
                "decl": {"start": {"line": 5, "column": 9}}, "name": "f", "loc": {"end": {"line": 6, "column": 1}, "start": {"line": 5, "column": 2}}}},
            "statementMap": {"0": {"end": {"line": 1, "column": 9}, "start": {"line": 1, "column": 0}}, "1": {"start": {"line": 2, "column": 0}}}
            """;
        const string Else = """
            "inputSourceMap": {"mappings": ";;", "sources": ["a", {"s": {"0": 5}}], "s": {"0": 9}}, "_coverageSchema": "x", "all": false, "hash": null
            """;

        foreach (var sections in new[] { $"{Counts},{Places},{Else}", $"{Places},{Else},{Counts}", $"{Else},{Counts},{Places}" })
        {
            var file = OneEntry(sections);
            Assert.Equal([new(1, 0, 1, 9, 1), new(2, 0, 2, EndOfLine, 2)], file.Statements);
            Assert.Equal([new(8, 1, 0, 0), new(8, 1, 1, 0), new(8, 1, 2, 4)], file.Branches);
            Assert.Equal([new("f", 5, 2, 6, 1, 3)], file.Declarations);
        }
    }

    [Fact]
    public void A_place_may_have_fractions_and_the_column_0()
    {
        var file = OneEntry("""
            "statementMap": {
                "0": {"start": {"line": 1, "column": 0}, "end": {"line": 2, "column": 0}},
                "1": {"start": {"line": 0.5, "column": 3}, "end": {"line": 1, "column": 5}}},
            "s": {"0": 1, "1": 2}, "b": {"0": [1, 0], "1": [0, 1]},
            "branchMap": {"0": {"loc": {"start": {"line": 3.2, "column": 4.1}}}, "1": {"loc": {"start": {"line": 3.7, "column": 4.9}}}}
            """);
        Assert.Equal([new(0, 0, 0, 0, 2), new(1, 0, 2, 0, 1)], file.Statements);
        Assert.Equal([new(3, 4, 0, 1), new(3, 4, 1, 0), new(3, 4, 2, 0), new(3, 4, 3, 1)], file.Branches);
    }

    [Fact]
    public void A_branch_without_a_list_of_counts_is_left_out() => Assert.Equal(
        [new(0, 0, 0, 1), new(0, 0, 1, 0)],
        OneEntry(""" "statementMap": {}, "b": {"0": 5, "1": null, "2": [1, 0]} """).Branches);

    /// <summary>Hostile texts of 400 KB.</summary>
    [Theory]
    [InlineData("[", "", "")]
    [InlineData("{\"a\":", "", "")]
    [InlineData("\"", "{\"", "")]
    [InlineData("x", "{\"", "\":{\"statementMap\":{}}}")]
    [InlineData("\\u0041", "{\"", "\":{\"statementMap\":{}}}")]
    [InlineData("9", "{\"a\":{\"statementMap\":{},\"s\":{\"0\":", "}}}")]
    [InlineData("9", "{\"a\":{\"statementMap\":{},\"s\":{\"0\":0.", "}}}")]
    [InlineData("9", "{\"a\":{\"statementMap\":{},\"s\":{\"0\":1e", "}}}")]
    [InlineData("\"a\":{\"statementMap\":{}},", "{", "\"b\":{\"statementMap\":{}}}")]
    [InlineData("\"a\":1,", "{", "\"b\":{\"statementMap\":{}}}")]
    [InlineData("\"s\":{\"0\":1},", "{\"a\":{", "\"statementMap\":{}}}")]
    [InlineData("\"0\":1,", "{\"a\":{\"statementMap\":{},\"s\":{", "\"1\":2}}}")]
    [InlineData("1,", "{\"a\":{\"statementMap\":{},\"b\":{\"0\":[", "0]}}}")]
    [InlineData("[],", "{\"a\":{\"statementMap\":{},\"b\":{\"0\":[", "0]}}}")]
    [InlineData(" ", "{", "}")]
    public void A_hostile_report_takes_no_long_time(string piece, string start, string end) => Bounded.Run(() =>
    {
        try
        {
            Istanbul.Parse(start + Bounded.Repeat(piece) + end, Context);
        }
        catch (Exception e) when (e is ReportParseException or NotCoverageReportException)
        {
            // Either is a good answer.
        }
        return true;
    });

    [Fact]
    public void Reading_stops_when_it_is_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var json = "{" + string.Join(",", Enumerable.Range(0, 5000).Select(i => $$$$"""
            "/w/{{{{i}}}}.ts": {"statementMap": {"0": {"start": {"line": 1, "column": 0}}}, "s": {"0": 1}}
            """)) + "}";
        var given = 0;
        var text = new ReportText(new Watched(json, length => { if ((given += length) > 100_000) cancellation.Cancel(); }), cancellation.Token);

        Assert.ThrowsAny<OperationCanceledException>(() => Istanbul.Parse(text, Context, cancellation.Token));

        Assert.InRange(given, 100_000, 200_000);
        Assert.ThrowsAny<OperationCanceledException>(() => Istanbul.Parse(json, Context, cancellation.Token));
    }

    private static FileCoverage OneEntry(string members) =>
        Assert.Single(Istanbul.Parse($$$"""{"/w/src/a.ts": {"path": "/w/src/a.ts", {{{members}}}}}""", Context).Files);

    /// <summary>Tells how much of a text has been read.</summary>
    private sealed class Watched(string text, Action<int> read) : StringReader(text)
    {
        public override int Read(char[] buffer, int index, int count)
        {
            var length = base.Read(buffer, index, count);
            read(length);
            return length;
        }
    }
}
