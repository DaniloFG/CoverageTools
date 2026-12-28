using CoverageTools.Core.Adapters;
using Newtonsoft.Json;

namespace CoverageTools.Core.Tests.Adapters;

public class NodeGenericAdapterTests
{
    private const string C8 = "node /golden-c8/c8.js --reporter=json --reports-dir=/golden-tmp --temp-directory=/golden-tmp/v8";
    private const string Coverage = "--experimental-test-coverage --test-reporter=lcov --test-reporter-destination=/golden-tmp/lcov.info";
    private const string Reporter = "--test-reporter=spec --test-reporter-destination=stdout";

    private const string WatchHint =
        "The test script runs in watch mode, so it never finishes. Remove the watch flag or set a command for this project in \"coverageTools.commands\".";

    /// <summary>A project whose Node writes LCOV, unless it is said to be older.</summary>
    private static AdapterBench Bench(string package, PathRules? rules = null) => new(new NodeGenericAdapter(), rules)
    {
        ["app/package.json"] = package,
        Answer = command => command == "node" ? "object" : null,
    };

    private static AdapterBench Script(string script, PathRules? rules = null) =>
        Bench($$$"""{"scripts":{"test":{{{JsonConvert.ToString(script)}}}}}""", rules);

    [Fact]
    public void Makes_a_project_that_is_only_run_whole()
    {
        var bench = Bench("""{"name":"the app","scripts":{"test":"mocha"}}""");
        Assert.Equal(
            new Project
            {
                Key = "project:/golden-root/app/package.json",
                Adapter = AdapterId.NodeGeneric,
                Directory = "/golden-root/app",
                DefiningFile = "/golden-root/app/package.json",
                Name = "the app",
            },
            bench.Detect());
        Assert.False(bench.IsTestFile("app/test/a.test.js"));
        Assert.Equal("app", Script("node --test").Detect()!.Name);
        Assert.Null(Script("node --test").Detect("."));
    }

    [Theory]
    [InlineData("mocha", true)]
    [InlineData("eslint . && node run.js", true)]
    [InlineData("echo \"Error: no test specified\"", true)]
    [InlineData("echo \"Error: no test specified\" && exit 1", false)]
    [InlineData(" \t echo \"Error: no test specified\" && exit 1 \n\ufeff", false)]
    [InlineData("", false)]
    [InlineData(" \u00a0\ufeff", false)]
    [InlineData("jest", false)]
    [InlineData("vitest run", false)]
    public void Detects_a_script_of_no_other_tool(string script, bool expected) => Assert.Equal(expected, Script(script).Detect() is not null);

    [Theory]
    [InlineData("""{"jest":{},"scripts":{"test":"node t.js"}}""", false)]
    [InlineData("""{"scripts":{"build":"tsc"}}""", false)]
    [InlineData("""{"scripts":{"test":["mocha"]}}""", false)]
    [InlineData("{ not json", false)]
    public void Detects_nothing_without_a_script_of_its_own(string package, bool expected) => Assert.Equal(expected, Bench(package).Detect() is not null);

    [Fact]
    public void Detects_by_the_configuration_of_Mocha()
    {
        foreach (var extension in new[] { "js", "cjs", "mjs", "json", "jsonc", "yaml", "yml" })
        {
            var bench = Bench("{}");
            Assert.Null(bench.Detect());
            bench[$"app/.mocharc.{extension}"] = "";
            Assert.NotNull(bench.Detect());
            bench["app/vitest.config.ts"] = "";
            Assert.Null(bench.Detect());
        }
        Assert.Null(new AdapterBench(new NodeGenericAdapter()) { ["app/.mocharc.json"] = "{}" }.Detect());
    }

    [Fact]
    public async Task Runs_the_script_under_c8()
    {
        var bench = Script("eslint . && mocha");
        var plan = await bench.Plan();
        var step = Assert.Single(plan.Steps);
        Assert.Equal($"{C8} npm run test", AdapterBench.LineOf(step));
        Assert.Equal(("/golden-root/app", false, false, 0), (step.WorkingDirectory, step.Shell, step.IgnoreFailure, step.Environment.Count));
        Assert.Equal(("/golden-tmp", false), (plan.ReportSearchDirectory, plan.UnionReports));
        Assert.Equal("No coverage report was produced. Coverage for this project is collected with c8, which needs Node.js 18 or later.", plan.Hint);
        Assert.Empty(bench.Asked);

        bench.Settings = Settings.Default with { NodeExtraArgs = ["--bail"] };
        Assert.Equal([$"{C8} npm run test -- --bail"], await bench.Lines());
        bench["app/pnpm-lock.yaml"] = "";
        Assert.Equal([$"{C8} pnpm run test --bail"], await bench.Lines());
        // What is selected makes no difference.
        Assert.Equal([$"{C8} pnpm run test --bail"], await bench.Lines("app/test/a.test.js"));
    }

    [Theory]
    [InlineData("{}", "npx --no-install mocha")]
    [InlineData("""{"scripts":{"test":"echo \"Error: no test specified\" && exit 1"}}""", "npx --no-install mocha")]
    public async Task Runs_Mocha_itself_without_a_script(string package, string command)
    {
        var bench = Bench(package);
        bench["app/.mocharc.yml"] = "";
        Assert.Equal([$"{C8} {command}"], await bench.Lines());
    }

    [Theory]
    [InlineData("nyc --reporter=lcov mocha", true)]
    [InlineData("c8 node --test", true)]
    [InlineData("./node_modules/.bin/c8 --reporter=lcov mocha", true)]
    [InlineData("mocha && nyc report --reporter=lcov", true)]
    [InlineData("my-nyc-thing mocha", false)]
    [InlineData("mocha --reporter nyc-like", false)]
    [InlineData("node scripts/c8.js", false)]
    public async Task Leaves_a_script_with_a_coverage_tool_of_its_own_alone(string script, bool own)
    {
        var bench = Script(script);
        bench.Settings = Settings.Default with { NodeExtraArgs = ["--bail"] };
        var plan = await bench.Plan();
        Assert.Equal(own ? "npm run test -- --bail" : $"{C8} npm run test -- --bail", AdapterBench.LineOf(Assert.Single(plan.Steps)));
        Assert.Equal(own ? "/golden-root/app" : "/golden-tmp", plan.ReportSearchDirectory);
        if (own)
        {
            Assert.Equal(
                "The test script runs its own coverage tool but wrote no report the extension can read. Add an \"lcov\" or \"json\" reporter.", plan.Hint);
        }
    }

    [Fact]
    public async Task Runs_Mocha_itself_when_the_package_is_gone()
    {
        var bench = Script("mocha");
        bench.Project = bench.Detect();
        bench.Files.Remove("app/package.json");
        Assert.Equal([$"{C8} npx --no-install mocha"], await bench.Lines());
    }

    [Fact]
    public async Task Takes_the_package_manager_of_the_workspace_folder_and_none_above_it()
    {
        var bench = Script("mocha");
        bench["pnpm-lock.yaml"] = "";
        Assert.Equal([$"{C8} pnpm run test"], await bench.Lines());
        bench.WorkspaceFolder = bench.Directory;
        Assert.Equal([$"{C8} npm run test"], await bench.Lines());
    }

    [Theory]
    [InlineData(".yarn/releases/yarn-4.5.0.cjs", true)]
    [InlineData(".pnp.cjs", true)]
    [InlineData(".pnp.loader.mjs", true)]
    [InlineData("test/a.js", true)]
    [InlineData("src/a.test.js", true)]
    [InlineData("src/calc.js", false)]
    [InlineData("src/calc.spec.js", false)]
    [InlineData("spec/add.js", false)]
    [InlineData("lib/inspector.js", false)]
    [InlineData("src/yarn.js", false)]
    public async Task Leaves_the_files_of_Yarn_out_and_what_c8_itself_would(string path, bool expected)
    {
        const string option = "--exclude=";
        var bench = Script("mocha");
        bench["app/yarn.lock"] = "";
        var globs = (await bench.Plan()).Steps[0].Arguments
            .Where(argument => argument.StartsWith(option, StringComparison.Ordinal)).Select(argument => argument.Substring(option.Length));
        Assert.Equal(expected, new GlobSet(globs).IsMatch(path));

        bench["app/.c8rc.json"] = "{}";
        Assert.Equal([$"{C8} yarn run test"], await bench.Lines());
    }

    [Theory]
    [InlineData("mocha --watch", true)]
    [InlineData("mocha -w", true)]
    [InlineData("node --test --watch", true)]
    [InlineData("node --watch-path=src --test", true)]
    [InlineData("tsc && mocha --watch=true", true)]
    [InlineData("nyc mocha -w", true)]
    [InlineData("karma start && node report.js", true)]
    [InlineData("ng test ; karma start", true)]
    [InlineData("mocha --watch=false", false)]
    [InlineData("mocha --watched", false)]
    [InlineData("node scripts/gen.js -w && mocha", false)]
    public async Task Does_not_run_a_script_that_never_ends(string script, bool watches)
    {
        var plan = await Script(script).Plan();
        Assert.Equal(watches ? 0 : 1, plan.Steps.Count);
        if (watches) Assert.Equal(("/golden-tmp", WatchHint), (plan.ReportSearchDirectory, plan.Hint));
    }

    [Theory]
    [InlineData("karma start", " -- --single-run")]
    [InlineData("tsc && karma start karma.conf.js", " -- --single-run")]
    [InlineData("ng test", " -- --watch=false")]
    [InlineData("npx ng test --code-coverage", " -- --watch=false")]
    [InlineData("karma start --single-run", "")]
    [InlineData("karma start --singleRun", "")]
    [InlineData("karma start --no-auto-watch", "")]
    [InlineData("karma start --auto-watch=false && node report.js", "")]
    [InlineData("ng test --watch=false", "")]
    [InlineData("ng test --no-watch", "")]
    [InlineData("ng build", "")]
    [InlineData("ng", "")]
    public async Task Tells_a_tool_that_watches_by_default_to_run_once(string script, string added) =>
        Assert.Equal([$"{C8} npm run test{added}"], await Script(script).Lines());

    [Fact]
    public async Task Tells_it_to_run_once_after_the_arguments_of_the_settings()
    {
        var bench = Script("karma start");
        bench.Settings = Settings.Default with { NodeExtraArgs = ["--log-level", "warn"] };
        Assert.Equal([$"{C8} npm run test -- --log-level warn --single-run"], await bench.Lines());
    }

    [Theory]
    [InlineData("node --test", $"node --test {Coverage} {Reporter}")]
    [InlineData("node --test test/a.js", $"node --test {Coverage} {Reporter} test/a.js")]
    [InlineData("tsc && node --test dist && echo ok", $"tsc && node --test {Coverage} {Reporter} dist && echo ok")]
    [InlineData("node --test --test-reporter=dot", $"node --test {Coverage} --test-reporter-destination=stdout --test-reporter=dot")]
    [InlineData(
        "node --test --test-reporter-destination=out.txt", $"node --test {Coverage} --test-reporter=spec --test-reporter-destination=out.txt")]
    [InlineData(
        "node --test --test-reporter dot --test-reporter-destination out.txt",
        $"node --test {Coverage} --test-reporter dot --test-reporter-destination out.txt")]
    [InlineData(
        "node --test --test-reporter=dot --test-reporter=tap", $"node --test {Coverage} --test-reporter=dot --test-reporter=tap")]
    public async Task Runs_the_tests_of_Node_with_its_own_coverage(string script, string line)
    {
        var bench = Script(script);
        var plan = await bench.Plan();
        var step = Assert.Single(plan.Steps);
        Assert.Equal((line, 0, true), (step.Command, step.Arguments.Count, step.Shell));
        Assert.Equal("PATH=/golden-root/app/node_modules/.bin:/golden-root/node_modules/.bin:/node_modules/.bin:<PATH>", AdapterBench.VariablesOf(step));
        Assert.Equal("/golden-tmp", plan.ReportSearchDirectory);
        Assert.Equal("Node.js wrote no coverage report. Check that the test script runs with \"--experimental-test-coverage\".", plan.Hint);
        Assert.Equal("node -e process.stdout.write(typeof require('node:test/reporters').lcov)", AdapterBench.LineOf(Assert.Single(bench.Asked)));
        Assert.Equal("/golden-root/app", bench.Asked[0].WorkingDirectory);
    }

    [Fact]
    public async Task Runs_what_comes_before_and_after_a_script_of_Node_tests()
    {
        var bench = Bench(
            """{"scripts":{"pretest":"tsc","test":"A=1 npm run unit","posttest":"echo","preunit":1,"unit":"node --test","postunit":"echo"}}""");
        bench.Settings = Settings.Default with { NodeExtraArgs = ["a b.js"] };
        var plan = await bench.Plan();
        Assert.Equal(
            ["npm run pretest", $"node --test {Coverage} {Reporter} 'a b.js'", "npm run postunit", "npm run posttest"], plan.Steps.Select(AdapterBench.LineOf));
        Assert.StartsWith("A=1 PATH=", AdapterBench.VariablesOf(plan.Steps[1]));
        Assert.All(plan.Steps, step => Assert.Equal("/golden-root/app", step.WorkingDirectory));

        bench["app/pnpm-lock.yaml"] = "";
        Assert.Single((await bench.Plan()).Steps);
    }

    /// <summary>A process gets either of two variables that differ in case only.</summary>
    [Fact]
    public async Task Sets_the_search_path_once_on_Windows()
    {
        var step = Assert.Single((await Script("cross-env Path=x node --test", PathRules.Windows).Plan()).Steps);
        Assert.Equal(
            @"C:\golden-root\app\node_modules\.bin;C:\golden-root\node_modules\.bin;C:\node_modules\.bin;<PATH>",
            step.Environment.Single(variable => variable.Key.ToUpperInvariant() == "PATH").Value);
    }

    [Theory]
    [InlineData("node --test", "undefined")]
    [InlineData("node --test", "")]
    [InlineData("node --test", null)]
    [InlineData("node --test a && node --test b", "object")]
    [InlineData("node run.js --test", "object")]
    [InlineData("tsx --test", "object")]
    public async Task Leaves_to_c8_what_Node_itself_cannot_cover(string script, string? answer)
    {
        var bench = Script(script);
        bench.Answer = _ => answer;
        Assert.Equal([$"{C8} npm run test"], await bench.Lines());
    }

    [Theory]
    [InlineData(1, "object")]
    [InlineData(null, "object")]
    public async Task Does_not_believe_a_Node_that_failed(int? exitCode, string output)
    {
        var bench = Script("node --test");
        bench.ExitCode = exitCode;
        bench.Answer = _ => output;
        Assert.Equal([$"{C8} npm run test"], await bench.Lines());
    }
}
