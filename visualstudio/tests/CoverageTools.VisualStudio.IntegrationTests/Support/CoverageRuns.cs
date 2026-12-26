using System.Text.RegularExpressions;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>The runs of the extension, as its output and its commands tell of them.</summary>
public sealed class CoverageRuns(VisualStudioApp app)
{
    private const string Pane = "Coverage Tools";
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(4);

    public bool IsRunning => app.IsCommandAvailable(Ids.CommandSet, CommandIds.Stop);

    /// <summary>
    /// The processes of the runs: the tools, which are told to leave their reports in a folder of the extension, and all that came from them.
    /// </summary>
    public IReadOnlyList<RunningProcess> Processes
    {
        get
        {
            var all = app.Processes;
            var found = all.Where(process => process.CommandLine.Contains("coverage-tools-")).ToList();
            for (var next = 0; next < found.Count; next++)
            {
                found.AddRange(all.Where(process => process.ParentId == found[next].Id && !found.Contains(process)).ToArray());
            }

            return found;
        }
    }

    /// <summary>Starts a run and waits for its end, which has to be that of the projects given, and of no other.</summary>
    /// <returns>What the run wrote.</returns>
    public string Run(Action start, params string[] projects)
    {
        var output = Follow(start);
        output.WaitForEnd(projects);
        HarnessLog.Write($"ran: {string.Join("; ", output.Finished)}");
        Assert.Equal(projects, output.Started);
        Assert.Equal(projects.Select(project => $"{project}: ok"), output.Finished);
        return output.Text;
    }

    /// <summary>Starts something, to read what is written from then on.</summary>
    public RunOutput Follow(Action start)
    {
        var before = app.ReadOutputPane(Pane)?.Length ?? 0;
        start();
        return new RunOutput(() => app.ReadOutputPane(Pane) is { } text && text.Length > before ? text.Substring(before) : "", () => IsRunning);
    }

    /// <summary>What was written since something started.</summary>
    public sealed class RunOutput(Func<string> read, Func<bool> isRunning)
    {
        private static readonly Regex StartPattern = new(@"^Running coverage for (.+) \(", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        private static readonly Regex EndPattern = new(@"^Finished coverage for (.+)\.\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

        public string Text => read();

        /// <summary>The projects that started, in that order.</summary>
        public IReadOnlyList<string> Started => Find(StartPattern);

        /// <summary>The ones that ended, each with how: <c>Api.Tests: ok</c>.</summary>
        public IReadOnlyList<string> Finished => Find(EndPattern);

        /// <summary>Waits until each of the projects has ended, however it did, and nothing runs any more.</summary>
        public void WaitForEnd(IReadOnlyList<string> projects) => Wait.Until(
            $"the runs of {string.Join(", ", projects)} to end",
            () => projects.All(project => Finished.Any(end => end.StartsWith(project + ": ", StringComparison.Ordinal))) && !isRunning(),
            Limit,
            () => $"Written until then:{Environment.NewLine}{Text}");

        private string[] Find(Regex pattern) => pattern.Matches(Text).Cast<Match>().Select(match => match.Groups[1].Value).ToArray();
    }
}
