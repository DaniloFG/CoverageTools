namespace CoverageTools.Core.Parsers;

/// <summary>Where the paths written in a report lead. Any thread but the UI thread: it asks the disk.</summary>
public static class ReportPaths
{
    /// <summary>
    /// The existing file a path of a report names; null when there is none. An absolute path is taken as it is. A relative one is tried
    /// under each source, under the directory of the report and its ancestors, and under each root, in this order. What follows the prefix
    /// of a deterministic build (<c>/_/</c>) is tried in the same directories.
    /// </summary>
    /// <param name="sources">The <c>&lt;source&gt;</c> directories of the report.</param>
    public static string? Resolve(string raw, IReadOnlyList<string> sources, ParseContext context) => throw new NotImplementedException();

    /// <summary>Where a path that names no existing file would be: as it is, or under the first source or the first root.</summary>
    public static string Expected(string raw, IReadOnlyList<string> sources, ParseContext context) => throw new NotImplementedException();
}
