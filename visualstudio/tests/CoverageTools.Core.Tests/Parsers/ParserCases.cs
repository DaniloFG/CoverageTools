using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Parsers;

/// <summary>Where the reports of these tests are, and what the tests look at in what was read.</summary>
internal static class ParserCases
{
    /// <summary>A report in <paramref name="directory"/>, with only these files on the disk, named exactly.</summary>
    public static ParseContext Context(string directory, string[] roots, string[] existing, PathRules? rules = null) =>
        new(directory, roots, new HashSet<string>(existing, StringComparer.Ordinal).Contains, rules ?? PathRules.Posix);

    /// <summary>A real report of the TypeScript tests.</summary>
    public static string Fixture(string folder, string name) => File.ReadAllText(Path.Combine(Repository.Fixtures, folder, name));

    public static IEnumerable<string> Paths(ParsedReport report) => report.Files.Select(file => file.Path);

    /// <summary>The whole lines of a file.</summary>
    public static IEnumerable<(uint Line, uint Count)> Lines(FileCoverage file) =>
        file.Statements.Where(statement => statement.EndLine == 0).Select(statement => (statement.StartLine, statement.Count));

    public static IEnumerable<(string Name, uint Line, uint Count)> Declarations(FileCoverage file) =>
        file.Declarations.Select(declaration => (declaration.Name, declaration.StartLine, declaration.Count));

    public static FileSummary Totals(IEnumerable<FileCoverage> files) =>
        files.Aggregate(default(FileSummary), (sum, file) => sum + file.Summary);
}
