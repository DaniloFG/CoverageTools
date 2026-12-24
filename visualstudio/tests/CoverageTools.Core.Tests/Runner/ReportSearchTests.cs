using System.Diagnostics;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Runner;

public sealed class ReportSearchTests : IDisposable
{
    private static readonly DateTime Noon = new(2026, 5, 4, 12, 0, 0, DateTimeKind.Utc);

    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Only_the_known_names_are_reports_in_any_letter_case()
    {
        string[] reports =
        [
            "a/coverage-final.json", "b/lcov.info", "c/Python.LCOV", "d/coverage.xml", "e/cobertura-coverage.xml", "f/My.Tests.cobertura.xml", "g/.lcov",
            "h/Coverage.XML",
        ];
        string[] others =
        [
            "a/coverage-123-456-0.json", "a/coverage-final.json.bak", "a/results.json", "b/other.info", "d/test-coverage.xml", "d/results.xml",
            "f/cobertura.xml", "g/.coverage", "g/lcov", "g/coverage-final.jsonx",
        ];
        foreach (var file in reports.Concat(others)) _folder.Write(file, "");
        // Some systems let a folder have such a name too.
        Directory.CreateDirectory(_folder.At("folder/lcov.info"));
        Assert.Equal(reports.Order(StringComparer.Ordinal), Found().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_best_format_comes_first_then_the_newest_report()
    {
        Write("z/coverage.xml", Noon);
        Write("a/lcov.info", Noon.AddHours(1));
        Write("b/coverage-final.json", Noon.AddHours(-2));
        Write("c/coverage-final.json", Noon.AddHours(-1));
        Write("y/coverage.xml", Noon);
        Assert.Equal(["c/coverage-final.json", "b/coverage-final.json", "y/coverage.xml", "z/coverage.xml", "a/lcov.info"], Found());
        Assert.Equal(
            [ReportFormat.Istanbul, ReportFormat.Istanbul, ReportFormat.Cobertura, ReportFormat.Cobertura, ReportFormat.Lcov],
            ReportSearch.In(_folder.Path, default).Select(report => report.Format));
    }

    [Fact]
    public void Folders_of_dependencies_and_builds_and_what_is_too_deep_are_left_out()
    {
        foreach (var skipped in new[] { "node_modules", ".git", ".venv", "venv", "bin", "obj", "tmp", ".nyc_output" })
        {
            _folder.Write($"{skipped}/lcov.info", "");
            _folder.Write($"in/{skipped}/deeper/lcov.info", "");
        }
        _folder.Write("binary/lcov.info", "");
        _folder.Write("1/2/3/4/5/6/7/8/lcov.info", "");
        _folder.Write("1/2/3/4/5/6/7/8/9/lcov.info", "");
        Assert.Equal(["1/2/3/4/5/6/7/8/lcov.info", "binary/lcov.info"], Found().Order(StringComparer.Ordinal));

        // The names only count below where the search begins.
        Assert.Single(ReportSearch.In(_folder.At("node_modules"), default));
    }

    [Fact]
    public void Links_are_not_followed()
    {
        _folder.Write("project/coverage/lcov.info", "");
        _folder.Write("elsewhere/lcov.info", "");
        Link("project/other", "elsewhere");
        Link("project/coverage/loop", "project");
        Assert.Equal(["project/coverage/lcov.info"], Found("project"));
    }

    [Fact]
    public void A_report_is_told_from_the_one_that_was_there_by_its_time_and_its_size()
    {
        Write("same/lcov.info", Noon, "abc");
        Write("later/lcov.info", Noon, "abc");
        Write("earlier/lcov.info", Noon, "abc");
        Write("longer/lcov.info", Noon, "abc");
        var before = ReportSearch.In(_folder.Path, default);

        Write("same/lcov.info", Noon, "xyz");
        Write("later/lcov.info", Noon.AddMilliseconds(10), "abc");
        Write("earlier/lcov.info", Noon.AddHours(-1), "abc");
        Write("longer/lcov.info", Noon, "abcd");
        Write("new/lcov.info", Noon.AddDays(-1), "abc");
        Assert.Equal(
            ["earlier/lcov.info", "later/lcov.info", "longer/lcov.info", "new/lcov.info"],
            ReportSearch.In(_folder.Path, default).Except(before).Select(report => Relative(report.Path)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_folder_that_is_not_there_has_no_reports()
    {
        Assert.Empty(ReportSearch.In(_folder.At("nowhere"), default));
        Assert.Empty(ReportSearch.In(_folder.Write("a/lcov.info", ""), default));
    }

    [Fact]
    public void A_search_can_be_cancelled() =>
        Assert.Throws<OperationCanceledException>(() => ReportSearch.In(_folder.Path, new CancellationToken(canceled: true)));

    private string[] Found(string relative = ".") => ReportSearch.In(_folder.At(relative), default).Select(report => Relative(report.Path)).ToArray();

    private string Relative(string path) => Path.GetRelativePath(_folder.Path, path).Replace('\\', '/');

    private void Write(string relative, DateTime written, string text = "") => File.SetLastWriteTimeUtc(_folder.Write(relative, text), written);

    private void Link(string relative, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(_folder.At(relative), _folder.At(target));
            return;
        }
        // Whoever runs the tests may not be allowed to make a symbolic link; a junction is for everyone.
        using var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{_folder.At(relative)}\" \"{_folder.At(target)}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
        })!;
        mklink.StandardOutput.ReadToEnd();
        mklink.WaitForExit();
        Assert.Equal(0, mklink.ExitCode);
    }
}
