using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

public class AttributionTests
{
    private static readonly PathRules Posix = PathRules.Posix;

    /// <summary>Two projects whose files are next to each other.</summary>
    private static readonly Project[] PythonAndNode =
        [WatcherProject.Of("project:/w/pyproject.toml", "/w", "python"), WatcherProject.Of("project:/w/package.json", "/w", "node")];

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

    [Fact]
    public void Projects_that_share_a_directory_are_told_apart_by_the_format()
    {
        Assert.Equal(["project:/w/package.json"], Keys("/w/coverage/lcov.info", ReportFormat.Lcov));
        Assert.Equal(["project:/w/package.json"], Keys("/w/coverage/coverage-final.json", ReportFormat.Istanbul));
        Assert.Equal(["project:/w/pyproject.toml"], Keys("/w/.coverage", ReportFormat.CoveragePy));
    }

    [Fact]
    public void A_tie_that_the_format_does_not_resolve_gives_every_project_of_it()
    {
        Assert.Equal(["project:/w/pyproject.toml", "project:/w/package.json"], Keys("/w/coverage.xml", ReportFormat.Cobertura));
        Assert.Equal(["project:/w/pyproject.toml", "project:/w/package.json"], Keys("/w/coverage.xml", null));
        Assert.Empty(Attribution.OwnersOf("/w/x/lcov.info", [WatcherProject.At("/w/a")], ReportFormat.Lcov, Posix));
    }

    [Fact]
    public void A_report_that_may_be_of_several_projects_has_a_key_for_its_format_and_the_keys_of_them_all()
    {
        var shared = Attribution.OwnerOf("/w/coverage.xml", PythonAndNode, Posix)!;
        Assert.Equal("project:/w/pyproject.toml#cobertura", shared.Key);
        Assert.Equal(["project:/w/pyproject.toml", "project:/w/package.json"], shared.Projects);

        var told = Attribution.OwnerOf("/w/coverage/lcov.info", PythonAndNode, Posix)!;
        Assert.Equal("project:/w/package.json", told.Key);
        Assert.Equal(["project:/w/package.json"], told.Projects);

        // A name that is no report's, which a glob of the user may bring.
        Assert.Equal("project:/w/pyproject.toml", Attribution.OwnerOf("/w/out/report", PythonAndNode, Posix)!.Key);
    }

    private static IEnumerable<string> Owners(string report, IReadOnlyList<Project> projects, PathRules rules) =>
        Attribution.OwnersOf(report, projects, rules: rules).Select(project => project.Directory);

    private static IEnumerable<string> Keys(string report, ReportFormat? format) =>
        Attribution.OwnersOf(report, PythonAndNode, format, Posix).Select(project => project.Key);
}
