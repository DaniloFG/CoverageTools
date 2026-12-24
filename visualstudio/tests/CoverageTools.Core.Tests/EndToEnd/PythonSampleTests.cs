using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.EndToEnd;

/// <summary>
/// In <c>calc.py</c>, add is lines 1 and 2, and divide 5 to 8, with a <c>raise</c> on 7 that no test reaches. <c>test_calc.py</c> calls the first, and
/// <c>test_other.py</c> the second.
/// </summary>
[Collection(EndToEnd.Name)]
public sealed class PythonSampleTests
{
    private const string Python = @"^\S+[\\/]\.venv[\\/](bin|Scripts)[\\/]python(\.exe)? -m ";

    [Fact]
    public async Task Pytest_with_pytest_cov()
    {
        using var project = new RealProject("python-pytest");
        await project.OpenAsync();
        Assert.Equal(AdapterId.Python, project.Project.Adapter);
        await project.RunWellAsync();
        Assert.Matches(Python + @"pytest --cov --cov-report=xml:\S+[\\/]coverage\.xml$", Assert.Single(project.Commands));
        AssertAllButRaise(project, "calc.py");
        // As in a terminal, where --cov alone measures the tests, too.
        Assert.Equal(["calc.py", "tests/test_calc.py", "tests/test_other.py"], project.Covered);

        project.Engine.Clear();
        await project.RunWellAsync("tests/test_calc.py");
        Assert.Matches(@" -m pytest --cov --cov-report=xml:\S+ tests[\\/]test_calc\.py$", Assert.Single(project.Commands));
        project.AssertLines("calc.py", covered: [1, 2, 5], uncovered: [6, 7, 8]);
        await project.RunWellAsync("tests/test_other.py");
        AssertAllButRaise(project, "calc.py");
    }

    [Fact]
    public async Task Pytest_with_a_source_in_its_configuration_keeps_it()
    {
        using var project = new RealProject("python-pytest-configured");
        await project.OpenAsync();
        await project.RunWellAsync();
        Assert.Matches(Python + @"pytest --cov-report=xml:\S+[\\/]coverage\.xml$", Assert.Single(project.Commands));
        // The module that nothing imports is in it, as in a terminal.
        Assert.Equal(["pkg/__init__.py", "pkg/calc.py", "pkg/unused.py"], project.Covered);
        project.AssertLines("pkg/unused.py", covered: [], uncovered: [1, 2]);
        AssertAllButRaise(project, "pkg/calc.py");
    }

    [Fact]
    public async Task Pytest_with_only_coverage()
    {
        using var project = new RealProject("python-pytest-plain");
        var settings = Settings.Default with { PythonExtraArgs = ["-p", "no:cacheprovider"] };
        await project.OpenAsync(EngineSettings.Default with { Settings = settings });
        await project.RunWellAsync();
        AssertCoverageRun(project.Commands, @"pytest -p no:cacheprovider");
        AssertAllButRaise(project, "calc.py");

        project.Engine.Clear();
        await project.RunWellAsync("tests/test_other.py");
        AssertCoverageRun(project.Commands, @"pytest -p no:cacheprovider tests[\\/]test_other\.py");
        project.AssertLines("calc.py", covered: [1, 5, 6, 8], uncovered: [2, 7]);
        await project.RunWellAsync("tests/test_calc.py");
        AssertAllButRaise(project, "calc.py");
    }

    [Fact]
    public async Task Unittest_with_only_coverage()
    {
        using var project = new RealProject("python-unittest");
        await project.OpenAsync();
        await project.RunWellAsync();
        AssertCoverageRun(project.Commands, "unittest discover");
        AssertAllButRaise(project, "calc.py");

        project.Engine.Clear();
        await project.RunWellAsync("tests/test_calc.py");
        AssertCoverageRun(project.Commands, @"unittest tests[\\/]test_calc\.py");
        project.AssertLines("calc.py", covered: [1, 2, 5], uncovered: [6, 7, 8]);

        project.Engine.Clear();
        await project.RunWellAsync("tests");
        AssertCoverageRun(project.Commands, "unittest discover -s tests");
        AssertAllButRaise(project, "calc.py");
    }

    [Fact]
    public async Task Files_of_the_project_with_the_names_of_modules_are_not_taken_for_them()
    {
        using var project = new RealProject();
        project.Write("json.py", "raise ImportError(\"decoy json\")\n");
        project.Write("pytest.py", "raise ImportError(\"decoy pytest\")\n");
        project.Write("pytest_cov/__init__.py", "");
        project.Write("test_x.py", "def test_x():\n    pass\n");
        // Its environment has coverage only.
        var settings = Settings.Default with { PythonInterpreter = RealProject.PythonOf("python-unittest") };
        await project.OpenAsync(EngineSettings.Default with { Settings = settings });
        await project.RunAsync();
        AssertCoverageRun(project.Commands, "unittest discover");
    }

    private static void AssertAllButRaise(RealProject project, string file) => project.AssertLines(file, covered: [1, 2, 5, 6, 8], uncovered: [7]);

    private static void AssertCoverageRun(string[] commands, string module) => Assert.Collection(
        commands,
        command => Assert.Matches(Python + @"coverage run --data-file=\S+[\\/]\.coverage -m " + module + "$", command),
        command => Assert.Matches(Python + @"coverage combine --data-file=\S+[\\/]\.coverage$", command),
        command => Assert.Matches(Python + @"coverage xml --data-file=\S+[\\/]\.coverage -o \S+[\\/]coverage\.xml$", command));
}
