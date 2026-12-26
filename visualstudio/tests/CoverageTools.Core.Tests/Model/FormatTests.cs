using System.Globalization;
using System.Numerics;

namespace CoverageTools.Core.Tests.Model;

public class FormatTests
{
    [Fact]
    public void Statements_branches_and_functions_are_added_together()
    {
        Assert.Equal(5 / 7.0, CoverageFormat.Fraction(Summary((3, 4), (1, 2), (1, 1)), DisplayedPercent.TotalCoverage));

        var samples = Summary((23, 26), (3, 4), (4, 4));
        Assert.Equal("88.46%", CoverageFormat.Percent(CoverageFormat.Fraction(samples, DisplayedPercent.Statement)));
        Assert.Equal("88.24%", CoverageFormat.Percent(CoverageFormat.Fraction(samples, DisplayedPercent.TotalCoverage)));
    }

    [Fact]
    public void The_other_modes_are_the_statements_alone_and_the_lowest_of_the_three()
    {
        var summary = Summary((3, 4), (1, 2), (1, 1));
        Assert.Equal(0.75, CoverageFormat.Fraction(summary, DisplayedPercent.Statement));
        Assert.Equal(0.5, CoverageFormat.Fraction(summary, DisplayedPercent.Minimum));
        Assert.Equal(0.25, CoverageFormat.Fraction(Summary((3, 4), (1, 2), (1, 4)), DisplayedPercent.Minimum));
        Assert.Equal(0.75, CoverageFormat.Fraction(Summary((3, 4)), DisplayedPercent.Minimum));
    }

    [Fact]
    public void Nothing_to_count_reads_as_full_coverage()
    {
        Assert.Equal(1, CoverageFormat.Fraction(default, DisplayedPercent.TotalCoverage));
        Assert.Equal(1, CoverageFormat.Fraction(default, DisplayedPercent.Statement));
        Assert.Equal(1, CoverageFormat.Fraction(default, DisplayedPercent.Minimum));
    }

    [Fact]
    public void The_three_counts_of_a_large_workspace_do_not_overflow_when_added()
    {
        const int Many = int.MaxValue;
        Assert.Equal(0.5, CoverageFormat.Fraction(Summary((Many, Many), (Many / 2, Many), (0, Many)), DisplayedPercent.TotalCoverage), 1e-9);
    }

    [Theory]
    [InlineData(1 / 3.0, "33.33%")]
    [InlineData(2 / 3.0, "66.67%")]
    [InlineData(0.5, "50.00%")]
    [InlineData(1, "100.00%")]
    [InlineData(0, "0.00%")]
    [InlineData(99999 / 100000.0, "99.99%")]
    [InlineData(1 - 1e-8, "100.00%")]
    [InlineData(1e-300, "0.00%")]
    [InlineData(double.Epsilon, "0.00%")]
    [InlineData(0.07, "7.00%")]
    public void Percentages_have_two_decimals_and_only_full_coverage_reads_100(double fraction, string expected) =>
        Assert.Equal(expected, CoverageFormat.Percent(fraction));

    /// <summary>.NET Framework rounds the 15 digits it prints first, and <c>Math.Round</c> rounds halves to even.</summary>
    [Fact]
    public void Percentages_round_the_exact_value()
    {
        var random = new Random(3);
        var fractions = Enumerable.Range(1, 200).SelectMany(total => Enumerable.Range(0, total + 1).Select(covered => (double)covered / total))
            .Concat(Enumerable.Range(0, 20_000).Select(_ => random.NextDouble()))
            .Concat(Enumerable.Range(0, 10_000).Select(i => i / 10_000.0 + 0.00005))
            .Concat(Enumerable.Range(0, 60).Select(i => Math.Pow(2, -i)))
            .Where(fraction => fraction < 0.9999);

        Assert.All(fractions, fraction =>
        {
            var percent = fraction * 100;
            var bits = BitConverter.DoubleToInt64Bits(percent);
            var exponent = (int)(bits >> 52) - 1075;
            var mantissa = new BigInteger((bits & ((1L << 52) - 1)) | (percent == 0 ? 0 : 1L << 52));
            // Half up: (2 * 100 * value + 1) / 2, in whole numbers.
            var rounded = ((mantissa * 200) + BigInteger.Pow(2, -exponent)) / BigInteger.Pow(2, 1 - exponent);
            var hundredths = rounded.ToString("000", CultureInfo.InvariantCulture);
            Assert.Equal($"{hundredths[..^2]}.{hundredths[^2..]}%", CoverageFormat.Percent(fraction));
        });
    }

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("fa-IR")]
    [InlineData("sv-SE")]
    public void Numbers_read_the_same_in_every_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            Assert.Equal("71.43%", CoverageFormat.Percent(5 / 7.0));
            Assert.Equal("12345/67890 statements/lines, 1/2 branches", CoverageFormat.Counts(Summary((12345, 67890), (1, 2))));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Counts_leave_out_the_kinds_that_have_none()
    {
        Assert.Equal("128/223 statements/lines, 39/84 branches, 20/28 functions", CoverageFormat.Counts(Summary((128, 223), (39, 84), (20, 28))));
        Assert.Equal("1/2 statements/lines", CoverageFormat.Counts(Summary((1, 2))));
        Assert.Equal("", CoverageFormat.Counts(default));
    }

    [Theory]
    [InlineData("project:/w/api/Api.Tests.csproj", "/w/api/Api.Tests.csproj")]
    [InlineData("unowned:/w/api/TestResults#Api|Api.Core", "/w/api/TestResults")]
    [InlineData("unowned:/w/web/coverage#", "/w/web/coverage")]
    [InlineData("plain", "plain")]
    [InlineData(":/w/a", "/w/a")]
    [InlineData("unowned:#Api", "")]
    [InlineData("unowned:/w/C#/Api/TestResults#Api", "/w/C#/Api/TestResults")]
    [InlineData("unowned:/w/C#/web/coverage#", "/w/C#/web/coverage")]
    [InlineData(@"project:C:\w\C#\a.csproj", @"C:\w\C#\a.csproj")]
    public void A_key_reads_as_its_path_without_the_prefix_or_the_signature(string key, string expected) =>
        Assert.Equal(expected, CoverageFormat.KeyPath(key));

    [Theory]
    [InlineData("/tmp/ws/samples/python-pytest", "python-pytest")]
    [InlineData("/tmp/ws/samples/node-jest/package.json", "node-jest/package.json")]
    [InlineData("/repo/api/Api.Tests/Api.Tests.csproj", "web/api/Api.Tests/Api.Tests.csproj")]
    [InlineData("/repo/packages/inner/package.json", "inner/package.json")]
    [InlineData("/repo/packages/inner", "inner")]
    [InlineData("/repo-other/package.json", "/repo-other/package.json")]
    [InlineData("/elsewhere/coverage", "/elsewhere/coverage")]
    [InlineData("/repo/./api/../b", "web/b")]
    public void A_project_is_labelled_by_the_innermost_folder_and_its_path_in_it(string location, string expected)
    {
        NamedFolder[] folders =
        [
            new("python-pytest", "/tmp/ws/samples/python-pytest"),
            new("node-jest", "/tmp/ws/samples/node-jest"),
            new("web", "/repo"),
            new("inner", "/repo/packages/inner"),
            new("the same folder again", "/repo/packages/inner"),
        ];

        Assert.Equal(expected, CoverageFormat.ProjectLabel(location, folders, PathRules.Posix));
        Assert.Equal(location, CoverageFormat.ProjectLabel(location, [], PathRules.Posix));
    }

    [Theory]
    [InlineData(@"c:\work\api\Api.Tests\Api.Tests.csproj", "api/Api.Tests/Api.Tests.csproj")]
    [InlineData(@"C:\Work\Api", "api")]
    [InlineData(@"D:\Work\Api\x", @"D:\Work\Api\x")]
    public void On_Windows_folders_are_told_apart_without_case_and_labels_have_forward_slashes(string location, string expected) =>
        Assert.Equal(expected, CoverageFormat.ProjectLabel(location, [new("api", @"C:\Work\Api")], PathRules.Windows));

    /// <summary>A key of the store without a path in it ("plain") is shown too.</summary>
    [Fact]
    public void What_is_not_an_absolute_path_reads_as_itself()
    {
        Assert.Equal("plain", CoverageFormat.ProjectLabel("plain", [new("web", "/repo")], PathRules.Posix));
        Assert.Equal("", CoverageFormat.ProjectLabel("", [new("web", "/repo")], PathRules.Posix));
        Assert.Equal("/repo/a", CoverageFormat.ProjectLabel("/repo/a", [new("odd", "repo")], PathRules.Posix));
    }

    private static FileSummary Summary(
        (int Covered, int Total) statements, (int Covered, int Total) branches = default, (int Covered, int Total) declarations = default) =>
        new(new(statements.Covered, statements.Total), new(branches.Covered, branches.Total), new(declarations.Covered, declarations.Total));
}
