using System.IO;
using System.Text;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// One Visual Studio for a whole test run, with the extension installed in a hive of its own and a solution open.
/// Derive it with a constructor that takes nothing, and share it among the tests as a collection fixture.
/// </summary>
public abstract class VisualStudioFixture : IDisposable
{
    private readonly string solution;
    private readonly Guid package;
    private VisualStudioApp app;
    private int openings;
    private bool isSecondChanceSpent;

    /// <param name="extensionId">The Id in the manifest of the .vsix.</param>
    /// <param name="package">The package that the extension loads by itself. Until it begins to, nothing of the extension runs.</param>
    /// <param name="rootSuffix">The name of the hive. It is deleted before each run.</param>
    /// <param name="solutionPath">The solution to open. A copy of its folder is what Visual Studio sees and changes.</param>
    /// <param name="prepareSolution">What to do in the folder of the copy before it is open, while the extension is installed.</param>
    protected VisualStudioFixture(string extensionId, Guid package, string rootSuffix, string solutionPath, Action<string>? prepareSolution = null)
    {
        this.package = package;
        if (HarnessSettings.Screen is { } screen)
        {
            Display.Resize(screen);
        }

        Hive = new VisualStudioHive(VisualStudioInstance.Find(HarnessSettings.MajorVersion), rootSuffix);
        HarnessLog.Write($"using {Hive}");
        SolutionDirectory = CopyFolder(Path.GetDirectoryName(Path.GetFullPath(solutionPath))!);
        solution = Path.Combine(SolutionDirectory, Path.GetFileName(solutionPath));
        var preparation = Task.Run(() => HarnessLog.Time("prepare the solution", () => prepareSolution?.Invoke(SolutionDirectory)));
        HarnessLog.Time("delete the hive", Hive.Delete);
        ExtensionDirectory = HarnessLog.Time("install the extension", () => Hive.Install(HarnessSettings.VsixPath, extensionId));
        HarnessLog.Time("prepare the profile", Hive.Prepare);
        preparation.GetAwaiter().GetResult();
        app = Open();
    }

    public VisualStudioHive Hive { get; }

    /// <summary>Where Visual Studio put the content of the .vsix.</summary>
    public string ExtensionDirectory { get; }

    /// <summary>The folder of the copy of the solution.</summary>
    public string SolutionDirectory { get; }

    /// <summary>Visual Studio with the solution open. One that ended, as a test may want, is opened again.</summary>
    /// <exception cref="VisualStudioExitedException">It ended on its own, and no test has failed for that yet. The next one has another.</exception>
    public VisualStudioApp App
    {
        get
        {
            if (!app.IsRunning)
            {
                var unseen = app.FindUnseenEnd();
                app.Dispose();
                app = Open();
                if (unseen is not null) throw unseen;
            }

            return app;
        }
    }

    public void Dispose()
    {
        HarnessLog.Time("close Visual Studio", app.Dispose);
        GC.SuppressFinalize(this);
    }

    private static string CopyFolder(string source)
    {
        var parent = HarnessSettings.SolutionsDirectory ?? Path.Combine(Path.GetTempPath(), "CoverageTools", Guid.NewGuid().ToString("N").Substring(0, 8));
        var target = Path.Combine(parent, Path.GetFileName(source));
        if (Directory.Exists(target))
        {
            throw new InvalidOperationException($"{target} is already there: the solution is copied to a new folder.");
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(target, file.Substring(source.Length + 1));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        // The temporary folder may come in its short form (RUNNER~1), and Visual Studio answers with the long one.
        var full = new StringBuilder(1024);
        return NativeMethods.GetLongPathName(target, full, full.Capacity) > 0 ? full.ToString() : target;
    }

    private VisualStudioApp Open()
    {
        var started = DateTime.Now;
        openings++;
        var log = openings == 1 ? "ActivityLog.xml" : $"ActivityLog-{openings}.xml";
        try
        {
            return HarnessLog.Time("open the solution", () => VisualStudioApp.Start(Hive, solution, log));
        }
        catch (VisualStudioExitedException ended) when (
            !isSecondChanceSpent && ActivityLog.Read(Path.Combine(HarnessSettings.ResultsDirectory, log)).EndsBefore(package))
        {
            // Nothing of the extension had run, so it is not to blame. Once: a Visual Studio that never starts is a failure.
            isSecondChanceSpent = true;
            var cause = CrashLog.Read(Path.GetFileName(Hive.Instance.DevenvPath), started).Select(line => $"{Environment.NewLine}    {line}");
            HarnessLog.Write(
                $"******** VISUAL STUDIO IS OPENED AGAIN, ONLY THIS ONCE. {ended.Message} It had not begun to load the extension.{string.Concat(cause)}");
            return Open();
        }
    }
}
