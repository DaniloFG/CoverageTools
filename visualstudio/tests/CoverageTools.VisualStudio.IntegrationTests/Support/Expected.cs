using System.Globalization;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>How the extension has to say what a report has.</summary>
/// <param name="shop">The solution.</param>
/// <param name="report">What the tools say of it.</param>
public sealed class Expected(Shop shop, Report report)
{
    /// <summary>The same, once a project has run again and says something else.</summary>
    public Expected With(Report changed) => new(shop, Report.Join(report, changed));

    /// <summary>The title of the window. It is about all the files, whatever the filter.</summary>
    public string Caption => $"Coverage - {Percent(LinesOf(""))}";

    /// <summary>The files, from the folder of the solution.</summary>
    public IEnumerable<string> Files => report.Files.Keys.Select(shop.RelativePathOf);

    /// <summary>What the window says above the list: the sum of the files that have the text in their path.</summary>
    public string Total(string filter = "") => Describe("Total", LinesOf("", filter));

    /// <summary>What a row says: a file, or a folder with the sum of the files in it that have the text in their path.</summary>
    /// <param name="name">What the row calls it.</param>
    /// <param name="path">Where it is, from the folder of the solution.</param>
    /// <param name="filter">What is in the filter box.</param>
    public string Row(string name, string path, string filter = "") => Describe(name, LinesOf(path, filter));

    /// <summary>What a line of the editor says, by its number. A line without code is not there.</summary>
    public IReadOnlyDictionary<int, (Mark Mark, string Tip)> Marks(string file) => report.Files[shop.PathOf(file)].ToDictionary(
        line => line.Number,
        line => line switch
        {
            { Hits: 0 } => (Mark.NotCovered, "Not covered"),
            _ when line.CoveredBranches < line.Branches => (Mark.PartiallyCovered, $"Partially covered: {line.CoveredBranches} of {line.Branches} branches"),
            _ => (Mark.Covered, $"Covered, {line.Hits} {(line.Hits == 1 ? "hit" : "hits")}"),
        });

    /// <summary>What the stripe beside the text says as a whole.</summary>
    public string Margin(string file)
    {
        var marks = Marks(file).Values.ToLookup(line => line.Mark);
        return $"Coverage: {marks[Mark.Covered].Count()} covered, {marks[Mark.PartiallyCovered].Count()} partially covered, "
            + $"{marks[Mark.NotCovered].Count()} not covered";
    }

    private static string Describe(string name, IReadOnlyCollection<ReportedLine> lines)
    {
        var branches = lines.Sum(line => line.Branches);
        var text = $"{name}: {Percent(lines)}, {lines.Count(line => line.Hits > 0)}/{lines.Count} lines";
        return branches == 0 ? text : $"{text}, {lines.Sum(line => line.CoveredBranches)}/{branches} branches";
    }

    private static string Percent(IReadOnlyCollection<ReportedLine> lines) => string.Format(
        CultureInfo.InvariantCulture,
        "{0:0.00}%",
        Math.Round(100m * lines.Count(line => line.Hits > 0) / lines.Count, 2, MidpointRounding.AwayFromZero));

    private IReadOnlyCollection<ReportedLine> LinesOf(string path, string filter = "") => report.Files
        .Select(file => (Path: shop.RelativePathOf(file.Key), Lines: file.Value))
        .Where(file => path.Length == 0 || file.Path == path || file.Path.StartsWith(path + "/", StringComparison.Ordinal))
        .Where(file => file.Path.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
        .SelectMany(file => file.Lines)
        .ToArray();
}

/// <summary>How a line is marked.</summary>
public enum Mark
{
    Covered,
    PartiallyCovered,
    NotCovered,
}
