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
    public static double Fraction(FileSummary summary, DisplayedPercent displayed) => throw new NotImplementedException();

    /// <summary>A fraction with two decimals: <c>71.43%</c>. What is below full coverage never reads as <c>100.00%</c>.</summary>
    public static string Percent(double fraction) => throw new NotImplementedException();

    /// <summary>The counts, to compare with what the tool printed: <c>3/4 statements/lines, 1/2 branches, 1/1 functions</c>.</summary>
    public static string Counts(FileSummary summary) => throw new NotImplementedException();

    /// <summary>The file or folder a key of the store stands for.</summary>
    public static string KeyPath(string key) => throw new NotImplementedException();

    /// <summary>
    /// How the place of a project reads: the name of the innermost folder that holds it and the path inside it, with forward slashes. A place
    /// outside every folder reads as itself.
    /// </summary>
    public static string ProjectLabel(string location, IReadOnlyList<NamedFolder> folders, PathRules? rules = null) =>
        throw new NotImplementedException();
}
