using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.EndToEnd;

/// <summary>Each sample has <c>add</c> and <c>divide</c> in <c>src/calc</c>.</summary>
[Collection(EndToEnd.Name)]
public sealed class NodeSampleTests
{
    /// <summary>Its lines: 2 of add; 6, 7 and 9 of divide; 12 has the exports.</summary>
    [Fact]
    public async Task Jest_in_full_and_one_file_after_the_other()
    {
        using var project = new RealProject("node-jest");
        await project.OpenAsync();
        Assert.Equal(AdapterId.Jest, project.Project.Adapter);
        await project.RunWellAsync();
        project.AssertLines("src/calc.js", covered: [2, 6, 7, 9, 12], uncovered: []);

        project.Engine.Clear();
        await project.RunWellAsync("src/calc.test.js");
        // extra/src/calc.test.js, which calls divide, ends with the same path: it must not have run.
        project.AssertLines("src/calc.js", covered: [2, 12], uncovered: [6, 7, 9]);
        Assert.DoesNotContain("extra/src/calc.test.js", project.Output);
        await project.RunWellAsync("src/other.test.js");
        project.AssertLines("src/calc.js", covered: [2, 6, 7, 9, 12], uncovered: []);
    }

    [Fact]
    public async Task Vitest_in_full_and_one_file_after_the_other()
    {
        using var project = new RealProject("node-vitest");
        await project.OpenAsync();
        Assert.Equal(AdapterId.Vitest, project.Project.Adapter);
        await project.RunWellAsync();
        Assert.Equal(["src/calc.ts"], project.Covered);
        project.AssertLines("src/calc.ts", covered: [2, 6, 7, 9], uncovered: []);

        project.Engine.Clear();
        await project.RunWellAsync("src/calc.test.ts");
        project.AssertLines("src/calc.ts", covered: [2], uncovered: [6, 7, 9]);
        // The command line names what it leaves out.
        Assert.DoesNotContain(project.Output.Split('\n'), line => !line.StartsWith("> ", StringComparison.Ordinal) && line.Contains("extra/src/calc.test.ts"));
        await project.RunWellAsync("src/other.test.ts");
        project.AssertLines("src/calc.ts", covered: [2, 6, 7, 9], uncovered: []);
    }

    [Fact]
    public async Task Vitest_without_a_coverage_provider_ends_without_a_report_and_says_what_is_missing()
    {
        using var project = new RealProject("node-vitest-noprovider");
        await project.OpenAsync();
        var files = project.Files();
        Assert.Equal(
            new RunOutcome(RunStatus.NoReport, Hint: "Vitest did not write a coverage report. Install its coverage provider: \"@vitest/coverage-v8\"."),
            await project.RunAsync());
        Assert.Contains("Cannot find dependency '@vitest/coverage-v8'", project.Output);
        Assert.Equal(files, project.Files());
    }

    [Fact]
    public async Task A_test_that_fails_still_gives_coverage()
    {
        using var project = new RealProject("node-vitest");
        project.Write("src/calc.test.ts", File.ReadAllText(project.At("src/calc.test.ts")).Replace("toBe(3)", "toBe(4)"));
        await project.OpenAsync();
        Assert.Equal(RunStatus.TestsFailed, (await project.RunAsync()).Status);
        project.AssertLines("src/calc.ts", covered: [2, 6, 7, 9], uncovered: []);
    }

    /// <summary>
    /// c8 and Node report a statement for each line of the source: 1 to 3 are add, and 5 to 10 divide, which no test calls. In TypeScript, line 5
    /// (<c>export function divide</c>) counts as covered: what V8 says did not run starts after <c>export</c>.
    /// </summary>
    [Theory]
    [InlineData("node-mocha", "src/calc.js", new[] { 5, 6, 7, 8, 9, 10 }, new[] { "spec/add.spec.js", "src/calc.js", "src/calc.spec.js" })]
    [InlineData("node-mocha-ts", "src/calc.ts", new[] { 6, 7, 8, 9, 10 }, new[] { "src/calc.ts" })]
    [InlineData("node-test", "src/calc.js", new[] { 5, 6, 7, 8, 9, 10 }, new[] { "src/calc.js" })]
    public async Task Another_runner_in_full(string sample, string file, int[] uncovered, string[] files)
    {
        using var project = new RealProject(sample);
        await project.OpenAsync();
        Assert.Equal(AdapterId.NodeGeneric, project.Project.Adapter);
        await project.RunWellAsync();
        Assert.StartsWith(
            sample == "node-test" ? "node --test --experimental-test-coverage " : $"node {RealProject.C8} --reporter=json", project.Commands[0]);
        // Node reports the files with the tests, too, before version 24.
        Assert.Equal(files, project.Covered.Where(path => !path.StartsWith("test/", StringComparison.Ordinal)));
        var counts = project.CountsOf(file);
        Assert.All(counts.Where(line => line.Key <= 3), line => Assert.True(line.Value > 0, $"line {line.Key}"));
        Assert.Equal(uncovered, counts.Where(line => line.Key < 11 && line.Value == 0).Select(line => line.Key));
    }

    [Fact]
    public async Task What_a_compiler_adds_has_no_place_in_the_source()
    {
        using var project = new RealProject("node-mocha-ts");
        await project.OpenAsync();
        await project.RunWellAsync();
        Assert.Equal(Enumerable.Range(1, 10), project.CountsOf("src/calc.ts").Select(line => line.Key));

        // esbuild's helpers have no place in the source map, and c8 puts them at the start of the file. They count, as they do for c8, but for the
        // editor they have no line. The getters of the exports have one, by the same mistake of c8.
        var coverage = project.Engine.Coverage.Find(project.At("src/calc.ts"))!.Union();
        Assert.Equal(
            [("add", 1u, 0u, 1u), ("add", 1u, 7u, 1u), ("divide", 1u, 0u, 0u), ("divide", 5u, 7u, 0u), ("get", 1u, 0u, 1u)],
            coverage.Declarations.Where(declaration => declaration.StartLine > 0)
                .Select(declaration => (declaration.Name, declaration.StartLine, declaration.StartColumn, declaration.Count)));
        var branches = coverage.Branches.Select(branch => (branch.Line, branch.Column)).ToArray();
        Assert.Equal(9, branches.Count(place => place == (1u, 0u)));
        Assert.Equal([(1u, 7u), (5u, 16u)], branches.Where(place => place != (1u, 0u)));
    }

    /// <summary>nyc marks the lines of statements: 2 of add; 6, 7 and 9 of divide; 12 has the exports.</summary>
    [Fact]
    public async Task A_script_with_coverage_of_its_own_runs_as_it_is_and_its_report_is_found()
    {
        using var project = new RealProject("node-nyc");
        await project.OpenAsync();
        var files = project.Files();
        var outcome = await project.RunAsync();
        Assert.True(outcome.Status == RunStatus.Ok, $"{outcome}\n{project.Output}");
        Assert.Equal("npm run test", project.Commands[0]);
        Assert.DoesNotContain(RealProject.C8, project.Output);
        Assert.Equal(["src/calc.js"], project.Covered);
        Assert.Equal([new(2, 1), new(6, 0), new(7, 0), new(9, 0), new(12, 1)], project.CountsOf("src/calc.js"));
        // Written by the script itself, where it always does.
        Assert.Equal([".nyc_output", "coverage"], project.Files().Except(files).Select(path => path.Split('/')[0]).Distinct());
    }
}
