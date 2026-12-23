using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Parsers;

public class ReportFormatsTests
{
    private const string File = "parsers.json";

    public static TheoryData<string> Names => Golden.Names(File, "formatOf");

    [Theory]
    [MemberData(nameof(Names))]
    public void Tells_the_format_by_the_name(string name) => Assert.Equal(
        (string?)Golden.Case(File, "formatOf", name)["expected"],
        ReportFormats.Of(name) is { } format ? ReportFormats.NameOf(format) : null);

    [Fact]
    public void Ranks_the_formats() => Assert.Equal(
        Golden.Texts(Golden.File(File)["formatPriority"]),
        ReportFormats.Priority.Select(ReportFormats.NameOf));
}
