using System.Globalization;

namespace CoverageTools.Core.Tests.Logic.Editor;

/// <summary>Marks in few letters: <c>2+ 5- 7~</c> is line 2 covered, 5 not covered, and 7 covered in part.</summary>
internal static class Marks
{
    public static IReadOnlyList<LineStatus> Of(string marks) =>
        marks.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(mark => One(int.Parse(mark[..^1], CultureInfo.InvariantCulture), mark[^1]))
            .ToArray();

    public static LineStatus One(int line, char state) => state switch
    {
        '+' => new LineStatus(line, LineState.Covered, 1, 0, 0),
        '~' => new LineStatus(line, LineState.PartiallyCovered, 1, 1, 2),
        '-' => new LineStatus(line, LineState.NotCovered, 0, 0, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "One of + ~ -"),
    };

    public static string Text(IEnumerable<LineStatus> marks) => string.Join(" ", marks.Select(mark => $"{mark.Line}{Letter(mark.State)}"));

    public static char Letter(LineState state) => state switch
    {
        LineState.Covered => '+',
        LineState.PartiallyCovered => '~',
        _ => '-',
    };
}
