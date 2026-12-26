using System.Text.RegularExpressions;

namespace CoverageTools.Core.Runner;

/// <summary>Tells a tool that ended with an error for the coverage it found from one whose tests failed. Pure; any thread.</summary>
internal static class CoverageThreshold
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>What Jest, coverage.py, Vitest and c8 print; <see cref="IsBelowRequired"/> is about pytest-cov.</summary>
    private static readonly Regex NotMet = new(
        "coverage threshold for|Coverage failure: total of|does not meet (?:global |per-file )?threshold|fail-under", Options);

    /// <summary>Signs that tests failed too: <c>2 failed</c>, <c>FAILED (failures=1)</c>, <c>3 failing</c>.</summary>
    private static readonly Regex TestsFailed = new(
        @"(?<![A-Za-z0-9_])[1-9][0-9]* (?:failed|failing)(?![A-Za-z0-9_])|FAILED \((?:failures|errors)=|(?<![A-Za-z0-9_])failures=[1-9]", Options);

    /// <summary>Whether a tool says that its coverage threshold was not met, and nothing of tests that failed.</summary>
    public static bool IsAllThatFailed(string output) =>
        (NotMet.IsMatch(output) || output.Split('\n', '\r', '\u2028', '\u2029').Any(IsBelowRequired)) && !TestsFailed.IsMatch(output);

    /// <summary><c>FAIL Required test coverage of 90% not reached.</c></summary>
    private static bool IsBelowRequired(string line)
    {
        const string Required = "Required test coverage of ";
        // The first one does for all of the line: what follows another one follows this one too.
        var start = line.IndexOf(Required, StringComparison.OrdinalIgnoreCase);
        return start >= 0 && line.IndexOf(" not reached", start + Required.Length, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
