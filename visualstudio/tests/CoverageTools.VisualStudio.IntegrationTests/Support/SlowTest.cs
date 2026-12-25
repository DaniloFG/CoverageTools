using System.Globalization;
using System.IO;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>A test that goes on until it is let go, or for ten minutes. It is in one of the .NET projects until this is disposed of.</summary>
public sealed class SlowTest : IDisposable
{
    private readonly string project;
    private readonly string code;
    private readonly string signal = Path.Combine(HarnessSettings.ResultsDirectory, "slow-test.txt");

    public SlowTest(Shop shop, string project = Shop.Orders)
    {
        this.project = project;
        code = shop.PathOf($"tests/{project}/SlowTests.cs");
        File.Delete(signal);
        var (ofClass, ofTest) = project == Shop.Orders ? ("", "[Xunit.Fact]") : ("[TestClass]", "[TestMethod]");
        File.WriteAllText(code, $$"""
            namespace {{project}};

            {{ofClass}}
            public class SlowTests
            {
                {{ofTest}}
                public void Takes_ten_minutes()
                {
                    File.WriteAllText(@"{{signal}}", $"{Environment.ProcessId}.");
                    for (var second = 0; second < 600 && File.Exists(@"{{signal}}"); second++) Thread.Sleep(1000);
                }
            }

            """);
    }

    /// <summary>Waits until the test is running.</summary>
    /// <param name="runs">The runs of the extension.</param>
    /// <param name="output">What the one that the test is in writes.</param>
    /// <returns>Every process of the run, the one that the test is in among them.</returns>
    public IReadOnlyList<RunningProcess> WaitForStart(CoverageRuns runs, CoverageRuns.RunOutput output)
    {
        // The dot is the last thing written.
        var written = Wait.For(
            "the slow test to start",
            () =>
            {
                if (output.Finished.Any(end => end.StartsWith($"{project}: ", StringComparison.Ordinal)))
                {
                    Assert.Fail($"{project} ended without the slow test:{Environment.NewLine}{output.Text}");
                }

                try
                {
                    return File.Exists(signal) && File.ReadAllText(signal) is var text && text.EndsWith(".", StringComparison.Ordinal) ? text : null;
                }
                catch (IOException)
                {
                    return null;
                }
            },
            TimeSpan.FromMinutes(3),
            () => $"Written until then:{Environment.NewLine}{output.Text}");
        var processes = runs.Processes;
        foreach (var process in processes) HarnessLog.Write($"running {process}");
        Assert.Contains(int.Parse(written.TrimEnd('.'), CultureInfo.InvariantCulture), processes.Select(process => process.Id));
        return processes;
    }

    /// <summary>Lets the test end, and pass.</summary>
    public void LetGo() => File.Delete(signal);

    public void Dispose()
    {
        LetGo();
        File.Delete(code);
    }
}
