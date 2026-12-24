using System.Text;

namespace CoverageTools.Core.Parsers;

/// <summary>
/// Reads a report from the disk, in UTF-8 or, by its byte order mark, in UTF-16, and parses it by the format its name says
/// (see <see cref="ReportFormats.Of"/>).
/// </summary>
public sealed class ReportLoader : IReportLoader
{
    private const int BufferSize = 64 * 1024;

    /// <inheritdoc />
    public ParsedReport Load(string reportPath, IReadOnlyList<string> roots, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var format = ReportFormats.Of(reportPath) ?? throw new NotCoverageReportException($"Not a known coverage report name: {reportPath}");
        if (format == ReportFormat.CoveragePy)
            throw new ReportParseException("A coverage.py data file must be converted to XML before it is loaded");

        var rules = PathRules.Current;
        var directory = rules.DirName(reportPath);
        var context = new ParseContext(directory, roots, path => IsWithinReach(path, directory, roots, rules) && File.Exists(path), rules);

        using var reader = new StreamReader(Open(reportPath), Encoding.UTF8, detectEncodingFromByteOrderMarks: true, BufferSize);
        var text = new ReportText(reader, cancellationToken);
        if (!text.SkipBlankLines()) throw new ReportParseException($"The report is empty: {reportPath}");
        return format switch
        {
            ReportFormat.Istanbul => Istanbul.Parse(text, context, cancellationToken),
            ReportFormat.Lcov => Lcov.ParseFile(text, context, cancellationToken),
            _ => Cobertura.ParseFile(text, context, cancellationToken),
        };
    }

    /// <summary>
    /// Whether a report may have a file looked for there. On Windows, to ask a server for a file is to tell it who is asking, and a report can name any
    /// server: only one where the report itself or a root is will do. The same goes for a device.
    /// </summary>
    /// <param name="path">Absolute and normalized.</param>
    internal static bool IsWithinReach(string path, string directory, IReadOnlyList<string> roots, PathRules rules)
    {
        return ServerOf(path) is not { } server || IsAt(directory) || roots.Any(IsAt);

        bool IsAt(string place) => string.Equals(ServerOf(rules.Canonical(place)), server, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The server of <c>\\server\share\…</c>; null for a path on a drive.</summary>
    private static string? ServerOf(string path)
    {
        if (!path.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        var parts = path.Split('\\');
        // The server comes later in the long form, "\\?\UNC\server\share", which also has the drives and the devices: "\\?\C:\w", "\\.\pipe\name".
        return parts[2] is "?" or "." ? string.Join(@"\", parts.Skip(2).Take(3)) : parts[2];
    }

    private static FileStream Open(string path)
    {
        try
        {
            // Whoever writes the report may go on writing it, and delete it, while it is read.
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // Tools delete a report and write it again.
            throw new ReportParseException($"The report disappeared before it was read: {path}", e);
        }
    }
}
