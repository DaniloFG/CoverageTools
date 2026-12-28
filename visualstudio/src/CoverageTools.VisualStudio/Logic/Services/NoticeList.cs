using CoverageTools.Core.Runner;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>The notices of a <see cref="ServiceState"/>: the worst first, those as bad as each other in the order they came, and none twice.</summary>
internal static class NoticeList
{
    public static IReadOnlyList<Notice> With(this IReadOnlyList<Notice> notices, Notice notice) =>
        notices.Contains(notice) ? notices : [.. notices.Append(notice).OrderByDescending(each => each.Severity)];

    public static IReadOnlyList<Notice> Without(this IReadOnlyList<Notice> notices, Notice notice) =>
        notices.Contains(notice) ? [.. notices.Where(each => each != notice)] : notices;
}
