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
    public string Description => State switch
    {
        LineState.NotCovered => "Not covered",
        LineState.PartiallyCovered => FormattableString.Invariant($"Partially covered: {CoveredBranches} of {TotalBranches} branches"),
        _ => FormattableString.Invariant($"Covered, {Hits} {(Hits == 1 ? "hit" : "hits")}"),
    };
}

/// <summary>The lines of a file that have coverage. Pure; any thread.</summary>
/// <remarks>
/// A line has a status when a statement starts on it or a branch is on it. It ran as often as the statement on it that ran most, once the records
/// of the same place are added up; a line with branches only, as often as all their arms together. A record that says no line (line 0) has none.
/// </remarks>
public static class LineStatuses
{
    /// <summary>In ascending order of line, one entry per line.</summary>
    public static IReadOnlyList<LineStatus> Of(FileCoverage file)
    {
        var lines = new List<LineStatus>();
        var (statements, branches) = (file.StatementArray, file.BranchArray);
        var (statement, branch) = (0, 0);
        while (statement < statements.Length || branch < branches.Length)
        {
            var line = Math.Min(
                statement < statements.Length ? statements[statement].StartLine : uint.MaxValue,
                branch < branches.Length ? branches[branch].Line : uint.MaxValue);
            if (line > int.MaxValue) break;

            uint? ran = null;
            while (statement < statements.Length && statements[statement].StartLine == line)
                ran = Math.Max(ran ?? 0, CountOfPlace(statements, ref statement));

            var (arms, covered, total) = (0u, 0, 0);
            while (branch < branches.Length && branches[branch].Line == line)
            {
                var count = CountOfPlace(branches, ref branch);
                arms = CoverageCounts.Add(arms, count);
                if (count > 0) covered++;
                total++;
            }

            if (line == 0) continue;
            var hits = ran ?? arms;
            var state = hits == 0 ? LineState.NotCovered : covered < total ? LineState.PartiallyCovered : LineState.Covered;
            lines.Add(new LineStatus((int)line, state, hits, covered, total));
        }
        return lines;
    }

    /// <summary>The first line that is not covered; null when there is none. A file opens there.</summary>
    public static int? FirstUncovered(IReadOnlyList<LineStatus> lines) => NextUncovered(lines, 0);

    /// <summary>
    /// The line to go to from <paramref name="line"/>: the first line of the next group of lines that are not covered, or of the first group
    /// after the end of the file. Only a line that ran, in whole or in part, ends a group: blank lines and braces do not. Null when every
    /// line is covered.
    /// </summary>
    /// <param name="lines">In ascending order of line.</param>
    public static int? NextUncovered(IReadOnlyList<LineStatus> lines, int line)
    {
        int? first = null;
        foreach (var group in GroupsOf(lines))
        {
            if (group.First > line) return group.First;
            first ??= group.First;
        }
        return first;
    }

    /// <summary>
    /// <see cref="NextUncovered"/>, upwards: the first line of the group before the one the caret is in, or of the nearest group above when it
    /// is in none.
    /// </summary>
    public static int? PreviousUncovered(IReadOnlyList<LineStatus> lines, int line)
    {
        int? above = null, last = null;
        foreach (var group in GroupsOf(lines))
        {
            if (group.Last < line) above = group.First;
            last = group.First;
        }
        return above ?? last;
    }

    private static IEnumerable<(int First, int Last)> GroupsOf(IReadOnlyList<LineStatus> lines)
    {
        (int First, int Last)? group = null;
        foreach (var line in lines)
        {
            if (line.State == LineState.NotCovered)
            {
                group = (group?.First ?? line.Line, line.Line);
            }
            else if (group is { } ended)
            {
                yield return ended;
                group = null;
            }
        }
        if (group is { } open) yield return open;
    }

    /// <summary>The count of the place that the record at <paramref name="at"/> is about, which moves on to the next place.</summary>
    private static uint CountOfPlace<T>(T[] records, ref int at)
        where T : struct, ICountedRecord<T>
    {
        var place = records[at];
        var count = 0u;
        for (; at < records.Length && records[at].CompareKeyTo(place) == 0; at++) count = CoverageCounts.Add(count, records[at].Count);
        return count;
    }
}
