using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Adapters;

public class NodeGoldenTests
{
    private const string CommandLines = "command-line.json";
    private const string Discovery = "discovery.json";

    public static TheoryData<string> Samples => PlanCases.Names("samples", AdapterId.Jest, AdapterId.Vitest, AdapterId.NodeGeneric);

    public static TheoryData<string> Plans => PlanCases.Names("node");

    public static TheoryData<string> Scripts => PlanCases.Names("scripts");

    public static TheoryData<string> Tools => Golden.Names(Discovery, "nodeTools");

    public static TheoryData<string> Arguments => Golden.Names(CommandLines, "quoteForCmd");

    public static TheoryData<string> Quotes => Golden.Names(CommandLines, "shellQuote");

    public static TheoryData<string> Splits => Golden.Names(CommandLines, "splitByCost");

    [Theory]
    [MemberData(nameof(Samples))]
    public Task Plans_the_samples(string name) => PlanCases.CheckAsync("samples", name);

    [Theory]
    [MemberData(nameof(Plans))]
    public Task Plans_a_project(string name) => PlanCases.CheckAsync("node", name);

    [Theory]
    [MemberData(nameof(Scripts))]
    public Task Understands_a_test_script(string name) => PlanCases.CheckAsync("scripts", name);

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tells_the_tool_of_a_project(string name)
    {
        var @case = Golden.Case(Discovery, "nodeTools", name);
        foreach (var rules in Golden.RulesOf(@case))
        {
            var files = MemoryReader.OfCase(@case, rules);
            var expected = Golden.Expected(@case, rules);

            // Discovery takes the first that recognizes a folder.
            var project = AdapterRegistry.ForDiscovery.Where(adapter => AdapterNames.EcosystemOf(adapter.Id) == Ecosystem.Node)
                .Select(adapter => adapter.Detect(files.At("app/package.json"), files)).FirstOrDefault(found => found is not null);

            Assert.Equal(
                expected.HasValues ? ((string?)expected["adapter"], (string?)expected["name"]) : (null, null),
                project is null ? (null, null) : (AdapterNames.NameOf(project.Adapter), project.Name));
        }
    }

    [Theory]
    [MemberData(nameof(Arguments))]
    public void Counts_an_argument_at_its_longest(string argument) =>
        Assert.Equal((int)Golden.Case(CommandLines, "quoteForCmd", argument)["cost"]!, NodeShared.ArgumentCost(argument));

    [Theory]
    [MemberData(nameof(Quotes))]
    public void Quotes_an_argument_for_the_shell(string argument)
    {
        var @case = Golden.Case(CommandLines, "shellQuote", argument);
        foreach (var rules in Golden.RulesOf(@case)) Assert.Equal((string?)Golden.Expected(@case, rules), NodeShared.ShellQuote(argument, rules));
    }

    [Theory]
    [MemberData(nameof(Splits))]
    public void Splits_what_is_too_long(string name)
    {
        var @case = Golden.Case(CommandLines, "splitByCost", name);
        Assert.Equal(
            @case["expected"]!.Select(Golden.Texts),
            NodeShared.SplitByCost(Golden.Texts(@case["items"]), (int)@case["base"]!, (int)@case["limit"]!));
    }
}
