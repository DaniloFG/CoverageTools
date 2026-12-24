using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Parsers;

public class IstanbulGoldenTests
{
    public static TheoryData<string> Cases => Golden.Names("parsers.json", "istanbul");

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reads_as_expected(string name) => ParserCases.CheckGolden("istanbul", name, Istanbul.Parse);
}
