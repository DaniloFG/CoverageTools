namespace CoverageTools.Core.Parsers;

/// <summary>LCOV tracefiles: <c>lcov.info</c> and <c>*.lcov</c>.</summary>
/// <remarks>Stateless; any thread but the UI thread: a large report takes a while.</remarks>
public static class Lcov
{
    /// <exception cref="ReportParseException">Malformed or cut short.</exception>
    /// <exception cref="NotCoverageReportException">No record in the whole text.</exception>
    /// <exception cref="OperationCanceledException">The parsing was cancelled.</exception>
    public static ParsedReport Parse(string text, ParseContext context, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
