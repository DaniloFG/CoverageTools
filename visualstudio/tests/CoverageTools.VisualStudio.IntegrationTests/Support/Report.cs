using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>What a report of coverage says of its files, read without anything of the extension: what the extension shows has to be this.</summary>
/// <param name="files">By their full path.</param>
public sealed class Report(IReadOnlyDictionary<string, IReadOnlyList<ReportedLine>> files)
{
    private static readonly Regex Conditions = new(@"\((\d+)/(\d+)\)", RegexOptions.CultureInvariant);

    public IReadOnlyDictionary<string, IReadOnlyList<ReportedLine>> Files { get; } = files;

    public static Report ReadCobertura(string path)
    {
        var report = XDocument.Load(path);
        var source = report.Descendants("source").FirstOrDefault()?.Value ?? "";

        // Each method has its lines too: they are the ones of the class again.
        return Of(report.Descendants("class").SelectMany(type => type.Element("lines")!.Elements("line").Select(line =>
        {
            var conditions = Conditions.Match((string?)line.Attribute("condition-coverage") ?? "");
            return (
                Path.Combine(source, (string)type.Attribute("filename")!),
                new ReportedLine(
                    (int)line.Attribute("number")!,
                    (int)line.Attribute("hits")!,
                    conditions.Success ? Number(conditions.Groups[1].Value) : 0,
                    conditions.Success ? Number(conditions.Groups[2].Value) : 0));
        })));
    }

    /// <param name="path">The report.</param>
    /// <param name="directory">Where the tool ran: its paths start there.</param>
    public static Report ReadLcov(string path, string directory)
    {
        var lines = new List<(string, ReportedLine)>();
        var file = "";
        foreach (var record in File.ReadLines(path))
        {
            var colon = record.IndexOf(':');
            var fields = record.Substring(colon + 1).Split(',');
            switch (colon < 0 ? "" : record.Substring(0, colon))
            {
                case "SF":
                    file = Path.Combine(directory, record.Substring(colon + 1));
                    break;
                case "DA":
                    lines.Add((file, new ReportedLine(Number(fields[0]), Number(fields[1]), 0, 0)));
                    break;
                case "BRDA":
                    lines.Add((file, new ReportedLine(Number(fields[0]), 0, fields[3] is "-" or "0" ? 0 : 1, 1)));
                    break;
            }
        }

        return Of(lines);
    }

    /// <summary>The files of all the reports. Of one that several have, what the last of them says.</summary>
    public static Report Join(params Report[] reports) => new(reports
        .SelectMany(report => report.Files)
        .GroupBy(file => file.Key, file => file.Value, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(file => file.Key, file => file.Last(), StringComparer.OrdinalIgnoreCase));

    private static Report Of(IEnumerable<(string Path, ReportedLine Line)> records) => new(records
        .GroupBy(record => Path.GetFullPath(record.Path), record => record.Line, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(
            file => file.Key,
            file => (IReadOnlyList<ReportedLine>)file
                .GroupBy(line => line.Number)
                .Select(line => new ReportedLine(
                    line.Key,
                    line.Sum(record => record.Hits),
                    line.Sum(record => record.CoveredBranches),
                    line.Sum(record => record.Branches)))
                .OrderBy(line => line.Number)
                .ToArray(),
            StringComparer.OrdinalIgnoreCase));

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
}

/// <param name="Number">Counting from 1.</param>
/// <param name="Hits">How often it ran.</param>
/// <param name="CoveredBranches">How many of the ways it can go were taken.</param>
/// <param name="Branches">In how many ways it can go; 0 where there is no choice.</param>
public sealed record ReportedLine(int Number, int Hits, int CoveredBranches, int Branches);
