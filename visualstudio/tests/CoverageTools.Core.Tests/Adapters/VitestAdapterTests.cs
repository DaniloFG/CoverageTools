using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Tests.Adapters;

public class VitestAdapterTests
{
    private const string Coverage =
        "--coverage --coverage.reporter=json --coverage.reportsDirectory=/golden-tmp --coverage.reportOnFailure";

    private static AdapterBench Bench(string package, PathRules? rules = null) => new(new VitestAdapter(), rules) { ["app/package.json"] = package };

    [Fact]
    public void Makes_a_project_of_a_package()
    {
        var expected = new Project
        {
            Key = "project:/golden-root/app/package.json",
            Adapter = AdapterId.Vitest,
            Directory = "/golden-root/app",
            DefiningFile = "/golden-root/app/package.json",
            Name = "the app",
            SupportsPartial = true,
        };
        Assert.Equal(expected, Bench("""{"name":"the app","scripts":{"test":"vitest"}}""").Detect());
        Assert.Equal("app", Bench("""{"scripts":{"test":"vitest"}}""").Detect()!.Name);
        Assert.Null(Bench("""{"scripts":{"test":"vitest"}}""").Detect("."));
    }

    [Theory]
    [InlineData("""{"scripts":{"test":"cross-env TZ=UTC vitest run"}}""", true)]
    [InlineData("""{"scripts":{"test":"npm run unit","unit":"vitest --run"}}""", true)]
    [InlineData("""{"scripts":{"test":"vitest --watch"}}""", true)]
    [InlineData("""{"scripts":{"test":"vitest benchmark"}}""", true)]
    [InlineData("""{"scripts":{"test":"vitest bench"}}""", false)]
    [InlineData("""{"scripts":{"test":"vitest bench --run"}}""", false)]
    [InlineData("""{"scripts":{"test":"jest"}}""", false)]
    [InlineData("""{"scripts":{"test":"vitest-something"}}""", false)]
    [InlineData("""{"devDependencies":{"vitest":"^4.0.0"},"scripts":{"test":"node t.js"}}""", false)]
    [InlineData("""{ not json""", false)]
    public void Detects_by_the_test_script(string package, bool expected) => Assert.Equal(expected, Bench(package).Detect() is not null);

    [Fact]
    public void Detects_by_the_configuration_file()
    {
        foreach (var extension in new[] { "ts", "mts", "cts", "js", "mjs", "cjs" })
        {
            var own = Bench("{}");
            own[$"app/vitest.config.{extension}"] = "";
            Assert.NotNull(own.Detect());

            var shared = Bench("{}");
            shared[$"app/vite.config.{extension}"] = "export default { plugins: [], build: { outDir: \"dist\" } };\n";
            Assert.Null(shared.Detect());
            shared[$"app/vite.config.{extension}"] =
                "import { defineConfig } from \"vite\";\nexport default defineConfig({\n  plugins: [],\n  test: { environment: \"jsdom\" },\n});\n";
            Assert.NotNull(shared.Detect());
        }
    }

    [Theory]
    [InlineData("export default defineConfig(() => ({ plugins: [react()], test: { globals: true } }));", true)]
    [InlineData("export default {\n  'test': {},\n};", true)]
    [InlineData("export default { build: { a: {} }, b: [1], c: d(), \"test\" : {} };", true)]
    [InlineData("export default { a: b\n  test: {} }", true)]
    [InlineData("export default { a: { b: [ { c: 1 }, ] }, test\ufeff: {} }", true)]
    [InlineData("export default { a: [{ b: { test: 1 } }], test: {} }", true)]
    [InlineData("export default mergeConfig({ base: 1 }, { test: {} })", true)]
    [InlineData("const a = [1]; export default { test: {} }", true)]
    [InlineData("export default { build: { rollupOptions: { input: { main: \"a.html\", test: \"t.html\" } } } };", false)]
    [InlineData("export default {\n  // test: { environment: \"jsdom\" },\n  plugins: [],\n};", false)]
    [InlineData("export default {\n  /* test: {} */ plugins: [],\n};", false)]
    [InlineData("export default { /*/ test: {} */ }", false)]
    [InlineData("export default { plugins: [foo({ test: true })] };", false)]
    [InlineData("export default { plugins: { a: foo({ b: { test: true } }) } };", false)]
    [InlineData("export default [{ test: true }];", false)]
    [InlineData("export default { define: { \"process.env.X\": JSON.stringify(\"test: 1\") } };", false)]
    [InlineData("export default { a: \"\\\" test: {}\" }", false)]
    [InlineData("export default { a: `test: ${b}` }", false)]
    [InlineData("export default { latest: {}, test_: {}, $test: {}, te: {}, tests: {} }", false)]
    [InlineData("export default { 1test: {} }", true)]
    [InlineData("export default { \"te\\st\": {} }", false)]
    [InlineData("export default { test\u0085: {} }", false)]
    [InlineData("const test: Config = {}; test::x", false)]
    [InlineData("f(test: 1)", false)]
    [InlineData("} test: {}", false)]
    [InlineData("{ test", false)]
    [InlineData("{ test ", false)]
    [InlineData("{ \"test", false)]
    [InlineData("{ test:", true)]
    [InlineData("{ \"\\", false)]
    [InlineData("{ /", false)]
    [InlineData("", false)]
    public void Counts_only_a_test_key_at_the_top_of_a_Vite_configuration(string text, bool expected) =>
        Assert.Equal(expected, VitestAdapter.HasTopLevelTestKey(text));

    /// <summary>Each of these is quadratic when what is open, or what follows, is looked through again for every key.</summary>
    [Theory]
    [InlineData("a:{", "test:{", "")]
    [InlineData("[", "{test:1,", "")]
    [InlineData("", "(", "{test")]
    [InlineData("", "a ", "")]
    [InlineData("a", " ", "")]
    [InlineData("", "\"", "")]
    [InlineData("", "/*", "")]
    [InlineData("", "//", "")]
    [InlineData("", "'\\", "")]
    public void Reads_a_configuration_of_any_kind_in_one_pass(string start, string repeated, string end)
    {
        var text = Hostile.Text(start, repeated, end);
        Hostile.IsReadInOnePass(() => VitestAdapter.HasTopLevelTestKey(text));
    }

    [Fact]
    public async Task Runs_the_script_that_hands_its_arguments_to_Vitest()
    {
        var plan = await Bench("""{"scripts":{"test":"vitest"}}""").Plan();
        var step = Assert.Single(plan.Steps);
        Assert.Equal($"npm run test -- {Coverage}", AdapterBench.LineOf(step));
        Assert.Equal("CI=true", AdapterBench.VariablesOf(step));
        Assert.Equal("/golden-root/app", step.WorkingDirectory);
        Assert.False(step.Shell || step.IgnoreFailure || plan.UnionReports);
        Assert.Equal("/golden-tmp", plan.ReportSearchDirectory);
        Assert.Equal("Vitest did not write a coverage report. Install its coverage provider: \"@vitest/coverage-v8\".", plan.Hint);
    }

    [Theory]
    [InlineData("""{"test":"yarn run unit","unit":"vitest run"}""", "npm run test --", "CI=true")]
    [InlineData("""{"test":"TZ=UTC npm run unit","unit":"vitest run"}""", "npm run unit --", "CI=true TZ=UTC")]
    // A script that watches would never end: Vitest itself is run, and told to run once.
    [InlineData("""{"test":"vitest watch"}""", "npx --no-install vitest run", "CI=true")]
    [InlineData("""{"test":"vitest dev"}""", "npx --no-install vitest run", "CI=true")]
    [InlineData("""{"test":"vitest --watch"}""", "npx --no-install vitest run", "CI=true")]
    [InlineData("""{"test":"vitest -w"}""", "npx --no-install vitest run", "CI=true")]
    [InlineData("""{"test":"vitest --watch=true"}""", "npx --no-install vitest run", "CI=true")]
    [InlineData("""{"test":"yarn unit --watch","unit":"vitest"}""", "npx --no-install vitest run", "CI=true")]
    [InlineData("""{"test":"vitest developer"}""", "npm run test --", "CI=true")]
    [InlineData("""{"test":"vitest --watchTriggerPatterns=x"}""", "npm run test --", "CI=true")]
    public async Task Finds_the_command_that_reaches_Vitest(string scripts, string command, string variables)
    {
        var step = Assert.Single((await Bench($$"""{"scripts":{{scripts}}}""").Plan()).Steps);
        Assert.Equal($"{command} {Coverage}", AdapterBench.LineOf(step));
        Assert.Equal(variables, AdapterBench.VariablesOf(step));
    }

    [Theory]
    [InlineData("""{"scripts":{"test":"vitest && eslint ."}}""", null, "npx --no-install vitest run")]
    [InlineData("""{"scripts":{"test":"vitest bench --run"}}""", null, "npx --no-install vitest run")]
    [InlineData("{}", "yarn.lock", "yarn vitest run")]
    [InlineData("{}", "pnpm-lock.yaml", "pnpm exec vitest run")]
    public async Task Runs_the_program_of_the_project_without_a_script(string package, string? lockFile, string command)
    {
        var bench = Bench(package);
        bench["app/vitest.config.ts"] = "";
        if (lockFile is not null) bench[$"app/{lockFile}"] = "";
        bench.Settings = Settings.Default with { NodeExtraArgs = ["--silent"] };
        Assert.Equal([$"{command} {Coverage} --silent"], await bench.Lines());
    }

    [Fact]
    public async Task Runs_the_program_of_the_project_when_the_package_is_gone()
    {
        var bench = Bench("""{"scripts":{"test":"vitest"}}""");
        bench.Project = bench.Detect();
        bench.Files.Remove("app/package.json");
        Assert.Equal([$"npx --no-install vitest run {Coverage}"], await bench.Lines());
    }

    [Fact]
    public async Task Takes_the_package_manager_of_the_workspace_folder_and_none_above_it()
    {
        var bench = Bench("""{"scripts":{"test":"vitest"}}""");
        bench["yarn.lock"] = "";
        Assert.StartsWith("yarn run", (await bench.Lines())[0]);
        bench.WorkspaceFolder = bench.Directory;
        Assert.StartsWith("npm run", (await bench.Lines())[0]);
    }

    /// <summary>Without globals of Jest: a plain file below <c>__tests__</c> is no test of Vitest.</summary>
    [Theory]
    [InlineData("src/a.test.ts", true)]
    [InlineData("src/a.spec.tsx", true)]
    [InlineData("a.test.js", true)]
    [InlineData("a.test.mts", true)]
    [InlineData("a.spec.cjs", true)]
    [InlineData("src/__tests__/x.test.ts", true)]
    [InlineData("..data/a.test.ts", true)]
    [InlineData("src/a.ts", false)]
    [InlineData("src/a.test.json", false)]
    [InlineData("src/test.ts", false)]
    [InlineData("src/.test.ts", false)]
    [InlineData("src/a.test.ts\n", false)]
    [InlineData("src/__tests__/x.ts", false)]
    [InlineData("node_modules/lib/a.test.ts", false)]
    [InlineData("../other/a.test.ts", false)]
    public void Knows_its_test_files(string path, bool expected)
    {
        Assert.Equal(expected, Bench("""{"scripts":{"test":"vitest"}}""").IsTestFile($"app/{path}"));
        Assert.Equal(expected, Bench("""{"scripts":{"test":"vitest"}}""", PathRules.Windows).IsTestFile($"app/{path}"));
    }

    [Fact]
    public async Task Runs_the_files_that_are_selected()
    {
        var bench = Bench("""{"scripts":{"test":"vitest"}}""");
        string[] files = ["src/a.test.ts", "src/deep/b.test.ts", "src/deep/c.ts", "src/deep/generated/d.test.ts", "docs/a.md", "src/__tests__/x.ts"];
        foreach (var file in files) bench[$"app/{file}"] = "";
        bench.Settings = Settings.Default with { NodeExtraArgs = ["--silent"], Exclude = ["**/generated/**"] };
        Assert.Equal([$"npm run test -- {Coverage} --silent src/a.test.ts src/deep/b.test.ts"], await bench.Lines("app/src/a.test.ts", "app/src/deep"));

        foreach (var nothing in new[] { "app/docs", "app/src/__tests__", "app/src/__tests__/x.ts" })
        {
            var plan = await bench.Plan(nothing);
            Assert.Empty(plan.Steps);
            Assert.Equal("No test files were found in the selected folder.", plan.Hint);
        }
    }

    /// <summary>The filters of Vitest are texts that a path contains, whatever their case.</summary>
    [Fact]
    public async Task Excludes_the_other_files_that_a_filter_takes_in()
    {
        var bench = Bench("""{"scripts":{"test":"vitest"}}""");
        string[] files =
        [
            "src/calc.test.ts", "extra/src/calc.test.ts", "src/calc.test.tsx", "SRC/Calc.test.ts", "src/other.test.ts", "app/[slug]/src/calc.test.ts",
            "src/calc.test.ts.d/x.test.ts", "node_modules/x/src/calc.test.ts",
        ];
        foreach (var file in files) bench[$"app/{file}"] = "";
        Assert.Equal(
            [
                $"npm run test -- {Coverage} --exclude=SRC/Calc.test.ts --exclude=app/\\[slug\\]/src/calc.test.ts --exclude=extra/src/calc.test.ts"
                + " --exclude=src/calc.test.ts.d/x.test.ts --exclude=src/calc.test.tsx src/calc.test.ts",
            ],
            await bench.Lines("app/src/calc.test.ts"));
    }

    [Fact]
    public void Excludes_a_file_by_its_very_name()
    {
        foreach (var character in @"\*?[]{}()!+@")
        {
            Assert.Equal(
                [[$@"--exclude=x\{character}/a.test.ts", "a.test.ts"]],
                VitestAdapter.Selections(["a.test.ts"], ["a.test.ts", $"x{character}/a.test.ts"], PathRules.Posix, 0, int.MaxValue));
        }
    }

    /// <summary>It is run when it is selected by itself, but is not among the test files of the project.</summary>
    [Fact]
    public void Runs_nothing_else_with_a_file_that_the_settings_exclude() => Assert.Equal(
        [["--exclude=lib/src/a.test.ts", "src/a.test.ts"]],
        VitestAdapter.Selections(["src/a.test.ts"], ["lib/src/a.test.ts"], PathRules.Posix, 0, int.MaxValue));

    [Fact]
    public async Task Stops_looking_for_test_files_when_the_run_is_cancelled()
    {
        var bench = Bench("""{"scripts":{"test":"vitest"}}""");
        bench["app/a.test.ts"] = "";
        bench.Cancellation = new CancellationToken(canceled: true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => bench.Plan("app"));
    }

    [Fact]
    public async Task Selects_a_file_that_Windows_spells_with_another_case()
    {
        var bench = Bench("""{"scripts":{"test":"vitest"}}""", PathRules.Windows);
        bench["app/src/calc.test.ts"] = "";
        var arguments = Assert.Single((await bench.Plan("app/SRC/Calc.test.ts")).Steps).Arguments;
        Assert.Equal("SRC/Calc.test.ts", arguments[arguments.Count - 1]);
        Assert.DoesNotContain(arguments, argument => argument.StartsWith("--exclude", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Splits_a_selection_that_is_too_long_and_keeps_every_run_exact()
    {
        string[] names = ["src/a.test.ts", "src/a.test.tsx", "src/b.test.ts", "src/c.test.ts", "lib/src/a.test.ts", "src/other.test.ts"];
        string[] selected = ["src/a.test.ts", "src/b.test.ts", "src/c.test.ts"];
        var bench = Bench("""{"scripts":{"test":"vitest"}}""");
        foreach (var name in names) bench[$"app/{name}"] = "";
        bench.CommandLineLimit = 240;

        var plan = await bench.Plan(selected.Select(name => $"app/{name}").ToArray());

        Assert.True(plan.Steps.Count > 1);
        Assert.True(plan.UnionReports);
        Assert.Equal(selected, plan.Steps.SelectMany(step => step.Arguments.Where(argument => argument.StartsWith("src/", StringComparison.Ordinal))));
        for (var i = 0; i < plan.Steps.Count; i++)
        {
            var arguments = plan.Steps[i].Arguments;
            var own = arguments.Where(argument => argument.StartsWith("src/", StringComparison.Ordinal)).ToArray();
            Assert.Equal(
                names.Where(name => !own.Contains(name) && own.Any(name.Contains)).Order(StringComparer.Ordinal).Select(name => $"--exclude={name}"),
                arguments.Where(argument => argument.StartsWith("--exclude=", StringComparison.Ordinal)));
            Assert.Contains($"--coverage.reportsDirectory=/golden-tmp/part-{i + 1}", arguments);
        }
    }

    /// <summary>Whatever the names, every run takes in the files that are its own, and the runs together those that are selected.</summary>
    [Fact]
    public void Runs_exactly_what_is_selected_whatever_the_names()
    {
        var random = new Random(3);
        string[] folders = ["a", "A", "aa", "a.test.ts", "a.spec.js.b", "[x]"];
        string[] names = ["a", "b", "ab", "A", "a.test", "a.test.ts"];
        string[] extensions = [".test.ts", ".test.tsx", ".spec.js", ".spec.jsx", ".test.mts"];
        string Pick(string[] from) => from[random.Next(from.Length)];
        for (var round = 0; round < 300; round++)
        {
            var all = Enumerable.Range(0, 30)
                .Select(_ => string.Concat(Enumerable.Range(0, random.Next(4)).Select(_ => Pick(folders) + "/")) + Pick(names) + Pick(extensions))
                .Distinct().Order(StringComparer.Ordinal).ToArray();
            var selected = all.Where(_ => random.Next(3) == 0).DefaultIfEmpty(all[0]).ToArray();
            var limit = 100 + random.Next(400);

            var runs = VitestAdapter.Selections(selected, all, PathRules.Posix, 20, limit);

            Assert.Equal(selected, runs.SelectMany(Filters));
            Assert.All(runs, run =>
            {
                var excluded = run.Where(IsExclude).Select(argument => argument.Substring("--exclude=".Length).Replace("\\", "")).ToHashSet();
                var taken = all.Where(file => Filters(run).Any(filter => file.Contains(filter, StringComparison.OrdinalIgnoreCase)));
                Assert.Equal(Filters(run), taken.Where(file => !excluded.Contains(file)));
                Assert.True(Filters(run).Count() == 1 || 20 + run.Sum(NodeShared.ArgumentCost) <= limit);
            });
            // No two runs that follow each other would fit in one.
            Assert.All(runs.Zip(runs.Skip(1)), pair =>
            {
                var together = VitestAdapter.Selections([.. Filters(pair.First), Filters(pair.Second).First()], all, PathRules.Posix, 20, int.MaxValue);
                Assert.True(20 + Assert.Single(together).Sum(NodeShared.ArgumentCost) > limit);
            });
        }

        static bool IsExclude(string argument) => argument.StartsWith("--exclude=", StringComparison.Ordinal);
        static IEnumerable<string> Filters(IEnumerable<string> run) => run.Where(argument => !IsExclude(argument));
    }

    /// <summary>Looking for each filter in each path would take minutes here.</summary>
    [Fact]
    public void Splits_a_selection_of_many_thousands_of_files()
    {
        var all = Enumerable.Range(0, 20_000).Select(i => $"packages/part-{i % 97}/src/components/module-{i}/index-{i}.test.ts")
            .Order(StringComparer.Ordinal).ToArray();
        IReadOnlyList<IReadOnlyList<string>> runs = [];
        Hostile.IsReadInOnePass(() => runs = VitestAdapter.Selections(all, all, PathRules.Windows, 200, 6000));
        Assert.Equal(all, runs.SelectMany(run => run));
        Assert.All(runs, run => Assert.True(200 + run.Sum(NodeShared.ArgumentCost) <= 6000));
    }
}
