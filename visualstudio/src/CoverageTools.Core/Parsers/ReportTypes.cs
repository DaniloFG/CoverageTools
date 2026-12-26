namespace CoverageTools.Core.Parsers;

public enum ReportFormat
{
    Istanbul,
    Cobertura,
    Lcov,
    CoveragePy,
}

public static class ReportFormats
{
    /// <summary>When a run leaves reports of several formats, the first of these is the one that counts.</summary>
    public static IReadOnlyList<ReportFormat> Priority { get; } =
        [ReportFormat.Istanbul, ReportFormat.Cobertura, ReportFormat.Lcov, ReportFormat.CoveragePy];

    /// <summary>The name the TypeScript engine, the golden files and the keys of the store use.</summary>
    public static string NameOf(ReportFormat format) => format switch
    {
        ReportFormat.Istanbul => "istanbul",
        ReportFormat.Cobertura => "cobertura",
        ReportFormat.Lcov => "lcov",
        ReportFormat.CoveragePy => "coveragepy",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    /// <summary>The format of a report, from its file name alone; null for a name that is not a report's.</summary>
    public static ReportFormat? Of(string reportPath)
    {
        var name = reportPath.Substring(reportPath.LastIndexOfAny(['/', '\\']) + 1);
        if (name.Equals(".coverage", StringComparison.OrdinalIgnoreCase)) return ReportFormat.CoveragePy;
        if (EndsWith(".json")) return ReportFormat.Istanbul;
        if (EndsWith(".info") || EndsWith(".lcov")) return ReportFormat.Lcov;
        if (EndsWith(".xml")) return ReportFormat.Cobertura;
        return null;

        bool EndsWith(string extension) => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Where a report was read, to find the files it names.</summary>
/// <param name="ReportDirectory">Relative paths are tried against it.</param>
/// <param name="Roots">Relative paths are tried against each: the owning project's first.</param>
/// <param name="FileExists">Asked with a normalized absolute path.</param>
/// <param name="Rules">The rules of all these paths.</param>
public sealed record ParseContext(string ReportDirectory, IReadOnlyList<string> Roots, Func<string, bool> FileExists, PathRules Rules)
{
    /// <summary>
    /// Where each of <see cref="Roots"/> really is, in their order: a tool may write that for one that was opened by the letter of a network drive, or
    /// through a link.
    /// </summary>
    public Lazy<IReadOnlyList<string>>? RealRoots { get; init; }
}

/// <summary>What a report says.</summary>
/// <param name="Files">One entry per source file, in ordinal order of path.</param>
/// <param name="Signature">What the report covers (the package names of a Cobertura one); "" when its format does not tell.</param>
/// <param name="Dropped">How many distinct files were not found on the disk. They are in <paramref name="Files"/>, unless none was found.</param>
public sealed record ParsedReport(IReadOnlyList<FileCoverage> Files, string Signature, int Dropped);

/// <summary>The report is malformed or cut short: it may still be being written, so it is worth another try.</summary>
public sealed class ReportParseException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The file is no coverage report of the format its name says.</summary>
public sealed class NotCoverageReportException(string message) : Exception(message);

/// <summary>Reads reports from the disk.</summary>
/// <remarks>Safe on several threads at once. It reads and parses on the calling thread, which is never the UI thread.</remarks>
public interface IReportLoader
{
    /// <summary>Reads one report. An I/O failure other than a file that is gone comes as it is.</summary>
    /// <exception cref="ReportParseException">Empty, cut short or gone: worth another try.</exception>
    /// <exception cref="NotCoverageReportException">Not a report.</exception>
    /// <exception cref="OperationCanceledException">The reading was cancelled.</exception>
    ParsedReport Load(string reportPath, IReadOnlyList<string> roots, CancellationToken cancellationToken = default);
}
