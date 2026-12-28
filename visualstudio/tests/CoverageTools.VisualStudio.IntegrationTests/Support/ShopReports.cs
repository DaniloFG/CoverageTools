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

    private static readonly string[] OrdersArguments = ["test", $"tests/{Shop.Orders}", "--collect:XPlat Code Coverage"];

    private static string Folder => Path.Combine(HarnessSettings.ResultsDirectory, "reports");

    /// <summary>Runs every project, which leaves the packages restored and the projects built.</summary>
    public static void Write(string solutionDirectory)
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }

        Run(solutionDirectory, "dotnet", [.. OrdersArguments, "--results-directory", Path.Combine(Folder, Shop.Orders)]);
        Run(
            solutionDirectory,
            "dotnet",
            "run", "--project", $"tests/{Shop.Shipping}", "--",
            "--coverage", "--coverage-output-format", "cobertura", "--coverage-output", Path.Combine(Folder, Shop.Shipping, "coverage.cobertura.xml"),
            "--results-directory", Path.Combine(Folder, Shop.Shipping));
        RunWeb(solutionDirectory);
    }

    /// <summary>Runs the tests of the orders with the report in the project, where it goes when nobody says.</summary>
    /// <param name="solutionDirectory">The folder of the solution.</param>
    /// <param name="resultsDirectory">The folder that the results go to. It must not be there yet.</param>
    /// <returns>What the report says.</returns>
    public static Report RunOrders(string solutionDirectory, out string resultsDirectory)
    {
        resultsDirectory = Path.Combine(solutionDirectory, "tests", Shop.Orders, "TestResults");
        Run(solutionDirectory, "dotnet", OrdersArguments);
        return Report.ReadCobertura(CoberturaIn(resultsDirectory));
    }

    /// <summary>Runs the tests of the web part.</summary>
    /// <returns>What its report says now.</returns>
    public static Report RunWeb(string solutionDirectory)
    {
        var report = Path.Combine(Directory.CreateDirectory(Path.Combine(Folder, Shop.Web)).FullName, "lcov.info");
        var web = Path.Combine(solutionDirectory, "web");
        Run(web, "node", "--test", "--experimental-test-coverage", "--test-reporter=lcov", $"--test-reporter-destination={report}");
        return Report.ReadLcov(report, web);
    }

    /// <summary>What the reports of the first run say.</summary>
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
