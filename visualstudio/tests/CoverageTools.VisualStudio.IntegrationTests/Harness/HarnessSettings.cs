using System.Drawing;
using System.Globalization;
using System.IO;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>What the harness is told from outside, by environment variables.</summary>
public static class HarnessSettings
{
    public const string VsixVariable = "COVERAGE_TOOLS_VSIX";
    public const string MajorVersionVariable = "COVERAGE_TOOLS_VS_MAJOR";
    public const string ResultsVariable = "COVERAGE_TOOLS_TEST_RESULTS";
    public const string ScreenVariable = "COVERAGE_TOOLS_SCREEN";
    public const string SolutionsVariable = "COVERAGE_TOOLS_SOLUTIONS";

    private static readonly Lazy<string> Results = new(() => Directory.CreateDirectory(
        Read(ResultsVariable) ?? Path.Combine(Path.GetTempPath(), "CoverageTools.IntegrationTests")).FullName);

    /// <summary>The .vsix to install; without it the harness cannot start.</summary>
    public static string VsixPath => Path.GetFullPath(Read(VsixVariable)
        ?? throw new InvalidOperationException($"Set {VsixVariable} to the .vsix that the tests install."));

    /// <summary>17 for Visual Studio 2022, 18 for 2026; null for the newest one installed.</summary>
    public static int? MajorVersion => Read(MajorVersionVariable) is { } text ? int.Parse(text, CultureInfo.InvariantCulture) : null;

    /// <summary>Where logs and photographs go.</summary>
    public static string ResultsDirectory => Results.Value;

    /// <summary>
    /// Where the copy of the solution goes, in a folder of its own name that must not be there yet: for photographs, which show it. Null for a new
    /// temporary folder.
    /// </summary>
    public static string? SolutionsDirectory => Read(SolutionsVariable);

    /// <summary>The screen size to ask Windows for, as "1920x1080". Null leaves the screen alone: only a build machine sets it.</summary>
    public static Size? Screen
    {
        get
        {
            if (Read(ScreenVariable)?.Split('x') is not { } parts)
            {
                return null;
            }

            return parts.Length == 2 && int.TryParse(parts[0], out var width) && int.TryParse(parts[1], out var height)
                ? new Size(width, height)
                : throw new InvalidOperationException($"{ScreenVariable} must look like 1920x1080.");
        }
    }

    private static string? Read(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { } value && !string.IsNullOrWhiteSpace(value) ? value : null;
}
