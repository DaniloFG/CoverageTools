namespace CoverageTools.Core.Parsers;

/// <summary>Istanbul's <c>coverage-final.json</c>, as Jest, Vitest, c8 and nyc write it.</summary>
/// <remarks>Stateless; any thread but the UI thread: a large report takes a while.</remarks>
public static class Istanbul
{
    /// <exception cref="ReportParseException">Malformed or cut short.</exception>
    /// <exception cref="NotCoverageReportException">Another kind of JSON.</exception>
    /// <exception cref="OperationCanceledException">The parsing was cancelled.</exception>
    public static ParsedReport Parse(string text, ParseContext context, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
