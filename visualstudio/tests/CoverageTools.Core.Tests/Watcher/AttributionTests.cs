using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

public class AttributionTests
{
    private static readonly PathRules Posix = PathRules.Posix;

    /// <summary>Two projects whose files are next to each other.</summary>
    private static readonly Project[] PythonAndNode = [Of("python"), Of("node")];

    [Fact]
    public void A_report_belongs_to_the_nearest_project_above_it()
    {
        Project[] projects = [WatcherProject.At("/w/api/Tests"), WatcherProject.At("/w/api")];

        Assert.Equal(["/w/api/Tests"], Owners("/w/api/Tests/TestResults/g1/coverage.cobertura.xml", projects, Posix));
        Assert.Equal(["/w/api"], Owners("/w/api/coverage/lcov.info", projects, Posix));
    }

    [Fact]
    public void A_report_with_no_project_above_has_no_owner()
    {
        Assert.Empty(Owners("/w/web/coverage/lcov.info", [WatcherProject.At("/w/api")], Posix));
        Assert.Empty(Owners("/w/api2/coverage/lcov.info", [WatcherProject.At("/w/api")], Posix));
        Assert.Empty(Owners("/w/coverage/lcov.info", [], Posix));
        Assert.Null(Attribution.OwnerOf("/w/web/coverage/lcov.info", [WatcherProject.At("/w/api")], Posix));
    }

    [Fact]
    public void Windows_paths_are_attributed_whatever_their_letter_case_and_separators()
    {
        Project[] projects = [WatcherProject.At(@"C:\Work\Api"), WatcherProject.At(@"C:\Work\Api\Tests")];

        Assert.Equal([@"C:\Work\Api\Tests"], Owners(@"c:\work\api\tests\TestResults\g\coverage.cobertura.xml", projects, PathRules.Windows));
        Assert.Equal([@"C:\Work\Api"], Owners("C:/Work/API/coverage/lcov.info", projects, PathRules.Windows));
        Assert.Empty(Owners(@"C:\Work\Api2\coverage\lcov.info", projects, PathRules.Windows));
        Assert.Empty(Owners("/w/API/coverage/lcov.info", [WatcherProject.At("/w/api")], Posix));
    }

    [Fact]
    public void The_results_root_is_the_TestResults_directory_or_that_of_the_report()
    {
        Assert.Equal("/w/TestResults", Attribution.ResultsRootOf("/w/TestResults/3f2a9c1e-0b7d-4c55-9a1e-2f3b4c5d6e7f/coverage.cobertura.xml", Posix));
        Assert.Equal("/w/TestResults", Attribution.ResultsRootOf("/w/TestResults/coverage.cobertura.xml", Posix));
        Assert.Equal("/w/coverage", Attribution.ResultsRootOf("/w/coverage/lcov.info", Posix));
        Assert.Equal(@"C:\w\testresults", Attribution.ResultsRootOf(@"C:\w\testresults\g\coverage.cobertura.xml", PathRules.Windows));
    }

    [Fact]
    public void The_key_of_a_report_without_owner_has_the_results_root_and_the_signature()
    {
        Assert.Equal("unowned:/w/TestResults#A|B", Attribution.UnownedKey("/w/TestResults/g/coverage.cobertura.xml", "A|B", Posix));
        Assert.Equal("unowned:/w/coverage#", Attribution.UnownedKey("/w/coverage/lcov.info", "", Posix));
    }

    [Theory]
    [InlineData("TestResults/g1/coverage.cobertura.xml", ReportFormat.Cobertura, "dotnet")]
    [InlineData("TestResults/g1/ana_PC_2026-12-24.03_29_15.cobertura.xml", ReportFormat.Cobertura, "dotnet")]
    [InlineData("TestResults/g1/coverage.info", ReportFormat.Lcov, "dotnet")]
    [InlineData("coverage/coverage-final.json", ReportFormat.Istanbul, "node")]
    [InlineData("coverage/lcov.info", ReportFormat.Lcov, "node")]
    [InlineData("coverage/cobertura-coverage.xml", ReportFormat.Cobertura, "node")]
    [InlineData("coverage.xml", ReportFormat.Cobertura, "python")]
    [InlineData("coverage.lcov", ReportFormat.Lcov, "python")]
    [InlineData(".coverage", ReportFormat.CoveragePy, "python")]
    public void Of_the_projects_that_share_a_directory_a_report_is_of_the_one_whose_tools_give_it_that_name(string report, ReportFormat format, string owner)
    {
        foreach (var projects in new[] { All("/w"), All("/w").Reverse().ToArray() })
        {
            Assert.Equal([owner], Keys($"/w/{report}", projects, format));
            Assert.Equal([owner], Keys($"/w/{report}", projects, null));
        }
        var onWindows = @"C:\W\" + report.Replace('/', '\\').ToUpperInvariant();
        Assert.Equal([owner], Attribution.OwnersOf(onWindows, All(@"C:\w"), format, PathRules.Windows).Select(project => project.Key));
    }

    [Fact]
    public void A_report_with_another_name_is_told_by_its_format_when_that_is_one_of_a_single_ecosystem()
    {
        Assert.Equal(["node"], Keys("/w/out/unit.info", PythonAndNode, ReportFormat.Lcov));
        Assert.Equal(["node"], Keys("/w/out/unit.json", PythonAndNode, ReportFormat.Istanbul));
        Assert.Equal(["python", "node"], Keys("/w/out/unit.xml", PythonAndNode, ReportFormat.Cobertura));
        Assert.Equal(["python", "node"], Keys("/w/out/unit.xml", PythonAndNode, null));
        Assert.Equal(["python", "node", "dotnet"], Keys("/w/out/x-cobertura.xml", All("/w"), ReportFormat.Cobertura));
    }

    [Fact]
    public void A_name_of_an_ecosystem_that_has_no_project_there_says_nothing()
    {
        Project[] projects = [Of("dotnet"), Of("node")];
        Assert.Equal(["dotnet", "node"], Keys("/w/coverage.xml", projects, ReportFormat.Cobertura));
        Assert.Equal(["node"], Keys("/w/coverage.lcov", projects, ReportFormat.Lcov));
        Assert.Equal(["python", "dotnet"], Keys("/w/coverage/lcov.info", [Of("python"), Of("dotnet")], ReportFormat.Lcov));
    }

    [Fact]
    public void Two_NET_projects_in_one_directory_share_its_reports_but_not_with_the_Node_project_there()
    {
        var a = WatcherProject.Of("a", "/w", "dotnet");
        var b = WatcherProject.Of("b", "/w", "dotnet");
        const string Report = "/w/TestResults/g1/coverage.cobertura.xml";
        Assert.Equal(["a", "b"], Keys(Report, [a, b], ReportFormat.Cobertura));
        Assert.Equal(["a", "b"], Keys(Report, [a, Of("node"), b], ReportFormat.Cobertura));

        var owner = Attribution.OwnerOf(Report, [Of("node"), b, a], Posix)!;
        Assert.Equal("b#cobertura", owner.Key);
        Assert.Equal(["b", "a"], owner.Projects);
    }

    [Fact]
    public void The_name_does_not_move_a_report_away_from_the_nearest_project()
    {
        Assert.Equal(["web"], Keys("/w/web/coverage.xml", [.. All("/w"), WatcherProject.Of("web", "/w/web", "node")], ReportFormat.Cobertura));
        Assert.Empty(Keys("/w/x/lcov.info", [WatcherProject.At("/w/a")], ReportFormat.Lcov));
    }

    [Fact]
    public void A_report_that_may_be_of_several_projects_has_a_key_for_its_format_and_the_keys_of_them_all()
    {
        var shared = Attribution.OwnerOf("/w/out/unit.xml", PythonAndNode, Posix)!;
        Assert.Equal("python#cobertura", shared.Key);
        Assert.Equal(["python", "node"], shared.Projects);

        var told = Attribution.OwnerOf("/w/coverage/lcov.info", PythonAndNode, Posix)!;
        Assert.Equal("node", told.Key);
        Assert.Equal(["node"], told.Projects);

        // A name that is no report's, which a glob of the user may bring.
        Assert.Equal("python", Attribution.OwnerOf("/w/out/report", PythonAndNode, Posix)!.Key);
    }

    private static IEnumerable<string> Owners(string report, IReadOnlyList<Project> projects, PathRules rules) =>
        Attribution.OwnersOf(report, projects, rules: rules).Select(project => project.Directory);

    private static IEnumerable<string> Keys(string report, IReadOnlyList<Project> projects, ReportFormat? format) =>
        Attribution.OwnersOf(report, projects, format, Posix).Select(project => project.Key);

    private static Project Of(string ecosystem, string directory = "/w") => WatcherProject.Of(ecosystem, directory, ecosystem);

    private static Project[] All(string directory) => [Of("python", directory), Of("node", directory), Of("dotnet", directory)];
}
