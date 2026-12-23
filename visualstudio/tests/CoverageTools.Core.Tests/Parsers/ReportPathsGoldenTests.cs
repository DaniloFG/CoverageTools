using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Parsers;

public class ReportPathsGoldenTests
{
    private const string File = "parsers.json";

    public static TheoryData<string> Cases => Golden.Names(File, "resolve");

    [Theory]
    [MemberData(nameof(Cases))]
    public void Resolves_as_expected(string name)
    {
        var (raw, sources, context, @case) = Read(name);
        Assert.Equal((string?)@case["expected"], ReportPaths.Resolve(raw, sources, context));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Tells_where_the_file_would_be(string name)
    {
        var (raw, sources, context, @case) = Read(name);
        Assert.Equal((string?)@case["expectedPath"], ReportPaths.Expected(raw, sources, context));
    }

    private static (string Raw, string[] Sources, ParseContext Context, JObject Case) Read(string name)
    {
        var @case = Golden.Case(File, "resolve", name);
        var context = ParserCases.Context(
            (string)@case["reportDir"]!, Golden.Texts(@case["roots"]), Golden.Texts(@case["exists"]), Golden.RulesOf(@case));
        return ((string)@case["raw"]!, Golden.Texts(@case["sources"]), context, @case);
    }
}
