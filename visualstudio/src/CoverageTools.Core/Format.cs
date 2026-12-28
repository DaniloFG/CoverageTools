using System.Globalization;

namespace CoverageTools.Core;

/// <summary>Which of the three counts a percentage is of.</summary>
public enum DisplayedPercent
{
    /// <summary>Statements, branches and functions added together: what VS Code shows unless told otherwise.</summary>
    TotalCoverage,
    Statement,

    /// <summary>The lowest of the three.</summary>
    Minimum,
}

/// <summary>How coverage reads to the user. Pure; any thread; the same in every culture.</summary>
public static class CoverageFormat
{
    /// <summary>The covered part, from 0 to 1. With nothing to count it is 1. A kind with no records is left out.</summary>
    public static double Fraction(FileSummary summary, DisplayedPercent displayed)
    {
        var (statements, branches, declarations) = summary;
        return displayed switch
        {
            DisplayedPercent.Statement => Fraction(statements.Covered, statements.Total),
            // Without records a kind is 1, so that it is never the lowest.
            DisplayedPercent.Minimum => Math.Min(
                Fraction(statements.Covered, statements.Total),
                Math.Min(Fraction(branches.Covered, branches.Total), Fraction(declarations.Covered, declarations.Total))),
            _ => Fraction(
                (long)statements.Covered + branches.Covered + declarations.Covered,
                (long)statements.Total + branches.Total + declarations.Total),
        };
    }

    /// <summary>A fraction with two decimals: <c>71.43%</c>. What is below full coverage never reads as <c>100.00%</c>.</summary>
    public static string Percent(double fraction)
    {
        var hundredths = Hundredths(fraction * 100);
        if (hundredths == 100_00 && fraction < 1 - 1e-7) hundredths--;
        return string.Format(CultureInfo.InvariantCulture, "{0}.{1:00}%", hundredths / 100, hundredths % 100);
    }

    /// <summary>The counts, to compare with what the tool printed: <c>3/4 statements/lines, 1/2 branches, 1/1 functions</c>.</summary>
    public static string Counts(FileSummary summary)
    {
        return string.Join(", ", new[]
        {
            Part(summary.Statements, "statements/lines"),
            Part(summary.Branches, "branches"),
            Part(summary.Declarations, "functions"),
        }.Where(part => part.Length > 0));

        static string Part(CoverageCount count, string kind) =>
            count.Total == 0 ? "" : FormattableString.Invariant($"{count.Covered}/{count.Total} {kind}");
    }

    /// <summary>The file or folder a key of the store stands for.</summary>
    public static string KeyPath(string key)
    {
        var separator = key.IndexOf(':');
        if (separator < 0) return key;
        var path = key.Substring(separator + 1);
        if (!key.StartsWith("unowned:", StringComparison.Ordinal)) return path;
        // What follows the last "#" is the signature of the report, which never holds one; the folder may (".../C#/Api/TestResults").
        var signature = path.LastIndexOf('#');
        return signature < 0 ? path : path.Substring(0, signature);
    }

    /// <summary>
    /// How the place of a project reads: the name of the innermost folder that holds it and the path inside it, with forward slashes. A place
    /// outside every folder reads as itself, and so does one in the root of a disk, a folder without a name.
    /// </summary>
    public static string ProjectLabel(string location, IReadOnlyList<NamedFolder> folders, PathRules? rules = null)
    {
        rules ??= PathRules.Current;
        if (!rules.IsAbsolute(location)) return location;

        string? name = null;
        var path = "";
        foreach (var folder in folders)
        {
            if (!rules.IsAbsolute(folder.Path) || rules.RelativeWithin(folder.Path, location) is not { } inside) continue;
            if (name is not null && inside.Length >= path.Length) continue;
            name = folder.Name;
            path = inside;
        }
        if (name is null or "") return location;
        return path.Length == 0 ? name : name + "/" + path.Replace(rules.Separator, '/');
    }

    private static double Fraction(long covered, long total) => total == 0 ? 1 : (double)covered / total;

    /// <summary>
    /// A number from 0 to 100 in hundredths, rounded half up by its exact value. .NET Framework rounds what it prints from 15 digits, and is
    /// one hundredth off where those are a half and the number is not.
    /// </summary>
    private static ulong Hundredths(double value)
    {
        // The value is mantissa / 2^shift.
        var bits = BitConverter.DoubleToInt64Bits(value);
        var shift = 1075 - (int)(bits >> 52);
        if (shift >= 64) return 0;
        var mantissa = ((ulong)bits & ((1UL << 52) - 1)) | (1UL << 52);
        return ((mantissa * 100) + (1UL << (shift - 1))) >> shift;
    }
}
