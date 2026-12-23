namespace CoverageTools.Core.Parsers;

/// <summary>
/// Reads a report from the disk, in UTF-8 or, by its byte order mark, in UTF-16, and parses it by the format its name says
/// (see <see cref="ReportFormats.Of"/>).
/// </summary>
public sealed class ReportLoader : IReportLoader
{
    /// <inheritdoc />
    public ParsedReport Load(string reportPath, IReadOnlyList<string> roots, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
