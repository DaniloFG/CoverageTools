using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Watcher;

/// <summary>Whose a report found on the disk is. Pure; any thread.</summary>
public static class Attribution
{
    /// <summary>
    /// The projects at the nearest directory above a report. Several only when projects share that directory; then those whose tools
    /// write this format, if there are any.
    /// </summary>
    public static IReadOnlyList<Project> OwnersOf(
        string reportPath, IReadOnlyList<Project> projects, ReportFormat? format = null, PathRules? rules = null) =>
        throw new NotImplementedException();

    /// <summary>
    /// The key a report is stored under: that of its project. When projects share a directory and the format does not tell them apart, the format is
    /// added to it (<c>key#format</c>), so that their reports do not replace each other. Null when no project owns the report.
    /// </summary>
    public static string? OwnerKeyOf(string reportPath, IReadOnlyList<Project> projects, PathRules? rules = null) =>
        throw new NotImplementedException();

    /// <summary>
    /// Where the results of a run are: the nearest <c>TestResults</c> directory above a report, so that the folders with a GUID for a name in it
    /// count as one place; otherwise the directory of the report.
    /// </summary>
    public static string ResultsRootOf(string reportPath, PathRules? rules = null) => throw new NotImplementedException();

    /// <summary>The key of a report that no project owns: <c>unowned:&lt;results root&gt;#&lt;signature&gt;</c>.</summary>
    public static string UnownedKey(string reportPath, string signature, PathRules? rules = null) => throw new NotImplementedException();
}
