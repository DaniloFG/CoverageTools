namespace CoverageTools.Core.Tests.Model;

/// <summary>Coverage of whole lines, which is all that most tests need.</summary>
internal static class Files
{
    public static FileCoverage Of(string path, params (uint Line, uint Count)[] lines)
    {
        var builder = new FileBuilder(path);
        foreach (var (line, count) in lines) builder.AddLine(line, count);
        return builder.Build();
    }

    public static (uint Line, uint Count)[] LinesOf(FileCoverage file) =>
        file.Statements.Select(statement => (statement.StartLine, statement.Count)).ToArray();

    /// <summary>Files in folders of a hundred, each with the lines from 1 on, every fifth of them not covered.</summary>
    public static FileCoverage[] Many(int count, int lines, string root = "/w", uint hits = 1) => Enumerable.Range(0, count)
        .Select(i => Of(
            $"{root}/src/Company.Product.Module{i / 100:D3}/Features/File{i:D5}.cs",
            Enumerable.Range(1, lines).Select(line => ((uint)line, line % 5 == 0 ? 0 : hits)).ToArray()))
        .ToArray();
}
