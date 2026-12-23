using System.Diagnostics;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Adapters;

public class PythonAdapterTests
{
    private const string Pytest = "-m pytest --cov --cov-report=xml:/golden-tmp/coverage.xml";
    private const string Unittest = "-m coverage run --data-file=/golden-tmp/.coverage -m unittest";
    private const string UnittestAgain = "-m coverage run --append --data-file=/golden-tmp/.coverage -m unittest";
    private const string Combine = "-m coverage combine --data-file=/golden-tmp/.coverage";
    private const string Xml = "-m coverage xml --data-file=/golden-tmp/.coverage -o /golden-tmp/coverage.xml";

    private const string All = """{"pytest": true, "pytest_cov": true, "coverage": true}""";
    private const string PytestAndCoverage = """{"pytest": true, "pytest_cov": false, "coverage": true}""";
    private const string CoverageOnly = """{"pytest": false, "pytest_cov": false, "coverage": true}""";

    /// <summary>A project whose interpreter has these tools; nothing else can be started.</summary>
    private static AdapterBench Bench(string installed = All, string interpreter = "python3", PathRules? rules = null) =>
        new(new PythonAdapter(), rules) { ["app/tests/test_a.py"] = "", Answer = command => command == interpreter ? installed : null };

    /// <summary>The arguments of each step, all of which are run by the same interpreter.</summary>
    private static string[] ArgumentsOf(RunPlan plan)
    {
        Assert.Single(plan.Steps.Select(step => step.Command).Distinct());
        return plan.Steps.Select(step => string.Join(" ", step.Arguments)).ToArray();
    }

    [Fact]
    public void Makes_a_project_of_a_folder_with_tests()
    {
        var bench = Bench();
        bench["app/tox.ini"] = "";
        bench["app/setup.cfg"] = "";
        Assert.Equal(
            new Project
            {
                Key = "project:/golden-root/app",
                Adapter = AdapterId.Python,
                Directory = "/golden-root/app",
                DefiningFile = "/golden-root/app/setup.cfg",
                Name = "app",
                SupportsPartial = true,
            },
            bench.Detect());

        foreach (var marker in new[] { "setup.py", "pyproject.toml" })
        {
            bench[$"app/{marker}"] = "";
            Assert.Equal($"/golden-root/app/{marker}", bench.Detect()!.DefiningFile);
        }
        Assert.Null(Bench().Detect()!.DefiningFile);
    }

    [Theory]
    [InlineData("test_a.py", true)]
    [InlineData("pkg/deep/a_test.py", true)]
    [InlineData("a.py", false)]
    [InlineData("test_a.txt", false)]
    [InlineData(".venv/lib/site-packages/x/test_x.py", false)]
    [InlineData("node_modules/x/test_x.py", false)]
    public void Detects_only_where_the_project_has_tests_of_its_own(string file, bool expected)
    {
        var bench = new AdapterBench(new PythonAdapter()) { ["app/pyproject.toml"] = "", [$"app/{file}"] = "" };
        Assert.Equal(expected, bench.Detect() is not null);
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"C:\work\my app", "my app")]
    public void Names_a_project_after_its_folder(string directory, string expected)
    {
        var files = new MemoryReader(directory[0] == '/' ? PathRules.Posix : PathRules.Windows, directory);
        files.Write("test_a.py", "");
        Assert.Equal(expected, new PythonAdapter().Detect(directory, files)!.Name);
    }

    [Theory]
    [InlineData("tests/test_calc.py", true)]
    [InlineData("calc_test.py", true)]
    [InlineData("test_.py", true)]
    [InlineData("_test.py", true)]
    [InlineData("..shared/test_calc.py", true)]
    [InlineData("calc.py", false)]
    [InlineData("tests/conftest.py", false)]
    [InlineData("test_calc.txt", false)]
    [InlineData("testcalc.py", false)]
    [InlineData("test_calc.py/readme.md", false)]
    [InlineData("../elsewhere/test_calc.py", false)]
    [InlineData(".", false)]
    [InlineData(".venv/lib/test_x.py", false)]
    [InlineData("venv/test_x.py", false)]
    [InlineData(".tox/lib/test_x.py", false)]
    [InlineData(".nox/lib/test_x.py", false)]
    [InlineData(".conda/lib/test_x.py", false)]
    [InlineData("lib/site-packages/test_x.py", false)]
    [InlineData("__pycache__/test_x.py", false)]
    [InlineData("bin/test_x.py", false)]
    [InlineData("obj/test_x.py", false)]
    [InlineData("node_modules/test_x.py", false)]
    public void Knows_its_test_files(string path, bool expected)
    {
        Assert.Equal(expected, Bench().IsTestFile($"app/{path}"));
        Assert.Equal(expected, Bench(rules: PathRules.Windows).IsTestFile($"app/{path}"));
    }

    [Fact]
    public void Takes_the_interpreter_of_the_settings_then_that_of_the_project_then_the_usual_one()
    {
        var files = new MemoryReader(PathRules.Posix);
        string Interpreter(string setting = "") => PythonAdapter.InterpreterOf(files.Root, Settings.Default with { PythonInterpreter = setting }, files);

        Assert.Equal("python3", Interpreter());
        files.Write(".venv/Scripts/python.exe", "");
        Assert.Equal("python3", Interpreter());
        files.Write("venv/bin/python", "");
        Assert.Equal("/golden-root/venv/bin/python", Interpreter());
        files.Write(".venv/bin/python", "");
        Assert.Equal("/golden-root/.venv/bin/python", Interpreter(" \t"));
        Assert.Equal("/opt/py/bin/python", Interpreter(" /opt/py/bin/python\n"));
    }

    /// <summary><c>python</c> and <c>python3</c> may be there only to open the Store, so the launcher comes first.</summary>
    [Fact]
    public void Takes_the_interpreter_where_Windows_has_it()
    {
        var files = new MemoryReader(PathRules.Windows);
        string Interpreter() => PythonAdapter.InterpreterOf(files.Root, Settings.Default, files);

        files.Write(".venv/bin/python", "");
        Assert.Equal("py", Interpreter());
        files.Write("venv/Scripts/python.exe", "");
        Assert.Equal(@"C:\golden-root\venv\Scripts\python.exe", Interpreter());
    }

    [Theory]
    [InlineData(All, new[] { Pytest })]
    [InlineData(PytestAndCoverage, new[] { "-m coverage run --data-file=/golden-tmp/.coverage -m pytest", Combine, Xml })]
    [InlineData(CoverageOnly, new[] { $"{Unittest} discover", Combine, Xml })]
    public async Task Runs_the_tools_the_interpreter_has(string installed, string[] expected)
    {
        var bench = Bench(installed);
        var plan = await bench.Plan();
        Assert.Equal(expected, ArgumentsOf(plan));
        Assert.All(plan.Steps, step =>
        {
            Assert.Equal(("python3", "/golden-root/app", false), (step.Command, step.WorkingDirectory, step.Shell));
            Assert.Equal("COVERAGE_FILE=/golden-tmp/.coverage", AdapterBench.VariablesOf(step));
            // There is something to combine only when the project asks for "parallel" files.
            Assert.Equal(step.Arguments.Contains("combine"), step.IgnoreFailure);
        });
        Assert.Equal(("/golden-tmp", false), (plan.ReportSearchDirectory, plan.UnionReports));
        Assert.Equal("The Python tests did not produce a coverage report. Check the test output in the \"Coverage Tools\" output channel.", plan.Hint);
    }

    [Theory]
    [InlineData("""{"pytest": true, "pytest_cov": false, "coverage": false}""")]
    [InlineData("""{"pytest": false, "pytest_cov": true, "coverage": false}""")]
    public async Task Says_what_to_install_when_there_is_no_tool(string installed)
    {
        var plan = await Bench(installed).Plan();
        Assert.Empty(plan.Steps);
        Assert.Equal("/golden-tmp", plan.ReportSearchDirectory);
        Assert.Equal("No coverage tool found in this project's Python environment. Install \"coverage\" or \"pytest-cov\".", plan.Hint);
    }

    /// <summary>
    /// With <c>-c</c> the folder of the project comes first where Python looks for modules, so its own <c>json.py</c> or <c>coverage</c> folder would
    /// break the question or pass for an installed tool.
    /// </summary>
    [Fact]
    public async Task Asks_the_interpreter_for_tools_that_are_installed()
    {
        var bench = Bench();
        await bench.Plan();
        var question = Assert.Single(bench.Asked);
        Assert.Equal(("python3", "/golden-root/app", "-c"), (question.Command, question.WorkingDirectory, question.Arguments[0]));
        Assert.StartsWith("import sys; sys.path[:] = [p for p in sys.path if p != '']; import ", question.Arguments[1]);
        // Whatever starts the interpreter on Windows would have to quote it.
        Assert.DoesNotContain("\"", question.Arguments[1]);
    }

    [Theory]
    [InlineData("a warning\n" + All, true)]
    [InlineData("{odd}\r\n  " + All + "  \r\n\r\n", true)]
    [InlineData(All + "\n{\"pytest_cov\": 1}\n[\"pytest_cov\"]\n{ pytest_cov\n", true)]
    [InlineData("""{"coverage":true,"more":[],"pytest_cov":true,"pytest":true}""", true)]
    [InlineData("""{"pytest": true, "coverage": true}""", false)]
    [InlineData("""{"pytest": true, "pytest_cov": "true", "coverage": true}""", false)]
    [InlineData("""[{"pytest": true, "pytest_cov": true, "coverage": true}]""", false)]
    [InlineData("Traceback: something", false)]
    [InlineData("null", false)]
    [InlineData("", false)]
    public async Task Finds_the_answer_in_what_the_interpreter_prints(string output, bool understood)
    {
        var bench = Bench(output);
        bench.ExitCode = 1;
        bench.Settings = Settings.Default with { PythonInterpreter = "python3" };
        Assert.Equal(understood ? 1 : 0, (await bench.Plan()).Steps.Count);
    }

    [Fact]
    public async Task Takes_the_last_answer()
    {
        Assert.Equal([Pytest], ArgumentsOf(await Bench($"{CoverageOnly}\n{All}\n").Plan()));
        Assert.Equal([$"{Unittest} discover", Combine, Xml], ArgumentsOf(await Bench($"{All}\n{CoverageOnly}\n").Plan()));
    }

    [Theory]
    [InlineData(false, "python3", "python3")]
    [InlineData(false, "python", "python3 python")]
    [InlineData(true, "py", "py")]
    [InlineData(true, "python", "py python")]
    [InlineData(true, "python3", "py python python3")]
    public async Task Tries_the_usual_interpreters_one_after_the_other(bool windows, string working, string asked)
    {
        var bench = Bench(interpreter: working, rules: windows ? PathRules.Windows : PathRules.Posix);
        Assert.Equal(working, Assert.Single((await bench.Plan()).Steps).Command);
        Assert.Equal(asked, string.Join(" ", bench.Asked.Select(command => command.Command)));
    }

    [Fact]
    public async Task Says_which_interpreter_cannot_be_run()
    {
        var bench = Bench(interpreter: "none");
        var plan = await bench.Plan();
        Assert.Empty(plan.Steps);
        Assert.Equal(
            "Could not run the Python interpreter \"python3\". "
            + "Set \"coverageTools.python.interpreter\" to the interpreter of this project's environment.",
            plan.Hint);
        Assert.Equal(["python3", "python"], bench.Asked.Select(command => command.Command));

        // One that was chosen is not replaced by another.
        bench.Settings = Settings.Default with { PythonInterpreter = "/gone/python" };
        Assert.Contains("\"/gone/python\"", (await bench.Plan()).Hint);
        Assert.Equal(3, bench.Asked.Count);
    }

    [Fact]
    public async Task Asks_no_other_interpreter_once_the_run_is_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var bench = Bench();
        var asked = 0;
        var context = new PlanContext
        {
            TempDirectory = bench.TempDirectory, C8Bin = "", Files = bench.Files, Settings = bench.Settings,
            Probe = (_, token) =>
            {
                Assert.Equal(cancellation.Token, token);
                asked++;
                cancellation.Cancel();
                return Task.FromResult(new ProbeResult(null, ""));
            },
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new PythonAdapter().PlanAsync(bench.Detect()!, RunTarget.Full, context, cancellation.Token));
        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task Puts_what_is_selected_after_the_arguments_of_the_settings()
    {
        var settings = Settings.Default with { PythonExtraArgs = ["-x", "-p", "no:cacheprovider"] };
        string[] selection = ["app/tests/test_b.py", "app/tests/test_a.py", "app"];
        const string expected = "-x -p no:cacheprovider tests/test_b.py tests/test_a.py .";

        var pytest = Bench();
        pytest.Settings = settings;
        Assert.Equal([$"{Pytest} {expected}"], ArgumentsOf(await pytest.Plan(selection)));

        var coverage = Bench(PytestAndCoverage);
        coverage.Settings = settings;
        Assert.Equal($"-m coverage run --data-file=/golden-tmp/.coverage -m pytest {expected}", ArgumentsOf(await coverage.Plan(selection))[0]);

        var windows = Bench(interpreter: "py", rules: PathRules.Windows);
        Assert.Equal(@"tests\test_a.py", Assert.Single((await windows.Plan("app/tests/test_a.py")).Steps).Arguments[^1]);
    }

    [Theory]
    [InlineData("app/tests/test_a.py", "-v tests/test_a.py")]
    [InlineData("app/tests/TEST_A.PY", "-v tests/TEST_A.PY")]
    [InlineData("app/tests", "discover -v -s tests")]
    [InlineData("app", "discover -v -s .")]
    public async Task Runs_a_selection_with_unittest(string selected, string expected)
    {
        var bench = Bench(CoverageOnly);
        bench.Settings = Settings.Default with { PythonExtraArgs = ["-v"] };
        Assert.Equal([$"{Unittest} {expected}", Combine, Xml], ArgumentsOf(await bench.Plan(selected)));
    }

    [Theory]
    [InlineData(new[] { "a", "b/test_x.py", "c" }, new[] { "b/test_x.py", "discover -s a", "discover -s c" })]
    [InlineData(new[] { "b/test_x.py", "a", "a/test_y.py", "test_z.py" }, new[] { "b/test_x.py test_z.py", "discover -s a" })]
    [InlineData(
        new[] { "tests/test_a.py", "tests", "tests/unit", "other/test_b.py", "other/test_b.py", "tests" }, new[] { "other/test_b.py", "discover -s tests" })]
    [InlineData(new[] { "..data", "..data/x", "tests", "tests2/deep/er" }, new[] { "discover -s ..data", "discover -s tests", "discover -s tests2/deep/er" })]
    public async Task Runs_each_folder_of_a_selection_once_with_unittest(string[] selected, string[] expected)
    {
        var plan = await Bench(CoverageOnly).Plan(selected.Select(path => $"app/{path}").ToArray());
        Assert.Equal([.. expected.Select(run => $"{UnittestAgain} {run}"), Combine, Xml], ArgumentsOf(plan));
    }

    [Fact]
    public async Task Runs_a_folder_once_however_Windows_spells_it()
    {
        var bench = Bench(CoverageOnly, "py", PathRules.Windows);
        var plan = await bench.Plan("app/tests", "app/TESTS", "app/Tests/test_a.py", "app/tests/");
        Assert.Equal(["discover", "-s", "tests"], plan.Steps[0].Arguments.Skip(6));
        Assert.Equal(3, plan.Steps.Count);
    }

    [Fact]
    public async Task Leaves_the_coverage_to_a_configuration_that_turns_it_on()
    {
        var bench = Bench();
        bench["pytest.ini"] = "[pytest]\naddopts = --cov=pkg\n";
        Assert.Equal(["-m pytest --cov-report=xml:/golden-tmp/coverage.xml"], ArgumentsOf(await bench.Plan()));
        bench.WorkspaceFolder = bench.Directory;
        Assert.Equal([Pytest], ArgumentsOf(await bench.Plan()));
    }
}

public class PythonConfigurationTests
{
    private readonly MemoryReader _files = new(PathRules.Posix);

    private bool HasCoverage(string? stopAt = null) => PythonAdapter.ConfigurationHasCoverage(_files.Root, _files, stopAt);

    [Theory]
    [InlineData("pytest.ini", "[pytest]\naddopts = --cov=pkg\n", true)]
    [InlineData("pytest.ini", "[pytest]\naddopts = --cov\"", true)]
    [InlineData("pytest.ini", "[pytest]\r\naddopts = -q --cov\r\n", true)]
    [InlineData("pytest.ini", "[pytest]\naddopts = --cov-report=term --no-cov-on-fail\n", false)]
    [InlineData("pytest.ini", "[pytest]\naddopts = -q\n--covers", false)]
    // A header may be followed by either kind of comment.
    [InlineData("pytest.ini", "[pytest] ; mine\naddopts = --cov\n", true)]
    [InlineData("pytest.ini", "[pytest] # mine\naddopts = --cov\n", true)]
    [InlineData("pytest.ini", "[pytest] mine\naddopts = --cov\n", false)]
    [InlineData("setup.cfg", "[tool:pytest]\naddopts =\n  -q\n  --cov=pkg\n", true)]
    [InlineData("setup.cfg", "[flake8]\nignore = --cov\n[tool:pytest]\naddopts = -q\n", false)]
    [InlineData("tox.ini", "[testenv]\ncommands = pytest --cov\n[pytest]\naddopts = -q\n", false)]
    [InlineData("pyproject.toml", "[tool.pytest]\naddopts = [\"--cov\"]\n", true)]
    [InlineData("pyproject.toml", "[tool.pytest.ini_options]\naddopts = [\n  '-q',\n  '--cov',\n]\n", true)]
    [InlineData("pyproject.toml", "[tool.pytest.ini_options.more]\naddopts = \"--cov\"\n", false)]
    // Tables of a list begin another section, too.
    [InlineData("pyproject.toml", "[tool.pytest.ini_options]\naddopts = \"-q\"\n[[tool.poe.tasks.check.sequence]]\ncmd = \"pytest --cov\"\n", false)]
    [InlineData("pyproject.toml", "[[tool.x]]\n[tool.pytest.ini_options]\naddopts = \"--cov\"\n", true)]
    public void Looks_for_the_option_in_the_section_of_pytest(string file, string text, bool expected)
    {
        _files.Write(file, text);
        Assert.Equal(expected, HasCoverage());
    }

    /// <summary>In this order pytest takes the first file, or the first that has the section.</summary>
    [Fact]
    public void Reads_only_the_file_that_pytest_would()
    {
        Assert.False(HasCoverage());
        _files.Write("setup.cfg", "[tool:pytest]\naddopts = --cov\n");
        Assert.True(HasCoverage());
        _files.Write("tox.ini", "[tox]\n");
        Assert.True(HasCoverage());
        _files.Write("tox.ini", "[pytest]\n");
        Assert.False(HasCoverage());
        _files.Write("pyproject.toml", "[project]\nname = \"--cov\"\n");
        Assert.False(HasCoverage());
        _files.Write("pyproject.toml", "[tool.pytest.ini_options]\naddopts = \"--cov\"\n");
        Assert.True(HasCoverage());
        _files.Write(".pytest.ini", "");
        Assert.False(HasCoverage());
        _files.Write("pytest.ini", "[pytest]\naddopts = --cov\n");
        Assert.True(HasCoverage());
        _files.Write(".pytest.toml", "");
        Assert.False(HasCoverage());
        _files.Write("pytest.toml", "[pytest]\naddopts = [\"--cov\"]\n");
        Assert.True(HasCoverage());
    }

    [Fact]
    public void Looks_in_the_folders_above_up_to_the_workspace_folder()
    {
        var project = _files.At("a/b/project");
        bool Has(string? stopAt) => PythonAdapter.ConfigurationHasCoverage(project, _files, stopAt);

        _files.Write("a/pytest.ini", "[pytest]\naddopts = --cov\n");
        Assert.True(Has(null));
        Assert.True(Has(_files.Root));
        Assert.True(Has(_files.At("a") + "/"));
        Assert.False(Has(_files.At("a/b")));
        Assert.False(Has(project));
        Assert.False(Has(_files.At("elsewhere")));

        // A nearer one ends the search, unless it says nothing of pytest.
        _files.Write("a/b/project/pyproject.toml", "[project]\n");
        Assert.True(Has(null));
        _files.Write("a/b/setup.cfg", "[tool:pytest]\n");
        Assert.False(Has(null));
    }

    [Fact]
    public void Looks_no_more_than_five_folders_up_without_a_workspace_folder()
    {
        _files.Write("1/pytest.ini", "[pytest]\naddopts = --cov\n");
        Assert.True(PythonAdapter.ConfigurationHasCoverage(_files.At("1/2/3/4/5/6"), _files));
        Assert.False(PythonAdapter.ConfigurationHasCoverage(_files.At("1/2/3/4/5/6/7"), _files));
        Assert.True(PythonAdapter.ConfigurationHasCoverage(_files.At("1/2/3/4/5/6/7"), _files, _files.Root));
    }

    [Fact]
    public void Knows_the_workspace_folder_however_Windows_spells_it()
    {
        var files = new MemoryReader(PathRules.Windows);
        files.Write("pytest.ini", "[pytest]\naddopts = --cov\n");
        files.Write("a/b/test_a.py", "");
        Assert.True(PythonAdapter.ConfigurationHasCoverage(files.At("a/b"), files, files.Root.ToUpperInvariant() + "/"));
        Assert.False(PythonAdapter.ConfigurationHasCoverage(files.At("a/b"), files, files.At("A")));
    }

    /// <summary>Each of these is quadratic when blanks or marks are gone through again for every start of a match.</summary>
    [Theory]
    [InlineData("[", " ", "]")]
    [InlineData("[pytest]", " ", "x")]
    [InlineData("[pytest]\n", " #", "\u2028\n")]
    [InlineData("[pytest]\n", "\n[", "")]
    [InlineData("[pytest]\n", "[", "")]
    [InlineData("[pytest]\n", " ", "x")]
    [InlineData("[pytest]\n", "--cov-", "")]
    [InlineData("[pytest]\n", "[[]", "")]
    public void Reads_a_configuration_of_any_kind_in_one_pass(string start, string repeated, string end)
    {
        _files.Write("tox.ini", start + string.Concat(Enumerable.Repeat(repeated, 400_000 / repeated.Length)) + end);
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < 5; i++) Assert.False(HasCoverage());
        Assert.True(clock.ElapsedMilliseconds < 2000, $"{clock.ElapsedMilliseconds} ms");
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{\n")]
    [InlineData("{}\n")]
    [InlineData("{\"pytest_cov\"\n")]
    [InlineData("\r")]
    public async Task Reads_whatever_an_interpreter_prints_in_one_pass(string repeated)
    {
        var bench = new AdapterBench(new PythonAdapter()) { ["app/test_a.py"] = "" };
        bench.Answer = _ => string.Concat(Enumerable.Repeat(repeated, 400_000 / repeated.Length));
        var clock = Stopwatch.StartNew();
        Assert.Empty((await bench.Plan()).Steps);
        Assert.True(clock.ElapsedMilliseconds < 5000, $"{clock.ElapsedMilliseconds} ms");
    }
}
