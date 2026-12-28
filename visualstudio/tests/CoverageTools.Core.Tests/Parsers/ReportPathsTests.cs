using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Tests.Parsers;

public class ReportPathsTests
{
    private static readonly ParseContext InTestResults = ParserCases.Context(
        "/w/TestResults/x", ["/w"], ["/w/src/a.cs", "/w/TestResults/x/a.cs", "/w/meu código/a.cs"]);

    [Theory]
    [InlineData("/w/src/a.cs", null, "/w/src/a.cs")]
    [InlineData("src/a.cs", "/w", "/w/src/a.cs")]
    [InlineData("a.cs", null, "/w/TestResults/x/a.cs")]
    [InlineData("src/a.cs", null, "/w/src/a.cs")]
    [InlineData("/_/src/a.cs", null, "/w/src/a.cs")]
    [InlineData("meu código/a.cs", "/w", "/w/meu código/a.cs")]
    public void Finds_a_file_by_every_way_a_report_names_it(string raw, string? source, string expected) =>
        Assert.Equal(expected, ReportPaths.Resolve(raw, source is null ? [] : [source], InTestResults));

    [Fact]
    public void A_source_comes_before_the_directory_of_the_report_and_the_roots()
    {
        var context = ParserCases.Context("/w/TestResults/x", ["/w"], ["/s/a.cs", "/w/TestResults/x/a.cs", "/w/a.cs"]);
        Assert.Equal("/s/a.cs", ReportPaths.Resolve("a.cs", ["/missing", "/s"], context));
    }

    [Fact]
    public void Of_two_sources_with_the_file_the_first_wins()
    {
        var context = ParserCases.Context("/r", ["/w"], ["/s1/a.cs", "/s2/a.cs"]);
        Assert.Equal("/s1/a.cs", ReportPaths.Resolve("a.cs", ["/s1", "/s2"], context));
        Assert.Equal("/s2/a.cs", ReportPaths.Resolve("a.cs", ["/s2", "/s1"], context));
    }

    [Fact]
    public void What_follows_a_deterministic_source_is_looked_for_in_the_roots()
    {
        var context = ParserCases.Context("/r", ["/w"], ["/w/proj/src/a.cs"]);
        Assert.Equal("/w/proj/src/a.cs", ReportPaths.Resolve("src/a.cs", ["/_/proj/"], context));
    }

    [Theory]
    [InlineData("/_1/src/a.cs", null, "/w/src/a.cs")]
    [InlineData("/_12/lib/b.cs", null, "/w/lib/b.cs")]
    [InlineData("src/a.cs", "/_/", "/w/src/a.cs")]
    [InlineData("src/a.cs", "/_", "/w/src/a.cs")]
    [InlineData("lib/b.cs", "/_3/", "/w/lib/b.cs")]
    [InlineData("/_x/src/a.cs", null, null)]
    [InlineData("/_\u0661/src/a.cs", null, null)]
    [InlineData("_/src/a.cs", null, null)]
    [InlineData("/", null, null)]
    public void A_deterministic_prefix_may_have_a_number(string raw, string? source, string? expected)
    {
        var context = ParserCases.Context("/r", ["/w"], ["/w/src/a.cs", "/w/lib/b.cs"]);
        Assert.Equal(expected, ReportPaths.Resolve(raw, source is null ? [] : [source], context));
    }

    [Theory]
    [InlineData(@"\_2\lib\b.cs", null)]
    [InlineData(@"lib\b.cs", "/_1/")]
    public void On_Windows_a_deterministic_prefix_may_have_backslashes(string raw, string? source)
    {
        var context = ParserCases.Context(@"C:\r", [@"C:\w"], [@"C:\w\lib\b.cs"], PathRules.Windows);
        Assert.Equal(@"C:\w\lib\b.cs", ReportPaths.Resolve(raw, source is null ? [] : [source], context));
    }

    [Fact]
    public void Of_two_roots_with_the_file_the_one_that_holds_the_report_wins()
    {
        var context = ParserCases.Context("/b/coverage", ["/a", "/b"], ["/a/src/calc.js", "/b/src/calc.js"]);
        Assert.Equal("/b/src/calc.js", ReportPaths.Resolve("src/calc.js", [], context));
    }

    [Theory]
    [InlineData("src/a.js", "/w/packages/app/src/a.js")]
    [InlineData("only-here.js", "/w/packages/app/only-here.js")]
    [InlineData("top.js", "/w/top.js")]
    public void Below_a_root_the_project_of_the_report_comes_first_and_then_what_is_above_it(string raw, string expected)
    {
        var context = ParserCases.Context(
            "/w/packages/app/coverage", ["/w"],
            ["/w/src/a.js", "/w/packages/app/src/a.js", "/w/packages/app/only-here.js", "/w/top.js"]);
        Assert.Equal(expected, ReportPaths.Resolve(raw, [], context));
    }

    [Fact]
    public void The_way_up_ends_at_the_innermost_root_that_holds_the_report()
    {
        var context = ParserCases.Context("/w/inner/coverage", ["/other", "/w/inner", "/w"], ["/w/x.js", "/other/x.js"]);
        Assert.Equal("/other/x.js", ReportPaths.Resolve("x.js", [], context));
    }

    [Fact]
    public void Outside_the_roots_the_first_root_that_has_the_file_wins()
    {
        var context = ParserCases.Context("/tmp/run-1/coverage", ["/b", "/a"], ["/a/src/calc.js", "/b/src/calc.js"]);
        Assert.Equal("/b/src/calc.js", ReportPaths.Resolve("src/calc.js", [], context));

        var deep = ParserCases.Context("/1/2/3/4/5/6/7/8/9/10", ["/a"], ["/src/calc.js", "/a/src/calc.js"]);
        Assert.Equal("/a/src/calc.js", ReportPaths.Resolve("src/calc.js", [], deep));
    }

    [Fact]
    public void Outside_the_roots_what_is_above_the_report_comes_last()
    {
        var context = ParserCases.Context("/tmp/run-1/cov", ["/w"], ["/tmp/src/a.js", "/w/src/a.js", "/tmp/run-1/only-up.js"]);
        Assert.Equal("/w/src/a.js", ReportPaths.Resolve("src/a.js", [], context));
        Assert.Equal("/tmp/run-1/only-up.js", ReportPaths.Resolve("only-up.js", [], context));
    }

    [Fact]
    public void What_follows_a_deterministic_prefix_is_looked_for_above_the_report_before_the_roots()
    {
        var context = ParserCases.Context("/b/proj/TestResults/x", ["/a", "/b"], ["/a/src/a.cs", "/b/proj/src/a.cs"]);
        Assert.Equal("/b/proj/src/a.cs", ReportPaths.Resolve("/_/src/a.cs", [], context));
    }

    [Theory]
    [InlineData(@"d:\b\coverage", "src/calc.js", @"D:\b\src\calc.js")]
    [InlineData(@"D:\b\pkg\coverage", @"src\calc.js", @"D:\b\pkg\src\calc.js")]
    [InlineData(@"D:\B\coverage", "src/calc.js", @"D:\B\src\calc.js")]
    public void On_Windows_the_root_that_holds_the_report_is_known_whatever_its_case(string directory, string raw, string expected)
    {
        var context = ParserCases.Context(
            directory, [@"C:\a", @"D:\b"],
            [@"C:\a\src\calc.js", @"D:\b\src\calc.js", @"D:\B\src\calc.js", @"D:\b\pkg\src\calc.js"], PathRules.Windows);
        Assert.Equal(expected, ReportPaths.Resolve(raw, [], context));
    }

    [Fact]
    public void On_Windows_the_way_up_ends_at_the_root_whatever_its_case()
    {
        var context = ParserCases.Context(@"D:\B\coverage", [@"C:\a", @"D:\b"], [@"C:\a\x.js", @"D:\x.js"], PathRules.Windows);
        Assert.Equal(@"C:\a\x.js", ReportPaths.Resolve("x.js", [], context));
    }

    [Theory]
    [InlineData("src/missing.cs", "/w")]
    [InlineData("/elsewhere/missing.cs", null)]
    [InlineData("/_/missing.cs", null)]
    [InlineData("", null)]
    public void A_path_that_exists_nowhere_leads_to_nothing(string raw, string? source) =>
        Assert.Null(ReportPaths.Resolve(raw, source is null ? [] : [source], InTestResults));

    [Theory]
    [InlineData(@"c:\w\src\a.cs", @"C:\w")]
    [InlineData("src/a.cs", @"c:\w")]
    [InlineData("/_/src/a.cs", null)]
    [InlineData("C:/w/src/a.cs", null)]
    public void On_Windows_separators_and_the_case_of_the_drive_do_not_matter(string raw, string? source)
    {
        var context = ParserCases.Context(@"C:\w\TestResults", [@"C:\w"], [@"C:\w\src\a.cs"], PathRules.Windows);
        Assert.Equal(@"C:\w\src\a.cs", ReportPaths.Resolve(raw, source is null ? [] : [source], context));
    }

    /// <summary>A path of a container, "/src/a.cs", is on the drive of the report: not on the one the process happens to be on.</summary>
    [Fact]
    public void On_Windows_an_absolute_path_without_a_drive_is_on_the_drive_of_the_report()
    {
        var context = ParserCases.Context(@"D:\app\coverage", [@"D:\app"], [@"D:\app\src\a.cs"], PathRules.Windows);
        Assert.Equal(@"D:\app\src\a.cs", ReportPaths.Resolve("/app/src/a.cs", [], context));
    }

    /// <summary>Inside a root, what is above the report comes before the root; outside, after it.</summary>
    [Theory]
    [InlineData(false, "/w", "/w/..x/coverage", "/w/..x/src/a.js", "/w/src/a.js")]
    [InlineData(true, @"C:\w", @"C:\w\..x\coverage", @"C:\w\..x\src\a.js", @"C:\w\src\a.js")]
    [InlineData(false, "/w/app", "/w", "/w/app/src/a.js", "/src/a.js")]
    [InlineData(true, @"C:\w\app", @"C:\w", @"C:\w\app\src\a.js", @"C:\src\a.js")]
    [InlineData(false, "/w/app", "/w/x", "/w/app/src/a.js", "/w/src/a.js")]
    [InlineData(true, @"C:\w\app", @"C:\w\x", @"C:\w\app\src\a.js", @"C:\w\src\a.js")]
    [InlineData(false, "/w/app", "/w/app2", "/w/app/src/a.js", "/w/src/a.js")]
    [InlineData(false, "/w/", "/w/x/coverage", "/w/x/src/a.js", "/w/src/a.js")]
    [InlineData(true, @"C:\", @"C:\x\coverage", @"C:\x\src\a.js", @"C:\src\a.js")]
    public void Where_a_report_is_decides_the_order(bool windows, string root, string directory, string expected, string other)
    {
        var context = ParserCases.Context(directory, [root], [expected, other], windows ? PathRules.Windows : PathRules.Posix);
        Assert.Equal(expected, ReportPaths.Resolve("src/a.js", [], context));
    }

    [Fact]
    public void Asks_only_for_normalized_absolute_paths_and_for_none_twice()
    {
        var asked = new List<string>();
        var context = new ParseContext(
            "/w/a/coverage/", ["/w/", "/w", "/other/./x"], path => { asked.Add(path); return false; }, PathRules.Posix);

        Assert.Null(ReportPaths.Resolve("./src//a.js", ["../lib/"], context));

        Assert.Equal(["/w/a/lib/src/a.js", "/w/a/coverage/src/a.js", "/w/a/src/a.js", "/w/src/a.js", "/other/x/src/a.js"], asked);
    }
}
