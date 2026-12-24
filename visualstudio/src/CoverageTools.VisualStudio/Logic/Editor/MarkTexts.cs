using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Editor;

/// <summary>What the editor says of several lines at once. Of one line it says its <see cref="LineStatus.Description"/>.</summary>
internal static class MarkTexts
{
    /// <summary>What a screen reader says of the margin: <c>Coverage: 5 covered, 1 partially covered, 2 not covered</c>.</summary>
    public static string MarginName(IReadOnlyList<LineStatus> marks) =>
        $"Coverage: {string.Join(", ", CountsOf(marks).Select(TextOf))}";

    /// <summary>The tooltip of lines that are folded into one row, without the counts that are 0: <c>Lines 10-20: 5 covered, 2 not covered</c>.</summary>
    public static string FoldedLines(int first, int last, IReadOnlyList<LineStatus> marks) =>
        FormattableString.Invariant($"Lines {first}-{last}: {string.Join(", ", CountsOf(marks).Where(kind => kind.Count > 0).Select(TextOf))}");

    private static IEnumerable<(int Count, string Kind)> CountsOf(IReadOnlyList<LineStatus> marks)
    {
        yield return (marks.Count(mark => mark.State == LineState.Covered), "covered");
        yield return (marks.Count(mark => mark.State == LineState.PartiallyCovered), "partially covered");
        yield return (marks.Count(mark => mark.State == LineState.NotCovered), "not covered");
    }

    private static string TextOf((int Count, string Kind) lines) => FormattableString.Invariant($"{lines.Count} {lines.Kind}");
}
