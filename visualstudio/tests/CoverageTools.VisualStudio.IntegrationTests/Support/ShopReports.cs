using System.IO;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>
/// What the tools say of the shop when they are run in a terminal, each as its own documentation says to. The reports are among the results of the run,
/// outside the solution, where the extension would find them.
/// </summary>
public static class ShopReports
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    private static string Folder => Path.Combine(HarnessSettings.ResultsDirectory, "reports");

    /// <summary>Runs every project, which leaves the packages restored and the projects built.</summary>
    public static void Write(string solutionDirectory)
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }

        RunOrders(solutionDirectory, Path.Combine(Folder, Shop.Orders));
        Run(
            solutionDirectory,
            "dotnet",
            "run", "--project", $"tests/{Shop.Shipping}", "--",
            "--coverage", "--coverage-output-format", "cobertura", "--coverage-output", Path.Combine(Folder, Shop.Shipping, "coverage.cobertura.xml"),
            "--results-directory", Path.Combine(Folder, Shop.Shipping));
        Directory.CreateDirectory(Path.Combine(Folder, Shop.Web));
        Run(
            Path.Combine(solutionDirectory, "web"),
            "node",
            "--test", "--experimental-test-coverage", "--test-reporter=lcov", $"--test-reporter-destination={Path.Combine(Folder, Shop.Web, "lcov.info")}");
    }

    /// <summary>Runs the tests of the orders in the way that writes its report to a folder.</summary>
    public static void RunOrders(string solutionDirectory, string reportFolder) =>
        Run(solutionDirectory, "dotnet", "test", $"tests/{Shop.Orders}", "--collect:XPlat Code Coverage", "--results-directory", reportFolder);

    public static Report Read(string solutionDirectory) => Report.Join(
        Report.ReadCobertura(CoberturaIn(Path.Combine(Folder, Shop.Orders))),
        Report.ReadCobertura(CoberturaIn(Path.Combine(Folder, Shop.Shipping))),
        Report.ReadLcov(Path.Combine(Folder, Shop.Web, "lcov.info"), Path.Combine(solutionDirectory, "web")));

    // The collector puts it in a folder with a name of its own.
    private static string CoberturaIn(string folder) =>
        Directory.EnumerateFiles(folder, "coverage.cobertura.xml", SearchOption.AllDirectories).Single();

    private static void Run(string directory, string program, params string[] arguments)
    {
        var (exitCode, output) = ProcessTree.Run(program, CommandLine.Join(arguments), Limit, directory);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"{program} {string.Join(" ", arguments)} ended with {exitCode}:{Environment.NewLine}{output}");
        }
    }
}
