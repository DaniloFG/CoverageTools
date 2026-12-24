using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.EndToEnd;

/// <summary>
/// The totals of the engine are those each tool gives when it is run by hand. The code has what makes them differ easily: code that is generated,
/// async methods, iterators, lambdas, and several functions on one line, some with the same name.
/// </summary>
[Collection(EndToEnd.Name)]
public sealed class ParityTests
{
    private const string Names = "pick, pick2, obj, other, sw, C";

    private static readonly string Sources = Path.Combine(Repository.Fixtures, "native", "project");

    [Fact]
    public async Task Jest()
    {
        using var project = NodeProject("jest", "", isModule: false, sample: "node-jest");
        await project.RunToolAsync(
            "node", "node_modules/jest/bin/jest.js", "--coverage", "--coverageReporters=json-summary", $"--coverageDirectory={project.Folder}-by-hand");
        Assert.Equal(IstanbulSummary(project), await SummaryAsync(project));
    }

    [Fact]
    public async Task Vitest()
    {
        using var project = NodeProject("vitest run", "import { test } from 'vitest';", isModule: true, sample: "node-vitest");
        await project.RunToolAsync(
            "node", "node_modules/vitest/vitest.mjs", "run", "--coverage", "--coverage.reporter=json-summary",
            $"--coverage.reportsDirectory={project.Folder}-by-hand");
        Assert.Equal(IstanbulSummary(project), await SummaryAsync(project));
    }

    [Fact]
    public async Task Mocha_under_c8()
    {
        using var project = NodeProject("mocha --ui tdd \"src/*.test.js\"", "", isModule: false, sample: "node-mocha");
        await project.RunToolAsync(
            "node", RealProject.C8, "--reporter=json-summary", $"--reports-dir={project.Folder}-by-hand", $"--temp-directory={project.Folder}-v8", "npm",
            "test");
        var summary = await SummaryAsync(project);
        Assert.Equal(IstanbulSummary(project), summary);
        Assert.NotEqual(0, summary.Declarations.Total);
    }

    /// <summary>With and without a file after <c>--test</c>: options after it would not reach Node.</summary>
    [Theory]
    [InlineData("node --test")]
    [InlineData("node --test src/m.test.js")]
    public async Task Node(string script)
    {
        using var project = NodeProject(script, "const { test } = require('node:test');", isModule: false);
        string[] arguments = ["--test", "--experimental-test-coverage", "--test-reporter=tap", .. script.Split(' ').Skip(2)];
        var table = Regex.Match(await project.RunToolAsync("node", arguments), @"all files\s*\|\s*([\d.]+) \|\s*([\d.]+) \|\s*([\d.]+)");
        var summary = await SummaryAsync(project);
        Assert.Equal(
            table.Groups.Cast<Group>().Skip(1).Select(group => group.Value),
            new[] { summary.Statements, summary.Branches, summary.Declarations }.Select(Percent));
    }

    [Theory]
    [InlineData("XPlat Code Coverage")]
    [InlineData("Code Coverage;Format=cobertura")]
    public async Task Dotnet_test(string collector)
    {
        using var project = new RealProject("dotnet-parity");
        var results = project.Folder + "-by-hand";
        await project.RunToolAsync("dotnet", "test", project.At("App.Tests/App.Tests.csproj"), "--collect", collector, "--results-directory", results);
        var report = XDocument.Load(Directory.GetFiles(results, "*.cobertura.xml", SearchOption.AllDirectories).First()).Root!;
        CoverageCount CountOf(string name) => new((int)report.Attribute($"{name}-covered")!, (int)report.Attribute($"{name}-valid")!);

        var summary = await SummaryAsync(project, Settings.Default with { DotnetCollector = collector });
        Assert.Equal(CountOf("lines"), summary.Statements);
        Assert.Equal(CountOf("branches"), summary.Branches);
        Assert.True(summary.Statements.Total > 200, "The regular expression that is generated is not in it.");
    }

    /// <summary>A project with the code to compare and one test.</summary>
    /// <param name="runner">What the test loads first.</param>
    /// <param name="sample">The one whose dependencies it has.</param>
    private static RealProject NodeProject(string script, string runner, bool isModule, string? sample = null)
    {
        var project = new RealProject();
        foreach (var (file, names) in new[] { ("m.js", Names), ("unused.js", "nope") })
        {
            var exports = isModule ? $"export {{ {names} }};\n" : $"module.exports = {{ {names} }};\n";
            project.Write($"src/{file}", File.ReadAllText(Path.Combine(Sources, file)) + exports);
        }
        var imports = isModule
            ? $"import {{ {Names} }} from './m'; import './unused';"
            : $"const {{ {Names} }} = require('./m'); require('./unused');";
        const string Calls = "pick(1, 2); pick2(3); obj.a(); other[1](); sw(2); sw(5); const c = new C(); await c.w(1); c.v;";
        project.Write("src/m.test.js", $"{runner} {imports}\ntest('t', async () => {{ {Calls} }});\n");
        var type = isModule ? "module" : "commonjs";
        project.Write("package.json", JsonSerializer.Serialize(new { name = "project", type, scripts = new { test = script } }));
        if (sample is not null) project.Link(sample);
        return project;
    }

    private static async Task<FileSummary> SummaryAsync(RealProject project, Settings? settings = null)
    {
        await project.OpenAsync(EngineSettings.Default with { Settings = settings ?? Settings.Default });
        await project.RunWellAsync();
        return project.Engine.Coverage.Summary;
    }

    private static FileSummary IstanbulSummary(RealProject project)
    {
        using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine($"{project.Folder}-by-hand", "coverage-summary.json")));
        var total = report.RootElement.GetProperty("total");
        CoverageCount CountOf(string name) =>
            new(total.GetProperty(name).GetProperty("covered").GetInt32(), total.GetProperty(name).GetProperty("total").GetInt32());
        return new FileSummary(CountOf("statements"), CountOf("branches"), CountOf("functions"));
    }

    private static string Percent(CoverageCount count) =>
        Math.Round(100m * count.Covered / count.Total, 2, MidpointRounding.AwayFromZero).ToString("F2", CultureInfo.InvariantCulture);
}
