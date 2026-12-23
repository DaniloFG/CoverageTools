namespace CoverageTools.Core;

public enum LineState
{
    /// <summary>Nothing on the line ran.</summary>
    NotCovered,

    /// <summary>The line ran, but one of its branches never went some way.</summary>
    PartiallyCovered,

    Covered,
}

/// <summary>What the editor shows next to one line.</summary>
/// <param name="Line">Counting from 1.</param>
/// <param name="Hits">How often the line ran.</param>
/// <param name="TotalBranches">How many ways the branches of the line can go; 0 for a line without branches.</param>
public readonly record struct LineStatus(int Line, LineState State, uint Hits, int CoveredBranches, int TotalBranches)
{
    /// <summary>
    /// The tooltip: <c>Covered, 12 hits</c>, <c>Covered, 1 hit</c>, <c>Not covered</c>, <c>Partially covered: 1 of 2 branches</c>.
    /// </summary>
    public string Description => throw new NotImplementedException();
}

/// <summary>The lines of a file that have coverage. Pure; any thread.</summary>
/// <remarks>
/// A line has a status when a statement starts on it or a branch is on it. It ran as often as the statement on it that ran most, once the records
/// of the same place are added up; a line with branches only, as often as all their arms together. A record that says no line (line 0) has none.
/// </remarks>
public static class LineStatuses
{
    /// <summary>In ascending order of line, one entry per line.</summary>
    public static IReadOnlyList<LineStatus> Of(FileCoverage file) => throw new NotImplementedException();

    /// <summary>The first line that is not covered; null when there is none. A file opens there.</summary>
    public static int? FirstUncovered(IReadOnlyList<LineStatus> lines) => throw new NotImplementedException();

    /// <summary>
    /// The line to go to from <paramref name="line"/>: the first line of the next group of lines that are not covered, or of the first group
    /// after the end of the file. Only a line that ran, in whole or in part, ends a group: blank lines and braces do not. Null when every
    /// line is covered.
    /// </summary>
    /// <param name="lines">In ascending order of line.</param>
    public static int? NextUncovered(IReadOnlyList<LineStatus> lines, int line) => throw new NotImplementedException();

    /// <summary><see cref="NextUncovered"/>, upwards: the first line of the group before the one the caret is in.</summary>
    public static int? PreviousUncovered(IReadOnlyList<LineStatus> lines, int line) => throw new NotImplementedException();
}
