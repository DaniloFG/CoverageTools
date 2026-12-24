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
    /// <returns>The id of the process that it runs in.</returns>
    public int WaitForStart()
    {
        // The dot is the last thing written.
        var written = Wait.For(
            "the slow test to start",
            () =>
            {
                try
                {
                    return File.Exists(signal) && File.ReadAllText(signal) is var text && text.EndsWith(".", StringComparison.Ordinal) ? text : null;
                }
                catch (IOException)
                {
                    return null;
                }
            },
            TimeSpan.FromMinutes(3));
        return int.Parse(written.TrimEnd('.'), CultureInfo.InvariantCulture);
    }

    public void Dispose() => File.Delete(code);
}
