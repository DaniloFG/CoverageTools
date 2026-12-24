using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Runner;

/// <summary>A report on the disk. It is another one once it has been written again.</summary>
internal sealed record FoundReport(string Path, ReportFormat Format, DateTime Written, long Size);

/// <summary>Finds the reports that the tools of a run leave.</summary>
internal static class ReportSearch
{
    /// <summary>How many folders below the first one are searched, one in the other.</summary>
    private const int DeepestFolder = 8;

    /// <summary>What tools depend on, what they build, and what they make a report from.</summary>
    private static readonly HashSet<string> SkippedFolders = new(StringComparer.Ordinal)
    {
        "node_modules", ".git", ".venv", "venv", "bin", "obj", "tmp", ".nyc_output",
    };

    /// <summary>
    /// The reports in a directory and below it, the best first: by format, then the newest. Only files with the names that tools give their
    /// reports: a run leaves other JSON and XML as well. Links are not followed, and what cannot be read is left out.
    /// </summary>
    public static IReadOnlyList<FoundReport> In(string directory, CancellationToken cancellationToken)
    {
        var found = new List<FoundReport>();
        Search(new DirectoryInfo(directory), 0);
        return found
            .OrderBy(report => ReportFormats.Priority.TakeWhile(format => format != report.Format).Count())
            .ThenByDescending(report => report.Written)
            .ThenBy(report => report.Path, StringComparer.Ordinal)
            .ToArray();

        void Search(DirectoryInfo folder, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var entry in EntriesOf(folder))
            {
                if (entry is DirectoryInfo inner)
                {
                    if (depth < DeepestFolder && !SkippedFolders.Contains(inner.Name) && !IsLink(inner)) Search(inner, depth + 1);
                }
                else if (IsReportName(entry.Name) && !IsLink(entry) && Read((FileInfo)entry) is { } report)
                {
                    found.Add(report);
                }
            }
        }
    }

    private static bool IsReportName(string name)
    {
        return Is("coverage-final.json") || Is("lcov.info") || Is("coverage.xml") || Is("cobertura-coverage.xml")
            || EndsWith(".lcov") || EndsWith(".cobertura.xml");

        bool Is(string report) => name.Equals(report, StringComparison.OrdinalIgnoreCase);

        bool EndsWith(string end) => name.EndsWith(end, StringComparison.OrdinalIgnoreCase);
    }

    private static FileSystemInfo[] EntriesOf(DirectoryInfo folder)
    {
        try
        {
            return folder.GetFileSystemInfos();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static FoundReport? Read(FileInfo file)
    {
        try
        {
            // What a folder of Windows says of a file may be older than the file.
            file.Refresh();
            return ReportFormats.Of(file.Name) is { } format ? new FoundReport(file.FullName, format, file.LastWriteTimeUtc, file.Length) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Whether a file or folder stands for another one. Those of OneDrive do not, though they are marked like links.</summary>
    private static bool IsLink(FileSystemInfo entry) =>
        (entry.Attributes & FileAttributes.ReparsePoint) != 0
        && (!PathRules.Current.IsWindows || WindowsNative.IsNameSurrogate(entry.FullName));
}
