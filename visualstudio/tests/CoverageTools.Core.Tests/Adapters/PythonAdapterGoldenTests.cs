using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Adapters;

public class PythonAdapterGoldenTests
{
    public static TheoryData<string> Samples => PlanCases.Names("samples", AdapterId.Python);

    public static TheoryData<string> Plans => PlanCases.Names("python");

    [Theory]
    [MemberData(nameof(Samples))]
    public Task Plans_the_samples(string name) => PlanCases.CheckAsync("samples", name);

    [Theory]
    [MemberData(nameof(Plans))]
    public Task Plans_a_project(string name) => PlanCases.CheckAsync("python", name);
}
