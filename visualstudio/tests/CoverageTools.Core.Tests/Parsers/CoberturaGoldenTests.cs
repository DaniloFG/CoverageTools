using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Parsers;

public class CoberturaGoldenTests
{
    public static TheoryData<string> Cases => Golden.Names("parsers.json", "cobertura");

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reads_as_expected(string name) => ParserCases.CheckGolden("cobertura", name, Cobertura.Parse);
}
