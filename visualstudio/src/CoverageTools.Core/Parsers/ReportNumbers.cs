using System.Globalization;

namespace CoverageTools.Core.Parsers;

/// <summary>The numbers in the texts of a report, read alike in every culture and on every .NET.</summary>
internal static class ReportNumbers
{
    /// <summary>The number a text is, blanks around it aside: 0 for a text without anything else, and not a number for any other.</summary>
    public static double Number(string? text)
    {
        if (text is null) return double.NaN;
        var start = 0;
        var end = text.Length;
        while (start < end && IsBlank(text[start])) start++;
        while (end > start && IsBlank(text[end - 1])) end--;
        if (start == end) return 0;

        var at = AfterDigits(text, start, end);
        // Up to 15 digits are exact in a double: this is nearly every number there is.
        if (at == end && end - start <= 15) return LeadingInteger(text, start);

        at = start;
        var isNegative = text[at] == '-';
        if (text[at] is '-' or '+') at++;
        const string Infinity = "Infinity";
        if (string.CompareOrdinal(text, at, Infinity, 0, Infinity.Length) == 0 && at + Infinity.Length == end)
            return isNegative ? double.NegativeInfinity : double.PositiveInfinity;

        var whole = at;
        at = AfterDigits(text, at, end);
        var digits = at - whole;
        if (at < end && text[at] == '.')
        {
            var fraction = at + 1;
            at = AfterDigits(text, fraction, end);
            digits += at - fraction;
        }
        if (digits == 0) return double.NaN;
        if (at < end && text[at] is 'e' or 'E')
        {
            at++;
            if (at < end && text[at] is '-' or '+') at++;
            var exponent = at;
            at = AfterDigits(text, at, end);
            if (at == exponent) return double.NaN;
        }
        if (at < end) return double.NaN;

        // It is a number, so what .NET Framework refuses is only too large for it.
        return double.TryParse(text.Substring(start, end - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number
            : isNegative ? double.NegativeInfinity
            : double.PositiveInfinity;
    }

    /// <summary>
    /// The whole number that comes at <paramref name="start"/>, blanks before it aside; not a number when there is none. What follows it does
    /// not matter.
    /// </summary>
    public static double LeadingInteger(string text, int start = 0)
    {
        while (start < text.Length && IsBlank(text[start])) start++;
        var isNegative = start < text.Length && text[start] == '-';
        if (start < text.Length && text[start] is '-' or '+') start++;

        var number = double.NaN;
        for (; start < text.Length && IsDigit(text[start]); start++) number = (double.IsNaN(number) ? 0 : 10 * number) + (text[start] - '0');
        return isNegative ? -number : number;
    }

    public static bool IsDigit(int c) => c is >= '0' and <= '9';

    /// <summary>What JavaScript takes for white space, in which the numbers of JSON and of reports made with it are.</summary>
    public static bool IsBlank(char c) => c == '\ufeff' || (c != '\u0085' && char.IsWhiteSpace(c));

    private static int AfterDigits(string text, int at, int end)
    {
        while (at < end && IsDigit(text[at])) at++;
        return at;
    }
}
