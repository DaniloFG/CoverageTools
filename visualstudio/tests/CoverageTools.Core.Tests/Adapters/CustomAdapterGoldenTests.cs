using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Adapters;

public class CustomAdapterGoldenTests
{
    public static TheoryData<string> Plans => PlanCases.Names("custom");

    [Theory]
    [MemberData(nameof(Plans))]
    public Task Plans_a_command(string name) => PlanCases.CheckAsync("custom", name);
}
