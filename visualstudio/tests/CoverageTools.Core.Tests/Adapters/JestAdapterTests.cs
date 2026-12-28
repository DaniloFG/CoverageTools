using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Adapters;

public class JestAdapterTests
{
    private const string Coverage = "--coverage --coverageReporters=json --coverageDirectory=/golden-tmp";

    private static AdapterBench Bench(string package, PathRules? rules = null) => new(new JestAdapter(), rules) { ["app/package.json"] = package };

    [Fact]
    public void Makes_a_project_of_a_package()
    {
        var bench = Bench("""{"name":"the app","jest":{}}""");
        var expected = new Project
        {
            Key = "project:/golden-root/app/package.json",
            Adapter = AdapterId.Jest,
            Directory = "/golden-root/app",
            DefiningFile = "/golden-root/app/package.json",
            Name = "the app",
            SupportsPartial = true,
        };
        Assert.Equal(expected, bench.Detect());
        Assert.Equal(expected, bench.Detect("app/package.json"));
        Assert.Null(bench.Detect("."));
        Assert.Null(bench.Detect("app/app.csproj"));
    }

    [Theory]
    [InlineData("""{"jest":{}}""", true)]
    [InlineData("""{"jest":null}""", true)]
    [InlineData("""{"scripts":{"test":"jest --ci"}}""", true)]
    [InlineData("""{"scripts":{"test":"react-scripts test"}}""", true)]
    [InlineData("""{"scripts":{"test":"jest --watch"}}""", true)]
    [InlineData("""{"scripts":{"test":"vitest"}}""", false)]
    [InlineData("""{"devDependencies":{"jest":"^29.0.0"},"scripts":{"test":"node test.js"}}""", false)]
    [InlineData("""{ not json""", false)]
    public void Detects_by_the_jest_key_or_the_test_script(string package, bool expected) => Assert.Equal(expected, Bench(package).Detect() is not null);

    [Theory]
    [InlineData("js", true)]
    [InlineData("ts", true)]
    [InlineData("mjs", true)]
    [InlineData("cjs", true)]
    [InlineData("mts", true)]
    [InlineData("cts", true)]
    [InlineData("json", true)]
    [InlineData("yml", false)]
    public void Detects_by_the_configuration_file(string extension, bool expected)
    {
        var bench = Bench("{}");
        bench[$"app/jest.config.{extension}"] = "";
        Assert.Equal(expected, bench.Detect() is not null);
    }

    [Fact]
    public void Names_a_project_after_its_folder_when_the_package_has_no_name()
    {
        Assert.Equal("app", Bench("""{"name":"","jest":{}}""").Detect()!.Name);
        foreach (var rules in new[] { PathRules.Posix, PathRules.Windows })
        {
            var root = rules.IsWindows ? @"C:\" : "/";
            var files = new MemoryReader(rules, root);
            files.Write("package.json", """{"jest":{}}""");
            Assert.Equal(root, new JestAdapter().Detect(root, files)!.Name);
        }
    }

    [Fact]
    public async Task Runs_the_script_that_hands_its_arguments_to_Jest()
    {
        var bench = Bench("""{"scripts":{"test":"jest --ci"}}""");
        bench["app/yarn.lock"] = "";
        var plan = await bench.Plan();
        var step = Assert.Single(plan.Steps);
        Assert.Equal($"yarn run test {Coverage}", AdapterBench.LineOf(step));
        Assert.Equal("/golden-root/app", step.WorkingDirectory);
        Assert.Equal("CI=true", AdapterBench.VariablesOf(step));
        Assert.False(step.Shell || step.IgnoreFailure || plan.UnionReports);
        Assert.Equal("/golden-tmp", plan.ReportSearchDirectory);
        Assert.Equal("Jest did not write a coverage report. Check that the project's tests run with \"--coverage\".", plan.Hint);
    }

    [Theory]
    [InlineData("""{"test":"npm run unit","unit":"jest"}""", "npm run unit --", "CI=true")]
    [InlineData("""{"test":"npm run unit -- --ci","unit":"jest"}""", "npm run test --", "CI=true")]
    [InlineData("""{"test":"TZ=UTC NODE_ENV=test npm run unit","unit":"jest"}""", "npm run unit --", "CI=true NODE_ENV=test TZ=UTC")]
    [InlineData("""{"test":"CI=false npm run unit","unit":"jest"}""", "npm run unit --", "CI=true")]
    // A script that watches would never end: Jest itself is run.
    [InlineData("""{"test":"jest --watchAll"}""", "npx --no-install jest", "CI=true")]
    [InlineData("""{"test":"jest --watch"}""", "npx --no-install jest", "CI=true")]
    [InlineData("""{"test":"yarn unit --watch","unit":"jest"}""", "npx --no-install jest", "CI=true")]
    public async Task Finds_the_command_that_reaches_Jest(string scripts, string command, string variables)
    {
        var step = Assert.Single((await Bench($$"""{"scripts":{{scripts}}}""").Plan()).Steps);
        Assert.Equal($"{command} {Coverage}", AdapterBench.LineOf(step));
        Assert.Equal(variables, AdapterBench.VariablesOf(step));
    }

    /// <summary>The names of variables have no case on Windows, where a process given two spellings of one takes either.</summary>
    [Fact]
    public async Task Sets_CI_once_whatever_the_case_a_script_writes_it_in_on_Windows()
    {
        const string package = """{"scripts":{"test":"cross-env ci=0 npm run unit","unit":"jest"}}""";
        Assert.Equal("true", Assert.Single((await Bench(package, PathRules.Windows).Plan()).Steps[0].Environment).Value);
        Assert.Equal("CI=true ci=0", AdapterBench.VariablesOf((await Bench(package).Plan()).Steps[0]));
    }

    [Fact]
    public async Task Runs_the_program_of_the_project_without_a_script()
    {
        var bench = Bench("""{"jest":{},"scripts":{"test":"jest && eslint ."}}""");
        bench.Settings = Settings.Default with { NodeExtraArgs = ["--runInBand"] };
        Assert.Equal([$"npx --no-install jest {Coverage} --runInBand"], await bench.Lines());
        bench["app/pnpm-lock.yaml"] = "";
        Assert.Equal([$"pnpm exec jest {Coverage} --runInBand"], await bench.Lines());
    }

    [Fact]
    public async Task Runs_the_program_of_the_project_when_the_package_is_gone()
    {
        var bench = Bench("""{"scripts":{"test":"jest"}}""");
        bench.Project = bench.Detect();
        bench.Files.Remove("app/package.json");
        Assert.Equal([$"npx --no-install jest {Coverage}"], await bench.Lines());
    }

    /// <summary>With --runTestsByPath every other argument is an exact path, too, so a pattern in the script adds nothing.</summary>
    [Fact]
    public async Task Runs_exactly_the_files_that_are_selected()
    {
        var bench = Bench("""{"scripts":{"test":"jest src"}}""");
        bench["app/src/a.test.js"] = "";
        bench["app/app/[slug]/page.test.tsx"] = "";
        bench.Settings = Settings.Default with { NodeExtraArgs = ["--silent"] };
        Assert.Equal(
            [$"npm run test -- {Coverage} --silent --runTestsByPath app/[slug]/page.test.tsx src/a.test.js"],
            await bench.Lines("app/src/a.test.js", "app/app/[slug]/page.test.tsx"));
    }

    [Fact]
    public async Task Runs_the_test_files_of_a_folder()
    {
        var bench = Bench("""{"jest":{}}""");
        string[] files = ["src/deep/b.test.js", "src/deep/x/__tests__/c.js", "src/deep/util.js", "src/deep/node_modules/lib/d.test.js", "docs/readme.md"];
        foreach (var file in files) bench[$"app/{file}"] = "";
        Assert.Equal(
            [$"npx --no-install jest {Coverage} --runTestsByPath src/deep/b.test.js src/deep/x/__tests__/c.js"], await bench.Lines("app/src/deep"));

        var nothing = await bench.Plan("app/docs");
        Assert.Empty(nothing.Steps);
        Assert.Equal("/golden-tmp", nothing.ReportSearchDirectory);
        Assert.Equal("No test files were found in the selected folder.", nothing.Hint);
    }

    [Fact]
    public async Task Stops_looking_for_test_files_when_the_run_is_cancelled()
    {
        var bench = Bench("""{"jest":{}}""");
        bench["app/a.test.js"] = "";
        bench.Cancellation = new CancellationToken(canceled: true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => bench.Plan("app"));
    }

    [Fact]
    public async Task Takes_the_package_manager_of_the_workspace_folder_and_none_above_it()
    {
        var bench = Bench("""{"jest":{}}""");
        bench["yarn.lock"] = "";
        Assert.StartsWith("yarn jest", (await bench.Lines())[0]);
        bench.WorkspaceFolder = bench.Directory;
        Assert.StartsWith("npx ", (await bench.Lines())[0]);
    }

    [Theory]
    [InlineData("src/a.test.js", true)]
    [InlineData("src/a.spec.jsx", true)]
    [InlineData("a.test.mts", true)]
    [InlineData("src/__tests__/x.js", true)]
    [InlineData("..data/a.test.js", true)]
    [InlineData("src/a.js", false)]
    [InlineData("src/a.test.json", false)]
    [InlineData("node_modules/lib/a.test.js", false)]
    [InlineData("../other/a.test.js", false)]
    public void Knows_its_test_files(string path, bool expected)
    {
        Assert.Equal(expected, Bench("""{"jest":{}}""").IsTestFile($"app/{path}"));
        Assert.Equal(expected, Bench("""{"jest":{}}""", PathRules.Windows).IsTestFile($"app/{path}"));
    }

    [Fact]
    public async Task Splits_a_selection_that_is_too_long_for_one_command_line()
    {
        var names = Enumerable.Range(0, 6).Select(i => $"src/module-number-{i}.test.ts").ToArray();
        var bench = Bench("""{"scripts":{"test":"jest"}}""");
        foreach (var name in names) bench[$"app/{name}"] = "";
        bench.CommandLineLimit = 250;

        var plan = await bench.Plan("app/src");

        Assert.True(plan.Steps.Count > 1);
        Assert.True(plan.UnionReports);
        Assert.Equal(names, plan.Steps.SelectMany(step => step.Arguments.SkipWhile(argument => argument != "--runTestsByPath").Skip(1)));
        Assert.Equal(
            Enumerable.Range(1, plan.Steps.Count).Select(i => $"--coverageDirectory=/golden-tmp/part-{i}"),
            plan.Steps.Select(step => step.Arguments.Single(argument => argument.StartsWith("--coverageDirectory=", StringComparison.Ordinal))));
        Assert.All(plan.Steps, step => Assert.True(NodeShared.LineLength(new CommandCall(step.Command, step.Arguments)) <= 250));

        bench.CommandLineLimit = 100_000;
        var whole = await bench.Plan("app/src");
        Assert.Contains("--coverageDirectory=/golden-tmp", Assert.Single(whole.Steps).Arguments);
        Assert.False(whole.UnionReports);
    }
}
