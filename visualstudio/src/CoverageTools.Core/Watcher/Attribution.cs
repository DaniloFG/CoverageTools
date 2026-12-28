using CoverageTools.Core.Adapters;
using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Watcher;

/// <summary>Whose a report found on the disk is. Pure; any thread.</summary>
public static class Attribution
{
    private const string TestResults = "TestResults";

    /// <summary>
    /// Whose tools give a report this name when they are not told another: coverlet (.NET), the reporters that Jest, Vitest, nyc and c8 share (Node),
    /// coverage.py and pytest-cov (Python). Those of <c>.cobertura.xml</c> files, which have any name before it, are of .NET.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Ecosystem> EcosystemOfName = new Dictionary<string, Ecosystem>(StringComparer.OrdinalIgnoreCase)
    {
        ["coverage.info"] = Ecosystem.Dotnet,
        ["coverage-final.json"] = Ecosystem.Node,
        ["lcov.info"] = Ecosystem.Node,
        ["cobertura-coverage.xml"] = Ecosystem.Node,
        ["coverage.xml"] = Ecosystem.Python,
        ["coverage.lcov"] = Ecosystem.Python,
        [".coverage"] = Ecosystem.Python,
    };

    /// <summary>
    /// The projects at the nearest directory above a report. Several only when projects share that directory; then those whose tools give a report
    /// that name, if there are any, or else those whose tools write this format, if there are any.
    /// </summary>
    public static IReadOnlyList<Project> OwnersOf(
        string reportPath, IReadOnlyList<Project> projects, ReportFormat? format = null, PathRules? rules = null)
    {
        rules ??= PathRules.Current;
        var report = rules.Normalize(reportPath);
        var nearest = new List<Project>();
        var length = 0;
        foreach (var project in projects)
        {
            var directory = project.Directory;
            if (directory.Length < length || !rules.IsWithin(directory, report)) continue;
            if (directory.Length > length) nearest.Clear();
            length = directory.Length;
            nearest.Add(project);
        }
        if (nearest.Count < 2) return nearest;
        return Of(EcosystemByName(rules.BaseName(report))) ?? Of(EcosystemByFormat(format)) ?? nearest;

        IReadOnlyList<Project>? Of(Ecosystem? ecosystem) =>
            nearest.Where(project => project.Ecosystem == ecosystem).ToArray() is { Length: > 0 } theirs ? theirs : null;
    }

    /// <summary>Whose a report is; null when no project owns it.</summary>
    public static Owner? OwnerOf(string reportPath, IReadOnlyList<Project> projects, PathRules? rules = null)
    {
        var format = ReportFormats.Of(reportPath);
        var owners = OwnersOf(reportPath, projects, format, rules);
        if (owners.Count == 0) return null;
        var key = owners[0].Key;
        return owners.Count == 1 || format is null
            ? new Owner(key, [key])
            : new Owner($"{key}#{ReportFormats.NameOf(format.Value)}", owners.Select(project => project.Key).ToArray());
    }

    /// <summary>
    /// Where the results of a run are: the nearest <c>TestResults</c> directory above a report, so that the folders with a GUID for a name in it
    /// count as one place; otherwise the directory of the report.
    /// </summary>
    public static string ResultsRootOf(string reportPath, PathRules? rules = null)
    {
        rules ??= PathRules.Current;
        var directory = rules.DirName(reportPath);
        for (var at = directory; ;)
        {
            if (rules.BaseName(at).Equals(TestResults, rules.Comparison)) return at;
            var parent = rules.DirName(at);
            if (parent == at) return directory;
            at = parent;
        }
    }

    /// <summary>The key of a report that no project owns: <c>unowned:&lt;results root&gt;#&lt;signature&gt;</c>.</summary>
    public static string UnownedKey(string reportPath, string signature, PathRules? rules = null) =>
        $"unowned:{ResultsRootOf(reportPath, rules)}#{signature}";

    private static Ecosystem? EcosystemByName(string name) =>
        name.EndsWith(".cobertura.xml", StringComparison.OrdinalIgnoreCase) ? Ecosystem.Dotnet
        : EcosystemOfName.TryGetValue(name, out var ecosystem) ? ecosystem
        : null;

    /// <summary>Null for a format that more than one of them writes.</summary>
    private static Ecosystem? EcosystemByFormat(ReportFormat? format) => format switch
    {
        ReportFormat.Istanbul or ReportFormat.Lcov => Ecosystem.Node,
        ReportFormat.CoveragePy => Ecosystem.Python,
        _ => null,
    };
}

/// <param name="Key">
/// The key a report is stored under: that of its project. When projects share a directory and neither the name nor the format of the report tells them
/// apart, the format is added to it (<c>key#format</c>), so that their reports do not replace each other.
/// </param>
/// <param name="Projects">The keys of every project the report may be of.</param>
public sealed record Owner(string Key, IReadOnlyList<string> Projects);
