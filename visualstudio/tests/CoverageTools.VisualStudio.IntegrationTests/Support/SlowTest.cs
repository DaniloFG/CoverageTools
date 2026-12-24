using System.Globalization;
using System.IO;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>A test that is still running ten minutes later, among those of the orders until this is disposed of.</summary>
public sealed class SlowTest : IDisposable
{
    private readonly string code;
    private readonly string signal = Path.Combine(HarnessSettings.ResultsDirectory, "slow-test.txt");

    public SlowTest(Shop shop)
    {
        code = shop.PathOf($"tests/{Shop.Orders}/SlowTests.cs");
        File.Delete(signal);
        File.WriteAllText(code, $$"""
            using Xunit;

            namespace Shop.Orders.Tests;

            public class SlowTests
            {
                [Fact]
                public void Takes_ten_minutes()
                {
                    File.WriteAllText(@"{{signal}}", $"{Environment.ProcessId}.");
                    Thread.Sleep(TimeSpan.FromMinutes(10));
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
                if (output.Finished.Count > 0)
                {
                    Assert.Fail($"The run ended without the slow test:{Environment.NewLine}{output.Text}");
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

    public void Dispose() => File.Delete(code);
}
