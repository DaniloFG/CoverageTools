using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Parsers;

/// <summary>
/// Reports that the real tools wrote for code with async methods, iterators, lambdas, a source generator and several functions on one line. What is
/// counted here has to be what each tool said itself.
/// </summary>
public class NativeTotalsTests
{
    /// <summary>Every file exists but the generated one, which the compiler never writes to the disk.</summary>
    private static readonly ParseContext Context = new(
        "/w/out", ["/w"],
        path => path.StartsWith("/w/", StringComparison.Ordinal) && !path.StartsWith("/w/out/", StringComparison.Ordinal)
            && !path.EndsWith(".g.cs", StringComparison.Ordinal),
        PathRules.Posix);

    /// <summary>lines-covered, lines-valid, branches-covered and branches-valid of the report, and 20 of 28 methods.</summary>
    private static readonly FileSummary OfCoverlet = new(new(128, 223), new(39, 84), new(20, 28));

    [Fact]
    public void Coverlet() => Assert.Equal(OfCoverlet, ParserCases.Totals(ReadCobertura("coverlet")));

    [Fact]
    public void The_collector_of_Microsoft()
    {
        var totals = ParserCases.Totals(ReadCobertura("mscoverage"));
        Assert.Equal(new CoverageCount(143, 244), totals.Statements);
        Assert.Equal(new CoverageCount(46, 92), totals.Branches);
    }

    /// <summary>As with two test projects over one library.</summary>
    [Fact]
    public void A_report_joined_with_itself_keeps_its_totals()
    {
        var files = ReadCobertura("coverlet");
        Assert.Equal(OfCoverlet, ParserCases.Totals(Merge.UnionFileLists(files, files, PathRules.Posix)));
    }

    [Fact]
    [Trait(Phase.Name, Phase.Integration)]
    public void Each_line_has_one_status_and_what_has_no_place_has_none()
    {
        foreach (var tool in new[] { "coverlet", "mscoverage" })
        {
            var file = Assert.Single(ReadCobertura(tool), file => file.Path.EndsWith("/Service.cs", StringComparison.Ordinal));
            var lines = LineStatuses.Of(file).Select(status => status.Line).ToList();
            Assert.NotEmpty(lines);
            Assert.Equal(lines.Distinct(), lines);
            Assert.True(lines.TrueForAll(line => line >= 1));
        }
    }

    private static IReadOnlyList<FileCoverage> ReadCobertura(string tool) =>
        Cobertura.Parse(ParserCases.Fixture("native", $"{tool}.cobertura.xml"), Context).Files;
}
