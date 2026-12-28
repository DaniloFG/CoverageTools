using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Parsers;

public class LcovGoldenTests
{
    public static TheoryData<string> Cases => Golden.Names("parsers.json", "lcov");

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reads_as_expected(string name) => ParserCases.CheckGolden("lcov", name, Lcov.Parse);
}
