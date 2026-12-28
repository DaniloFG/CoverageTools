using System.Globalization;
using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Tests.Parsers;

public class ReportNumbersTests
{
    [Theory]
    [InlineData("0", 0)]
    [InlineData("12", 12)]
    [InlineData("007", 7)]
    [InlineData("9007199254740993", 9007199254740992)]
    [InlineData("99999999999999999999999", 1e23)]
    [InlineData("0.6666", 0.6666)]
    [InlineData("2.9", 2.9)]
    [InlineData(".5", 0.5)]
    [InlineData("5.", 5)]
    [InlineData("-5", -5)]
    [InlineData("+5", 5)]
    [InlineData("1e3", 1000)]
    [InlineData("25E-1", 2.5)]
    [InlineData(" 5 ", 5)]
    [InlineData("\t\n5\ufeff\u00a0", 5)]
    [InlineData("", 0)]
    [InlineData("  ", 0)]
    [InlineData("Infinity", double.PositiveInfinity)]
    [InlineData("-Infinity", double.NegativeInfinity)]
    [InlineData("1e400", double.PositiveInfinity)]
    [InlineData("-1e400", double.NegativeInfinity)]
    [InlineData("1e99999999999", double.PositiveInfinity)]
    [InlineData("1e-400", 0)]
    [InlineData(null, double.NaN)]
    [InlineData("x", double.NaN)]
    [InlineData("5x", double.NaN)]
    [InlineData("0,6666", double.NaN)]
    [InlineData("1,000", double.NaN)]
    [InlineData("1 000", double.NaN)]
    [InlineData("1_000", double.NaN)]
    [InlineData("(5)", double.NaN)]
    [InlineData("5-", double.NaN)]
    [InlineData("- 5", double.NaN)]
    [InlineData("$5", double.NaN)]
    [InlineData(".", double.NaN)]
    [InlineData("+", double.NaN)]
    [InlineData("e5", double.NaN)]
    [InlineData("5e", double.NaN)]
    [InlineData("5e+", double.NaN)]
    [InlineData("1.2.3", double.NaN)]
    [InlineData("NaN", double.NaN)]
    [InlineData("infinity", double.NaN)]
    [InlineData("\u0665", double.NaN)]
    [InlineData("\u00855", double.NaN)]
    public void Reads_a_text_that_is_a_number(string? text, double expected) => InEveryCulture(() =>
        Assert.Equal(expected, ReportNumbers.Number(text)));

    [Theory]
    [InlineData("12", 12)]
    [InlineData("12abc", 12)]
    [InlineData("12,abc", 12)]
    [InlineData(" 8", 8)]
    [InlineData("\ufeff8", 8)]
    [InlineData("+7", 7)]
    [InlineData("-3", -3)]
    [InlineData("1.9", 1)]
    [InlineData("1e3", 1)]
    [InlineData("0011", 11)]
    [InlineData("0x10", 0)]
    [InlineData("999999999999999", 999999999999999)]
    [InlineData("", double.NaN)]
    [InlineData(" ", double.NaN)]
    [InlineData("-", double.NaN)]
    [InlineData("+ 7", double.NaN)]
    [InlineData("x", double.NaN)]
    [InlineData(",5", double.NaN)]
    [InlineData("\u0665", double.NaN)]
    public void Reads_the_whole_number_a_text_begins_with(string text, double expected) => InEveryCulture(() =>
    {
        Assert.Equal(expected, ReportNumbers.LeadingInteger(text));
        Assert.Equal(expected, ReportNumbers.LeadingInteger("DA:" + text, 3));
    });

    /// <summary>A record holds no count beyond 32 bits: of what is larger, only that matters.</summary>
    [Fact]
    public void A_whole_number_that_is_too_large_is_about_right()
    {
        Assert.InRange(ReportNumbers.LeadingInteger("99999999999999999999"), 0.999e20, 1.001e20);
        Assert.InRange(ReportNumbers.LeadingInteger("-99999999999999999999"), -1.001e20, -0.999e20);
    }

    [Fact]
    public void A_very_long_number_takes_no_long_time()
    {
        var digits = new string('9', 400_000);
        Assert.Equal(double.PositiveInfinity, ReportNumbers.LeadingInteger(digits));
        Assert.Equal(double.PositiveInfinity, ReportNumbers.Number(digits));
        Assert.Equal(double.NaN, ReportNumbers.Number(digits + "x"));
        Assert.Equal(0, ReportNumbers.Number("0." + new string('0', 400_000)));
    }

    private static void InEveryCulture(Action check)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            foreach (var culture in new[] { "", "pt-BR", "ar-SA", "fa-IR", "sv-SE" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                check();
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
