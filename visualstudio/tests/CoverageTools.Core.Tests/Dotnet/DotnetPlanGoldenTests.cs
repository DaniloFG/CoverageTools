using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Dotnet;

public class DotnetPlanGoldenTests
{
    public static TheoryData<string> Cases => PlanCases.Names("dotnet");

    public static TheoryData<string> Samples => PlanCases.Names("samples", AdapterId.DotnetVstest, AdapterId.DotnetMtp);

    [Theory]
    [MemberData(nameof(Cases))]
    public Task Plans_a_run(string name) => PlanCases.CheckAsync("dotnet", name);

    [Theory]
    [MemberData(nameof(Samples))]
    public Task Plans_a_run_of_a_sample(string name) => PlanCases.CheckAsync("samples", name);
}
