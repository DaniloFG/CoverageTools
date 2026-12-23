using System.IO;
using System.Text;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// One Visual Studio for a whole test run, with the extension installed in a hive of its own and a solution open.
/// Derive it with a constructor that takes nothing, and share it among the tests as a collection fixture.
/// </summary>
public abstract class VisualStudioFixture : IDisposable
{
    /// <param name="extensionId">The Id in the manifest of the .vsix.</param>
    /// <param name="rootSuffix">The name of the hive. It is deleted before each run.</param>
    /// <param name="solutionPath">The solution to open. A copy of its folder is what Visual Studio sees and changes.</param>
    protected VisualStudioFixture(string extensionId, string rootSuffix, string solutionPath)
    {
        if (HarnessSettings.Screen is { } screen)
        {
            Display.Resize(screen);
        }

        Hive = new VisualStudioHive(VisualStudioInstance.Find(HarnessSettings.MajorVersion), rootSuffix);
        HarnessLog.Write($"using {Hive}");
        SolutionDirectory = CopyFolder(Path.GetDirectoryName(Path.GetFullPath(solutionPath))!);
        HarnessLog.Time("delete the hive", Hive.Delete);
        ExtensionDirectory = HarnessLog.Time("install the extension", () => Hive.Install(HarnessSettings.VsixPath, extensionId));
        HarnessLog.Time("prepare the profile", Hive.Prepare);
        App = HarnessLog.Time(
            "open the solution",
            () => VisualStudioApp.Start(Hive, Path.Combine(SolutionDirectory, Path.GetFileName(solutionPath))));
    }

    public VisualStudioHive Hive { get; }

    /// <summary>Where Visual Studio put the content of the .vsix.</summary>
    public string ExtensionDirectory { get; }

    /// <summary>The folder of the copy of the solution.</summary>
    public string SolutionDirectory { get; }

    public VisualStudioApp App { get; }

    public void Dispose()
    {
        HarnessLog.Time("close Visual Studio", App.Dispose);
        GC.SuppressFinalize(this);
    }

    private static string CopyFolder(string source)
    {
        var target = Path.Combine(Path.GetTempPath(), "CoverageTools", Guid.NewGuid().ToString("N").Substring(0, 8));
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
}
