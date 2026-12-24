using System.Globalization;
using System.Text;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Model;

namespace CoverageTools.Core.Tests.Parsers;

public class CoberturaTests
{
    private const string Calc = "/w/src/Calc.cs";

    private static readonly ParseContext Context = ParserCases.Context(
        "/w/TestResults/x", ["/w"],
        [Calc, "/w/py/pkg/mod.py", "/w/src/math.js", "/w/Lib/Greeter.cs", "/w/Lib.Tests/GreeterTests.cs", "/elsewhere/Shared.cs"]);

    [Fact]
    public void Coverlet_lines_conditions_and_methods()
    {
        var report = Read(ParserCases.Fixture("reports", "cobertura-coverlet.xml"));

        var file = Assert.Single(report.Files);
        Assert.Equal(Calc, file.Path);
        // Each line is under its method and under the class: it counts once, with the hits as they are.
        Assert.Equal([(5, 2), (6, 2), (10, 0), (11, 0)], ParserCases.Lines(file));
        Assert.Equal([new(10, 0, 0, 0), new(10, 0, 1, 0)], file.Branches);
        Assert.Equal([("Add", 5, 2), ("Divide", 10, 0)], ParserCases.Declarations(file));
        Assert.Equal(("Calc", 0), (report.Signature, report.Dropped));
    }

    [Fact]
    public void One_condition_of_two_is_one_arm_that_ran_and_one_that_did_not()
    {
        var file = OneFile(Class("src/Calc.cs", """<line number="3" hits="5" branch="true" condition-coverage="50% (1/2)"/>"""));
        Assert.Equal([new(3, 0, 0, 1), new(3, 0, 1, 0)], file.Branches);
        Assert.Equal([(3, 5)], ParserCases.Lines(file));
    }

    [Fact]
    public void A_file_in_two_classes_has_every_line_of_both_as_the_tools_count_them()
    {
        var file = OneFile(Class("src/Calc.cs", Line(1, 1) + Line(2, 0)) + Class("src/Calc.cs", Line(2, 3) + Line(7, 0)));
        Assert.Equal([(1, 1), (2, 0), (2, 3), (7, 0)], ParserCases.Lines(file));
    }

    [Fact]
    public void A_file_in_two_packages_is_one_and_the_signature_has_each_package_once()
    {
        string Package(string name, int line) => $"""<package name="{name}"><classes>{Class("src/Calc.cs", Line(line, 1))}</classes></package>""";
        var report = Read(
            $"<coverage><sources><source>/w</source></sources><packages>{Package("Zeta", 1)}{Package("Alpha", 2)}{Package("Zeta", 3)}</packages></coverage>");
        Assert.Equal([(1, 1), (2, 1), (3, 1)], ParserCases.Lines(Assert.Single(report.Files)));
        Assert.Equal("Alpha|Zeta", report.Signature);
    }

    [Fact]
    public void Lines_of_a_method_do_not_count_again()
    {
        const string Condition = """<line number="3" hits="5" branch="true" condition-coverage="50% (1/2)"/>""";
        var file = OneFile(Class("src/Calc.cs", Condition, $"""<method name="M"><lines>{Condition}</lines></method>"""));
        Assert.Equal([new(3, 0, 0, 0, 5)], file.Statements);
        Assert.Equal([new(3, 0, 0, 1), new(3, 0, 1, 0)], file.Branches);
        Assert.Equal([("M", 3, 5)], ParserCases.Declarations(file));
    }

    [Fact]
    public void Coverage_py_has_names_relative_to_the_source_and_no_methods()
    {
        var report = Read(ParserCases.Fixture("reports", "cobertura-coveragepy.xml"));
        var file = Assert.Single(report.Files);
        Assert.Equal("/w/py/pkg/mod.py", file.Path);
        Assert.Equal([(1, 1), (2, 1), (3, 1), (4, 0)], ParserCases.Lines(file));
        Assert.Equal([new(3, 0, 0, 1), new(3, 0, 1, 0)], file.Branches);
        Assert.Empty(file.Declarations);
        Assert.Equal("pkg", report.Signature);
    }

    [Fact]
    public void Istanbul_has_a_document_type_and_the_hits_of_its_functions()
    {
        var file = Assert.Single(Read(ParserCases.Fixture("reports", "cobertura-istanbul.xml")).Files);
        Assert.Equal("/w/src/math.js", file.Path);
        Assert.Equal([(2, 3), (3, 3), (5, 0)], ParserCases.Lines(file));
        Assert.Equal([new(3, 0, 0, 1), new(3, 0, 1, 0)], file.Branches);
        Assert.Equal([("(anonymous_1)", 4, 0), ("add", 1, 3)], ParserCases.Declarations(file));
    }

    [Fact]
    public void The_collector_of_Microsoft_has_absolute_names_and_no_source()
    {
        var report = Read(ParserCases.Fixture("reports", "cobertura-mscoverage.xml"));
        Assert.Equal(["/w/Lib.Tests/GreeterTests.cs", "/w/Lib/Greeter.cs"], ParserCases.Paths(report));
        var file = report.Files[1];
        Assert.Equal([(7, 4), (8, 4)], ParserCases.Lines(file));
        Assert.Equal([new(7, 0, 0, 1), new(7, 0, 1, 1)], file.Branches);
        Assert.Equal([("Map<T>", 7, 4)], ParserCases.Declarations(file));
        Assert.Equal("Lib|Lib.Tests", report.Signature);
    }

    [Fact]
    public void Each_source_is_tried() => Assert.Equal(
        "/w/Lib/Greeter.cs",
        Assert.Single(Read(Report(Class("Lib/Greeter.cs", Line(1, 1)), "/nowhere", "/w")).Files).Path);

    [Fact]
    public void A_source_may_be_a_section_of_characters() => Assert.Equal(
        ["/elsewhere/Shared.cs"], ParserCases.Paths(Read(Report(Class("Shared.cs", Line(1, 1)), "<![CDATA[/else]]>where"))));

    /// <summary>A file that is missing is said to be in the first source, or in the first root when there is none.</summary>
    [Theory]
    [InlineData("", "/w/gone.cs")]
    [InlineData(" \n", "/w/gone.cs")]
    [InlineData("/s", "/s/gone.cs")]
    public void A_source_without_a_name_is_none(string source, string expected) =>
        Assert.Contains(expected, ParserCases.Paths(Read(Report(Class(Calc, Line(1, 1)) + Class("gone.cs", Line(1, 1)), source))));

    [Fact]
    public void What_is_outside_the_lines_of_a_class_does_not_count()
    {
        var method = $"""<method name="M"><lines>{Line(5, 1)}</lines></method>""";
        var file = OneFile(
            $"""{method}<class filename="{Calc}"><other>{Line(2, 1)}</other><lines>{Line(1, 1)}<group>{Line(3, 1)}</group></lines></class>{method}""");
        Assert.Equal([(1, 1)], ParserCases.Lines(file));
        Assert.Empty(file.Declarations);
    }

    [Fact]
    public void A_file_that_does_not_exist_keeps_its_place_in_the_totals()
    {
        var report = Read(Report(
            Class("src/Calc.cs", Line(1, 1)) + Class("src/Gone.cs", Line(1, 1)) + Class("src/Gone.cs", Line(2, 1)), "/w"));
        Assert.Equal([Calc, "/w/src/Gone.cs"], ParserCases.Paths(report));
        Assert.Equal([(1, 1), (2, 1)], ParserCases.Lines(report.Files[1]));
        Assert.Equal(1, report.Dropped);
    }

    [Fact]
    public void A_report_whose_files_are_all_missing_is_good_and_has_none()
    {
        var report = Read(Report(Class("src/Gone.cs", Line(1, 1)), "/w"));
        Assert.Empty(report.Files);
        Assert.Equal(("P", 1), (report.Signature, report.Dropped));
    }

    [Fact]
    public void A_file_outside_every_root_is_kept_when_it_exists()
    {
        var file = OneFile(Class("/elsewhere/Shared.cs", Line(4, 2)));
        Assert.Equal("/elsewhere/Shared.cs", file.Path);
        Assert.Equal([(4, 2)], ParserCases.Lines(file));
    }

    [Fact]
    public void Another_root_element_is_no_coverage_report() => Assert.Throws<NotCoverageReportException>(() =>
        Read("""<?xml version="1.0"?><Project Sdk="x"><PropertyGroup/></Project>"""));

    [Fact]
    public void A_report_cut_short_anywhere_is_malformed()
    {
        var whole = ParserCases.Fixture("reports", "cobertura-coverlet.xml").TrimEnd();
        for (var length = 0; length < whole.Length; length++)
        {
            var error = Assert.Throws<ReportParseException>(() => Read(whole.Substring(0, length)));
            Assert.StartsWith("Malformed or truncated XML: ", error.Message);
        }
    }

    [Fact]
    public void A_report_without_classes_has_no_files()
    {
        var report = Read("<coverage><sources/><packages/></coverage>");
        Assert.Empty(report.Files);
        Assert.Equal(("", 0), (report.Signature, report.Dropped));
    }

    [Theory]
    [InlineData(3, 5, 2, 3)]
    [InlineData(9, 11, 0, 0)]
    public void Branches_on_no_line_are_of_the_class_whose_rate_asks_for_them_when_that_gives_the_total(
        int covered, int total, int ofCalc, int ofGreeter)
    {
        var report = Read($"""
            <coverage branches-covered="{covered}" branches-valid="{total}"><packages><package name="P"><classes>
            <class filename="src/Calc.cs" branch-rate="0.5"><lines><line number="1" hits="1" branch="False"/></lines></class>
            <class filename="Lib/Greeter.cs" branch-rate="0.6666"><lines><line number="1" hits="1" branch="False"/></lines></class>
            </classes></package></packages></coverage>
            """);
        Assert.Equal(["/w/Lib/Greeter.cs", Calc], ParserCases.Paths(report));
        Assert.Equal(new BranchRecord[] { new(0, 0, 0, 1), new(0, 0, 1, 1), new(0, 0, 2, 0) }.Take(ofGreeter), report.Files[0].Branches);
        Assert.Equal(new BranchRecord[] { new(0, 0, 0, 1), new(0, 0, 1, 0) }.Take(ofCalc), report.Files[1].Branches);
    }

    /// <summary>They are searched for with less work than trying each number, which this does.</summary>
    [Fact]
    public void The_fewest_branches_that_give_a_rate_are_found()
    {
        for (var total = 0; total <= 9; total += 3)
        for (var covered = 0; covered <= total; covered++)
        for (var rate = -0.05; rate < 1.1; rate += 0.0203)
        {
            foreach (var asWritten in new[] { rate, Math.Floor(rate * 10000) / 10000, Math.Round(rate, 2), Math.Round(rate * 7) / 7 })
                Check(covered, total, asWritten);
        }
        // So many that one more or less makes no difference to the rate.
        foreach (var rate in new[] { 0.4995, 0.4999, 0.5, 0.50005, 0.5005 }) Check(10_000, 20_000, rate);
        Assert.Null(Cobertura.FindUnplaced(1, 2, double.NaN, 200));
        Assert.Null(Cobertura.FindUnplaced(1, 2, double.PositiveInfinity, 200));
        Assert.Null(Cobertura.FindUnplaced(0, 0, 0.5, 1));
        Assert.Equal((1, 2), Cobertura.FindUnplaced(0, 0, 0.5, 2));

        static void Check(int covered, int total, double rate)
        {
            (int, int)? expected = null;
            for (var more = 1; more <= 200 && expected is null; more++)
            for (var ran = 0; ran <= more && expected is null; ran++)
            {
                if (Math.Abs((double)(covered + ran) / (total + more) - rate) < 1.1e-4) expected = (ran, more);
            }
            Assert.Equal(expected, Cobertura.FindUnplaced(covered, total, rate, 200));
        }
    }

    /// <summary>Two classes, each with a rate that asks for the same.</summary>
    [Theory]
    [InlineData("0.5", 2, 4, 4)]
    [InlineData("0.5", 1, 4, 0)]
    [InlineData("0.5", 2, 5, 0)]
    // 200 in each, then 201, for which no class is searched.
    [InlineData("0.0049", 2, 400, 400)]
    [InlineData("0.00488", 2, 402, 0)]
    public void Branches_on_no_line_count_when_those_of_all_classes_make_the_total(string rate, int covered, int total, int expected)
    {
        var @class = $"""<class filename="{Calc}" branch-rate="{rate}"/>""";
        var report = Read($"""<coverage branches-covered="{covered}" branches-valid="{total}">{@class}{@class}</coverage>""");
        Assert.Equal(expected, Assert.Single(report.Files).Branches.Count);
    }

    /// <summary>In the total of the report, then on a line.</summary>
    [Theory]
    [InlineData("0.75", 3, 4, "0% (0/2)", 0)]
    [InlineData("1", 3, 3, "100% (3/2)", 2)]
    public void No_more_branches_ran_than_there_are(string rate, int covered, int total, string condition, int expected)
    {
        var report = Read($"""
            <coverage branches-covered="{covered}" branches-valid="{total}"><class filename="{Calc}" branch-rate="{rate}">
            <lines><line number="1" hits="1" branch="True" condition-coverage="{condition}"/></lines></class></coverage>
            """);
        Assert.Equal(new CoverageCount(expected, 2), Assert.Single(report.Files).Summary.Branches);
    }

    [Theory]
    [InlineData("Infinity", "0")]
    [InlineData("1e300", "0")]
    [InlineData("2000000000", "0")]
    [InlineData("NaN", "0")]
    public void A_total_that_cannot_be_adds_no_branch(string total, string covered) => Bounded.Run(() =>
    {
        var file = Assert.Single(Read($"""
            <coverage branches-covered="{covered}" branches-valid="{total}"><class filename="{Calc}" branch-rate="0"/></coverage>
            """).Files);
        Assert.Empty(file.Branches);
        return true;
    });

    [Theory]
    [InlineData("50% (1/2000000000)")]
    [InlineData("0% (0/5000001)")]
    [InlineData("100% (1/1e9999)", 1)]
    [InlineData("100% (99999999999999999999/99999999999999999999)")]
    public void More_branches_than_there_can_be_are_refused(string condition, int arms = 0) => Bounded.Run(() =>
    {
        var classes = Class(Calc, $"""<line number="1" hits="1" branch="True" condition-coverage="{condition}"/>""");
        if (arms > 0) Assert.Equal(arms, OneFile(classes).Branches.Count);
        else Assert.Throws<NotCoverageReportException>(() => Read(Report(classes)));
        return true;
    });

    [Fact]
    public void So_are_they_when_it_takes_several_lines_to_have_them()
    {
        const string Million = """<line number="1" hits="1" branch="True" condition-coverage="0% (0/1000000)"/>""";
        Assert.Throws<NotCoverageReportException>(() => Read(Report(Class(Calc, string.Concat(Enumerable.Repeat(Million, 6))))));
    }

    /// <summary>The report says 0 lines, and none is in a method: that does not make its lines those of the methods.</summary>
    [Theory]
    [InlineData("0")]
    [InlineData("")]
    public void Lines_count_when_the_total_of_the_report_says_that_there_are_none(string linesValid)
    {
        var report = Read($"""<coverage lines-valid="{linesValid}"><class filename="{Calc}"><lines>{Line(1, 1)}</lines></class></coverage>""");
        Assert.Equal([(1, 1)], ParserCases.Lines(Assert.Single(report.Files)));
    }

    /// <summary>As Istanbul writes the path of a folder with an ampersand in its name.</summary>
    [Fact]
    public void A_path_with_an_ampersand_that_is_not_escaped_is_read()
    {
        var context = ParserCases.Context("/w/R&D/coverage", ["/w/R&D"], ["/w/R&D/src/a&b.js"]);
        var report = Cobertura.Parse(Report(Class("src/a&b.js", Line(1, 1)), "/w/R&D"), context);
        Assert.Equal(["/w/R&D/src/a&b.js"], ParserCases.Paths(report));
        Assert.Equal(0, report.Dropped);
    }

    [Fact]
    public void What_comes_after_the_report_does_not_matter()
    {
        var xml = Report(Class(Calc, Line(1, 1)));
        foreach (var rest in new[] { "\0\0\0", "rage>\n", "</class></packages></coverage>", "<!-- cut" })
            Assert.Equal([(1, 1)], ParserCases.Lines(Assert.Single(Read(xml + rest).Files)));
    }

    [Fact]
    public void Any_case_of_true_marks_a_branch_in_every_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            foreach (var culture in new[] { "", "tr-TR", "pt-BR" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                foreach (var isBranch in new[] { "true", "True", "TRUE" })
                {
                    Assert.Equal(2, OneFile(Class(Calc,
                        $"""<line number="1" hits="1" branch="{isBranch}" condition-coverage="50% (1/2)"/>""")).Branches.Count);
                }
                Assert.Empty(OneFile(Class(Calc, """<line number="1" hits="1" branch="no" condition-coverage="50% (1/2)"/>""")).Branches);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>Hostile texts of 400 KB, each of which would take minutes or the whole stack if the work or the depth grew with it.</summary>
    [Theory]
    [InlineData("<a>", "", "")]
    [InlineData("<coverage>", "", "")]
    [InlineData("<class filename=\"a\" branch-rate=\"0.123\"/>", "<coverage branches-covered=\"5\" branches-valid=\"1000000\">", "</coverage>")]
    [InlineData("<class filename=\"a\" branch-rate=\"0.5\"/>", "<coverage branches-covered=\"1000000\" branches-valid=\"2000000\">", "</coverage>")]
    [InlineData("<source>/x</source>", "<coverage>", "</coverage>")]
    [InlineData("<source>/x</source><class filename=\"&#65;\"/>", "<coverage>", "</coverage>")]
    [InlineData("x<!-- -->", "<coverage><source>", "</source></coverage>")]
    [InlineData("<package name=\"p\"/>", "<coverage>", "</coverage>")]
    [InlineData(" a=\"\"", "<coverage", "/>")]
    [InlineData("&", "<coverage a=\"", "\"/>")]
    [InlineData("<", "<coverage>", "")]
    [InlineData("<!--", "<coverage>", "")]
    [InlineData("<![CDATA[", "<coverage>", "")]
    [InlineData("<?", "", "")]
    [InlineData("<!DOCTYPE a [", "", "")]
    [InlineData("(", "<coverage><class filename=\"a\"><lines><line number=\"1\" branch=\"true\" condition-coverage=\"", "\"/></lines></class></coverage>")]
    public void A_hostile_report_takes_no_long_time(string piece, string start, string end) => Bounded.Run(() =>
    {
        try
        {
            Read(start + Bounded.Repeat(piece) + end);
        }
        catch (Exception e) when (e is ReportParseException or NotCoverageReportException)
        {
            // Either is a good answer.
        }
        return true;
    });

    [Fact]
    public void Elements_nested_too_deep_are_no_coverage_report()
    {
        Assert.Throws<NotCoverageReportException>(() => Read(string.Concat(Enumerable.Repeat("<coverage>", 1000))));
        Assert.Empty(Read($"<coverage>{string.Concat(Enumerable.Repeat("<a>", 30))}{string.Concat(Enumerable.Repeat("</a>", 30))}</coverage>").Files);
    }

    /// <summary>Of a report with thousands of sources and of files, each file is looked for in the first of them only.</summary>
    [Fact]
    public void The_disk_is_not_asked_for_every_file_in_every_source()
    {
        var asked = 0;
        var context = new ParseContext("/w", ["/w"], _ => { asked++; return false; }, PathRules.Posix);
        var xml = new StringBuilder("<coverage>");
        for (var i = 0; i < 1000; i++) xml.Append(CultureInfo.InvariantCulture, $"<source>/s{i}</source>");
        for (var i = 0; i < 100; i++) xml.Append(CultureInfo.InvariantCulture, $"<class filename=\"f{i}.cs\"/>");
        Cobertura.Parse(xml.Append("</coverage>").ToString(), context);
        Assert.InRange(asked, 100 * 20, 100 * 200);
    }

    [Fact]
    public void Reading_stops_when_it_is_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var classes = 0;
        var context = new ParseContext("/w", ["/w"], _ =>
        {
            if (++classes == 3) cancellation.Cancel();
            return true;
        }, PathRules.Posix);
        var xml = Report(string.Concat(Enumerable.Range(0, 1000).Select(i => Class($"/w/{i}.cs", Line(1, 1)))));

        Assert.ThrowsAny<OperationCanceledException>(() => Cobertura.Parse(xml, context, cancellation.Token));

        Assert.Equal(3, classes);
        Assert.ThrowsAny<OperationCanceledException>(() => Cobertura.Parse(xml, Context, cancellation.Token));
    }

    private static ParsedReport Read(string xml) => Cobertura.Parse(xml, Context);

    private static FileCoverage OneFile(string classes) => Assert.Single(Read(Report(classes, "/w")).Files);

    private static string Report(string classes, params string[] sources) =>
        $"<coverage><sources>{string.Concat(sources.Select(source => $"<source>{source}</source>"))}</sources>"
        + $"""<packages><package name="P"><classes>{classes}</classes></package></packages></coverage>""";

    private static string Class(string file, string lines, string methods = "") =>
        $"""<class name="C" filename="{file}"><methods>{methods}</methods><lines>{lines}</lines></class>""";

    private static string Line(int number, int hits) => $"""<line number="{number}" hits="{hits}"/>""";
}
