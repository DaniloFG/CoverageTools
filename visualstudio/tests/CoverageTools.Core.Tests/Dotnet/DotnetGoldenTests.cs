using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Dotnet;

public class DotnetProjectFactsGoldenTests
{
    private const string File = "dotnet.json";

    public static TheoryData<string> Facts => Golden.Names(File, "facts");

    [Theory]
    [MemberData(nameof(Facts))]
    public void Reads_a_project(string name)
    {
        var @case = Golden.Case(File, "facts", name);
        foreach (var rules in Golden.RulesOf(@case))
        {
            var files = MemoryReader.OfCase(@case, rules);
            var facts = ProjectFacts.Read(files.At((string)Golden.File(File)["project"]!), files);

            Golden.Equal(Golden.Expected(@case, rules), new JObject
            {
                ["isTest"] = facts.IsTest,
                ["usesMtp"] = facts.UsesTestingPlatform,
                ["sdk"] = facts.Sdk,
                ["targetFrameworks"] = new JArray(facts.TargetFrameworks),
                ["framework"] = facts.Framework?.ToString().ToLowerInvariant(),
                ["packages"] = new JArray(facts.Packages.Order(StringComparer.Ordinal)),
            });
        }
    }
}

public class DotnetSourceGoldenTests
{
    private const string File = "dotnet.json";

    public static TheoryData<string> Sources => Golden.Names(File, "testTypes");

    public static TheoryData<string> Attributes => Golden.Names(File, "hasTestAttributes");

    public static TheoryData<string> Files => Golden.Names(File, "testFiles");

    public static TheoryData<string> Selections => Golden.Names(File, "selections");

    public static TheoryData<string> Filters => Golden.Names(File, "filters");

    [Theory]
    [MemberData(nameof(Sources))]
    public void Finds_the_test_classes(string name)
    {
        var @case = Golden.Case(File, "testTypes", name);
        DotnetTestFramework? framework = (string?)@case["framework"] is { } named ? Enum.Parse<DotnetTestFramework>(named, true) : null;
        Golden.Equal(@case["expected"]!, Of(DotnetSource.TestTypesIn(Golden.Text(@case["source"]!), framework)));
    }

    [Theory]
    [MemberData(nameof(Attributes))]
    public void Knows_a_source_with_tests(string source) =>
        Assert.Equal((bool)Golden.Case(File, "hasTestAttributes", source)["expected"]!, DotnetSource.HasTestAttributes(source));

    [Theory]
    [MemberData(nameof(Files))]
    public void Knows_a_test_file(string path)
    {
        var @case = Golden.Case(File, "testFiles", path);
        foreach (var rules in Golden.RulesOf(@case))
        {
            var files = Tree(rules);
            var project = files.At((string)Golden.File(File)["tree"]!["projectDir"]!);
            Assert.Equal((bool)Golden.Expected(@case, rules)!, DotnetSource.IsTestFile(project, files.At(path), files));
        }
    }

    [Theory]
    [MemberData(nameof(Selections))]
    public void Finds_the_test_classes_of_a_selection(string name)
    {
        var @case = Golden.Case(File, "selections", name);
        foreach (var rules in Golden.RulesOf(@case))
        {
            var files = Tree(rules);
            var paths = Golden.Texts(@case["paths"]).Select(files.At).ToArray();
            var types = DotnetSource.TestTypesOf(paths, Golden.Texts(@case["exclude"]), null, files, CancellationToken.None);
            Golden.Equal(Golden.Expected(@case, rules), Of(types));
        }
    }

    [Theory]
    [MemberData(nameof(Filters))]
    public void Writes_the_filters(string name)
    {
        var @case = Golden.Case(File, "filters", name);
        var types = @case["types"]!.Select(type => new DotnetTestType((string)type["name"]!, (bool)type["generic"]!)).ToArray();

        Assert.Equal((string)@case["expected"]!["vstest"]!, DotnetSource.FullyQualifiedNameFilter(types));
        foreach (var expected in ((JObject)@case["expected"]!["mtp"]!).Properties())
        {
            DotnetTestFramework? framework = expected.Name == "none" ? null : Enum.Parse<DotnetTestFramework>(expected.Name, true);
            var arguments = DotnetMtpAdapter.FilterArguments(framework, types);
            Golden.Equal(expected.Value, arguments is null ? JValue.CreateNull() : new JArray(arguments));
        }
    }

    private static MemoryReader Tree(PathRules rules) => MemoryReader.OfCase(Golden.File(File)["tree"]!, rules);

    private static JArray Of(IEnumerable<DotnetTestType> types) =>
        new(types.Select(type => new JObject { ["name"] = type.Name, ["generic"] = type.IsGeneric }));
}
