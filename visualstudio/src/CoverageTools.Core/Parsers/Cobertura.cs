namespace CoverageTools.Core.Parsers;

/// <summary>Cobertura XML, as coverlet, Microsoft.CodeCoverage, coverage.py and Istanbul write it.</summary>
/// <remarks>Stateless; any thread but the UI thread: a large report takes a while.</remarks>
public static class Cobertura
{
    /// <summary>A DTD is skipped and never resolved, so nothing outside the text is read.</summary>
    /// <exception cref="ReportParseException">Malformed or cut short.</exception>
    /// <exception cref="NotCoverageReportException">Another kind of XML.</exception>
    /// <exception cref="OperationCanceledException">The parsing was cancelled.</exception>
    public static ParsedReport Parse(string text, ParseContext context, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
