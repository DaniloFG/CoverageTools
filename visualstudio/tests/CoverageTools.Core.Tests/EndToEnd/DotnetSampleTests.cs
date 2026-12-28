using System.Text.RegularExpressions;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.EndToEnd;

/// <summary>
/// In <c>Calc/Calculator.cs</c>, <c>Add</c> is lines 6 to 8 and <c>Divide</c> 11 to 17, with a <c>throw</c> on 13 and 14 that no test reaches.
/// <c>CalcTests.cs</c> calls the first, and <c>OtherTests.cs</c> the second.
/// </summary>
[Collection(EndToEnd.Name)]
public sealed class DotnetSampleTests
{
    private const string Calculator = "Calc/Calculator.cs";

    [Theory]
    [InlineData("dotnet-vstest-coverlet")]
    [InlineData("dotnet-vstest-plain")]
    [InlineData("dotnet-vstest-msbuild")]
    public async Task VSTest_in_full_and_one_file_after_the_other(string sample)
    {
        using var project = new RealProject(sample);
        await project.OpenAsync();
        Assert.Equal(AdapterId.DotnetVstest, project.Project.Adapter);
        await project.RunWellAsync();
        project.AssertLines(Calculator, covered: [6, 7, 8, 11, 12, 16, 17], uncovered: [13, 14]);

        project.Engine.Clear();
        await project.RunWellAsync("Calc.Tests/CalcTests.cs");
        project.AssertLines(Calculator, covered: [6, 7, 8], uncovered: [11, 12, 13, 14, 16, 17]);
        await project.RunWellAsync("Calc.Tests/OtherTests.cs");
        project.AssertLines(Calculator, covered: [6, 7, 8, 11, 12, 16, 17], uncovered: [13, 14]);
    }

    [Fact]
    public async Task VSTest_a_file_with_names_that_are_not_ASCII_runs_exactly_its_class()
    {
        using var project = new RealProject("dotnet-vstest-coverlet");
        await project.OpenAsync();
        await project.RunWellAsync("Calc.Tests/C\u00e1lculoTests.cs");
        Assert.Contains("--filter FullyQualifiedName~Calc.Tests.M\u00e1s.C\u00e1lculoTests.", project.Output);
        Assert.Matches(@"Passed:\s+1, Skipped:\s+0, Total:\s+1,", project.Output);
        project.AssertLines(Calculator, covered: [6, 7, 8], uncovered: [11, 12, 13, 14, 16, 17]);
    }

    [Theory]
    [InlineData("mstest", DotnetTestFramework.MSTest)]
    [InlineData("nunit", DotnetTestFramework.NUnit)]
    [InlineData("xunit3", DotnetTestFramework.Xunit3)]
    [InlineData("tunit", DotnetTestFramework.TUnit)]
    public async Task Microsoft_Testing_Platform_in_full_and_one_file(string framework, DotnetTestFramework expected)
    {
        using var project = new RealProject($"dotnet-mtp-{framework}");
        await project.OpenAsync();
        Assert.Equal(AdapterId.DotnetMtp, project.Project.Adapter);
        Assert.Equal(expected, project.Project.Facts?.Framework);
        Assert.True(project.Project.SupportsPartial);
        await project.RunWellAsync();
        project.AssertLines(Calculator, covered: [6, 7, 8, 11, 12, 16, 17], uncovered: [13, 14]);
        Assert.Equal(2, TestsRun(project.Output) ?? 2);

        project.Engine.Clear();
        await project.RunWellAsync("Calc.Tests/CalcTests.cs");
        project.AssertLines(Calculator, covered: [6, 7, 8], uncovered: [11, 12, 13, 14, 16, 17]);
        Assert.Equal(1, TestsRun(project.Output) ?? 1);
    }

    [Fact]
    public async Task Microsoft_Testing_Platform_without_its_coverage_package_ends_without_a_report_and_says_what_is_missing()
    {
        using var project = new RealProject("dotnet-mtp-nocoverage");
        await project.OpenAsync();
        var outcome = await project.RunAsync();
        Assert.Equal(new RunOutcome(RunStatus.NoReport, Hint: "The test project did not write a coverage report. "
            + "Microsoft.Testing.Platform projects need the \"Microsoft.Testing.Extensions.CodeCoverage\" package."), outcome);
        Assert.Contains("Option '--coverage' is provided by the 'Microsoft.Testing.Extensions.CodeCoverage' extension", project.Output);
        Assert.Empty(Directory.GetDirectories(project.Folder, "TestResults", SearchOption.AllDirectories));
    }

    /// <summary>The total of the last summary the platform printed; null when there is none. In what it takes for a CI, it prints colours.</summary>
    private static int? TestsRun(string output)
    {
        var text = Regex.Replace(output, "\u001b\\[[0-9;?]*[A-Za-z]", "");
        var summary = text.LastIndexOf("Test run summary", StringComparison.Ordinal);
        var total = summary < 0 ? Match.Empty : Regex.Match(text.Substring(summary), @"total:\s*(\d+)");
        return total.Success ? int.Parse(total.Groups[1].Value) : null;
    }
}
