using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Parsers;

/// <summary>Where the reports of these tests are, and what the tests look at in what was read.</summary>
internal static class ParserCases
{
    private const string File = "parsers.json";

    /// <summary>The method that reads one format.</summary>
    public delegate ParsedReport Parse(string text, ParseContext context, CancellationToken cancellationToken);

    /// <summary>One case of <c>parsers.json</c> whose input is a text: what is read, or the error there is to be.</summary>
    public static void CheckGolden(string section, string name, Parse parse)
    {
        var @case = Golden.Case(File, section, name);
        var place = Golden.File(File)["contexts"]![(string)@case["context"]!]!;
        var context = Context(place, (string?)place["rules"] == "windows" ? PathRules.Windows : PathRules.Posix);
        CheckGolden(@case["expected"]!, () => parse(TextOf(@case), context, CancellationToken.None));
    }

    /// <summary>Compares a report, or the error in its place, with what a golden case expects.</summary>
    /// <param name="root">For a report on the disk: the directory that <c>${root}</c> stands for.</param>
    public static void CheckGolden(JToken expected, Func<ParsedReport> read, string? root = null)
    {
        if (expected["error"] is not { } error)
        {
            var report = Golden.Of(read());
            Golden.Equal(expected, root is null ? report : Golden.Portable(report, PathRules.Current, root));
            return;
        }
        var thrown = Assert.ThrowsAny<Exception>(() => { read(); });
        Assert.Equal((string?)error["type"], thrown switch
        {
            ReportParseException => "ReportParseError",
            NotCoverageReportException => "NotCoverageReportError",
            _ => thrown.GetType().Name,
        });
        // What a tool or a library says differs from one to the other.
        const string Detail = "${detail}";
        var message = (string)error["message"]!;
        var actual = root is null ? thrown.Message : Golden.Portable(thrown.Message, PathRules.Current, root);
        if (message.EndsWith(Detail, StringComparison.Ordinal)) Assert.StartsWith(message.Replace(Detail, ""), actual, StringComparison.Ordinal);
        else Assert.Equal(message, actual);
    }

    /// <summary>The place of a golden case: its directory, its roots, where they really are and the files that exist.</summary>
    public static ParseContext Context(JToken place, PathRules rules)
    {
        var context = Context((string)place["reportDir"]!, Golden.Texts(place["roots"]), Golden.Texts(place["exists"]), rules);
        return place["realRoots"] is { } real ? context with { RealRoots = new(() => Golden.Texts(real)) } : context;
    }

    /// <summary>A report in <paramref name="directory"/>, with only these files on the disk, named exactly.</summary>
    public static ParseContext Context(string directory, string[] roots, string[] existing, PathRules? rules = null) =>
        new(directory, roots, new HashSet<string>(existing, StringComparer.Ordinal).Contains, rules ?? PathRules.Posix);

    /// <summary>A report of the TypeScript tests: made by hand in <c>reports</c>, by the tools themselves in <c>native</c>.</summary>
    public static string Fixture(string folder, string name) => System.IO.File.ReadAllText(Path.Combine(Repository.Fixtures, folder, name));

    public static IEnumerable<string> Paths(ParsedReport report) => report.Files.Select(file => file.Path);

    /// <summary>The whole lines of a file.</summary>
    public static IEnumerable<(uint Line, uint Count)> Lines(FileCoverage file) =>
        file.Statements.Where(statement => statement.EndLine == 0).Select(statement => (statement.StartLine, statement.Count));

    public static IEnumerable<(string Name, uint Line, uint Count)> Declarations(FileCoverage file) =>
        file.Declarations.Select(declaration => (declaration.Name, declaration.StartLine, declaration.Count));

    public static FileSummary Totals(IEnumerable<FileCoverage> files) =>
        files.Aggregate(default(FileSummary), (sum, file) => sum + file.Summary);

    private static string TextOf(JObject @case)
    {
        if (@case["report"] is { } report) return System.IO.File.ReadAllText(Path.Combine(Repository.Root, (string)report!));
        return @case["json"] is { } json ? json.ToString(Formatting.None) : Golden.Text(@case["text"]!);
    }
}
