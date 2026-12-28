using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Dotnet;

public class DotnetAdapterTests
{
    private const string File = "Calc.Tests/Calc.Tests.csproj";
    private const string Tests = "namespace Calc.Tests; public class CalcTests { [Fact] public void Adds() { } }";

    private static readonly DotnetVstestAdapter Vstest = new();
    private static readonly DotnetMtpAdapter Mtp = new();

    public static TheoryData<bool> Both => new(true, false);

    [Fact]
    public void Each_takes_the_test_projects_of_its_platform()
    {
        Check(Vstest, ProjectWith("xunit", "coverlet.collector"), DotnetTestFramework.Xunit, supportsPartial: true);
        Check(Vstest, ProjectWith(), null, supportsPartial: true);
        Check(Mtp, MtpProject("xunit.v3"), DotnetTestFramework.Xunit3, supportsPartial: true);
        Check(Mtp, MtpProject("Microsoft.NET.Test.Sdk", "xunit", "xunit.runner.visualstudio"), DotnetTestFramework.Xunit, supportsPartial: false);
        Check(Mtp, """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="TUnit" /></ItemGroup></Project>""",
            DotnetTestFramework.TUnit, supportsPartial: true);
        Check(Mtp, """<Project Sdk="MSTest.Sdk/4.5.3" />""", DotnetTestFramework.MSTest, supportsPartial: true);

        static void Check(IAdapter adapter, string text, DotnetTestFramework? framework, bool supportsPartial)
        {
            foreach (var rules in new[] { PathRules.Posix, PathRules.Windows })
            {
                var files = FilesWith(rules, (File, text));
                var file = files.At(File);
                var project = adapter.Detect(file, files);

                Assert.NotNull(project);
                Assert.Equal(framework, project.Facts!.Framework);
                Assert.Equal(
                    new Project
                    {
                        Key = "project:" + file,
                        Adapter = adapter.Id,
                        Directory = files.At("Calc.Tests"),
                        DefiningFile = file,
                        Name = "Calc.Tests",
                        SupportsPartial = supportsPartial,
                        Facts = project.Facts,
                    },
                    project);
                Assert.Null((adapter == Vstest ? (IAdapter)Mtp : Vstest).Detect(file, files));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public void What_is_no_test_project_is_nobodys(bool isVstest)
    {
        IAdapter adapter = isVstest ? Vstest : Mtp;
        var files = FilesWith(
            PathRules.Windows,
            ("Lib/Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk" />"""),
            // Asks for the platform, and has no framework to run on it.
            ("App/App.csproj", """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
                <UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>
                </PropertyGroup></Project>
                """),
            ("Calc.Tests/package.json", ProjectWith("xunit")),
            ("Calc.Tests/Calc.Tests.fsproj", ProjectWith("xunit")));

        string[] candidates = ["Lib/Lib.csproj", "App/App.csproj", "Calc.Tests", "Calc.Tests/package.json", "Calc.Tests/Calc.Tests.fsproj", "No.csproj"];
        Assert.All(candidates, candidate => Assert.Null(adapter.Detect(files.At(candidate), files)));
    }

    [Theory]
    [MemberData(nameof(Both))]
    public void The_test_files_are_the_sources_with_tests_outside_the_build_output(bool isVstest)
    {
        foreach (var rules in new[] { PathRules.Posix, PathRules.Windows })
        {
            IAdapter adapter = isVstest ? Vstest : Mtp;
            string[] tests = ["Calc.Tests/CalcTests.cs", "Calc.Tests/..shared/CalcTests.cs", "Calc.Tests/binary/X.cs"];
            string[] left = ["Calc.Tests/obj/X.cs", "Calc.Tests/bin/X.cs", "Calc.Tests/Notes.txt", "Other/CalcTests.cs"];
            var files = FilesWith(
                rules,
                [
                    (File, isVstest ? ProjectWith("xunit") : MtpProject("xunit.v3")),
                    ("Calc.Tests/Helper.cs", "public class Helper { }"),
                    .. tests.Concat(left).Select(file => (file, Tests)),
                ]);
            var project = adapter.Detect(files.At(File), files)!;

            bool IsTest(string file) => adapter.IsTestFile(project, files.At(file), files);
            Assert.All(tests, file => Assert.True(IsTest(file), file));
            Assert.All([.. left, "Calc.Tests/Helper.cs", "Calc.Tests/Missing.cs"], file => Assert.False(IsTest(file), file));
        }
    }

    [Theory]
    [InlineData("", "--collect:Code Coverage;Format=cobertura")]
    [InlineData("coverlet.collector", "--collect:XPlat Code Coverage")]
    [InlineData("coverlet.msbuild", "/p:CollectCoverage=true", "/p:CoverletOutputFormat=cobertura", "/p:CoverletOutput=${tmp}/")]
    [InlineData("coverlet.msbuild,coverlet.collector", "--collect:XPlat Code Coverage")]
    public async Task Collects_with_what_the_project_has(string packages, params string[] expected)
    {
        foreach (var rules in new[] { PathRules.Posix, PathRules.Windows })
        {
            var files = FilesWith(rules, (File, ProjectWith(packages.Split(',', StringSplitOptions.RemoveEmptyEntries))));
            var step = Assert.Single((await PlanAsync(Vstest, files, RunTarget.Full)).Steps);

            Assert.Equal(["test", "${root}/Calc.Tests/Calc.Tests.csproj", .. expected, "--results-directory", "${tmp}"], Named(step.Arguments, rules));
            Assert.Equal("dotnet", step.Command);
            Assert.Equal(files.At("Calc.Tests"), step.WorkingDirectory);
        }
    }

    [Theory]
    [InlineData("XPlat Code Coverage", "XPlat Code Coverage")]
    [InlineData("\"XPlat Code Coverage\"", "XPlat Code Coverage")]
    [InlineData("  \" Code Coverage;Format=cobertura \" ", "Code Coverage;Format=cobertura")]
    [InlineData("\"", "\"")]
    [InlineData("\"\"", null)]
    [InlineData(" \t", null)]
    public async Task The_setting_names_another_collector(string setting, string? expected)
    {
        var files = FilesWith(PathRules.Windows, (File, ProjectWith("coverlet.collector")));
        var plan = await PlanAsync(Vstest, files, RunTarget.Full, Settings.Default with { DotnetCollector = setting });

        Assert.Equal($"--collect:{expected ?? "XPlat Code Coverage"}", plan.Steps[0].Arguments[2]);
    }

    [Fact]
    public async Task The_first_of_several_target_frameworks_runs_on_the_platform()
    {
        var text = MtpProject("xunit.v3").Replace("<OutputType>", "<TargetFrameworks>net9.0;net8.0</TargetFrameworks><OutputType>");
        var files = FilesWith(PathRules.Windows, (File, text));

        Assert.Equal(
            ["--framework", "net9.0", "--"],
            Assert.Single((await PlanAsync(Mtp, files, RunTarget.Full)).Steps).Arguments.Skip(4).Take(3));
    }

    [Fact]
    public async Task What_the_user_adds_goes_last()
    {
        var settings = Settings.Default with { DotnetExtraArgs = ["-c", "Release"] };
        foreach (var target in new[] { RunTarget.Full, null })
        {
            foreach (var (adapter, text) in new (IAdapter, string)[] { (Vstest, ProjectWith()), (Mtp, MtpProject("xunit.v3")) })
            {
                var files = FilesWith(PathRules.Windows, (File, text), ("Calc.Tests/CalcTests.cs", Tests));
                var plan = await PlanAsync(adapter, files, target ?? RunTarget.Partial([files.At("Calc.Tests")]), settings);
                Assert.Equal(["-c", "Release"], Assert.Single(plan.Steps).Arguments.TakeLast(2));
            }
        }
    }

    [Fact]
    public async Task A_selection_without_test_classes_runs_nothing()
    {
        foreach (var (adapter, text) in new (IAdapter, string)[] { (Vstest, ProjectWith()), (Mtp, MtpProject("xunit.v3")) })
        {
            foreach (var source in new[] { "public class Helper { }", "public abstract class Contract { [Fact] public void T() { } }" })
            {
                var files = FilesWith(PathRules.Windows, (File, text), ("Calc.Tests/Helper.cs", source));
                var plan = await PlanAsync(adapter, files, RunTarget.Partial([files.At("Calc.Tests/Helper.cs")]));

                Assert.Empty(plan.Steps);
                Assert.False(plan.UnionReports);
                Assert.Equal(
                    "The selected files have no test class to run. The tests of an abstract class run with the classes that derive from it: "
                    + "run the files of those classes.",
                    plan.Hint);
            }
        }
    }

    [Fact]
    public async Task A_class_of_TUnit_without_tests_of_its_own_is_a_test_class_only_with_its_attribute()
    {
        foreach (var rules in new[] { PathRules.Posix, PathRules.Windows })
        {
            var files = FilesWith(
                rules,
                (File, MtpProject("TUnit")),
                ("Calc.Tests/Contracts/StorageContract.cs", "namespace N; public abstract class StorageContract { [Test] public void Reads() { } }"),
                ("Calc.Tests/Contracts/PlainStorageTests.cs", "namespace N; public class PlainStorageTests : StorageContract { }"),
                ("Calc.Tests/Contracts/Sqlite.cs", "namespace N; [InheritsTests] public class Sqlite : StorageContract { }"));
            var project = Mtp.Detect(files.At(File), files)!;

            bool IsTest(string name) => Mtp.IsTestFile(project, files.At($"Calc.Tests/Contracts/{name}.cs"), files);
            Assert.False(IsTest("PlainStorageTests"));
            Assert.True(IsTest("Sqlite"));
            Assert.True(IsTest("StorageContract"));

            var folder = await PlanAsync(Mtp, files, RunTarget.Partial([files.At("Calc.Tests/Contracts")]));
            Assert.Equal(["--treenode-filter", "/*/N/Sqlite/*"], folder.Steps.Single().Arguments.TakeLast(2));
            var plain = await PlanAsync(Mtp, files, RunTarget.Partial([files.At("Calc.Tests/Contracts/PlainStorageTests.cs")]));
            Assert.Empty(plain.Steps);
            Assert.StartsWith("The selected files have no test class to run.", plain.Hint);
        }
    }

    [Fact]
    public async Task A_framework_without_a_filter_runs_only_as_a_whole()
    {
        var files = FilesWith(PathRules.Windows, (File, MtpProject("Microsoft.NET.Test.Sdk", "xunit")), ("Calc.Tests/CalcTests.cs", Tests));

        Assert.Single((await PlanAsync(Mtp, files, RunTarget.Full)).Steps);
        var part = await PlanAsync(Mtp, files, RunTarget.Partial([files.At("Calc.Tests/CalcTests.cs")]));
        Assert.Empty(part.Steps);
        Assert.Equal("This test framework cannot run part of a project on Microsoft.Testing.Platform; run the whole project instead.", part.Hint);
    }

    /// <summary>A project that discovery made carries what was read of it; one from elsewhere is read when it is run.</summary>
    [Fact]
    public async Task A_project_without_facts_is_read_for_its_plan()
    {
        var files = FilesWith(PathRules.Windows, (File, MtpProject("xunit.v3")), ("Calc.Tests/CalcTests.cs", Tests));
        var project = Mtp.Detect(files.At(File), files)!;
        var target = RunTarget.Partial([files.At("Calc.Tests/CalcTests.cs")]);

        var expected = await Mtp.PlanAsync(project, target, ContextOf(files), CancellationToken.None);
        var actual = await Mtp.PlanAsync(project with { Facts = null }, target, ContextOf(files), CancellationToken.None);

        Assert.Equal(expected.Steps.Single().Arguments, actual.Steps.Single().Arguments);
        Assert.Contains("--filter-class", actual.Steps.Single().Arguments);
    }

    [Fact]
    public async Task Classes_that_are_too_many_for_one_command_line_are_run_by_several()
    {
        const string Namespace = "Company.Product.Services";
        var classes = Enumerable.Range(0, 1500).Select(i => $"Service{i:0000}Tests").ToArray();
        foreach (var (adapter, text) in new (IAdapter, string)[]
        {
            (Vstest, ProjectWith("coverlet.msbuild")), (Mtp, MtpProject("xunit.v3")), (Mtp, MtpProject("TUnit")),
        })
        {
            var files = FilesWith(PathRules.Windows, (File, text));
            foreach (var name in classes) files.Write($"Calc.Tests/{name}.cs", $"namespace {Namespace}; class {name} {{ [Fact] void A() {{ }} }}");
            var plan = await PlanAsync(adapter, files, RunTarget.Partial([files.At("Calc.Tests")]));

            Assert.InRange(plan.Steps.Count, 2, 6);
            Assert.True(plan.UnionReports);
            // Windows takes 32,767 characters. An argument may get two quotes and a blank more.
            Assert.All(plan.Steps, step => Assert.InRange(step.Arguments.Sum(argument => argument.Length + 3), 1, 32_000));
            var words = plan.Steps.SelectMany(step => step.Arguments).SelectMany(argument => argument.Split('/', '(', ')', '|', '.'));
            Assert.Equal(classes, words.Where(classes.Contains));
            // Each has a place of its own for its reports, below the one that is searched.
            for (var i = 0; i < plan.Steps.Count; i++)
            {
                var place = $@"{plan.ReportSearchDirectory}\part-{i + 1}";
                var places = plan.Steps[i].Arguments.Where(argument => argument.Contains(plan.ReportSearchDirectory)).ToArray();
                Assert.Equal(2, places.Length);
                Assert.All(places, argument => Assert.Contains(place, argument));
            }
        }
    }

    [Fact]
    public async Task The_context_may_say_how_long_a_command_line_may_be()
    {
        string[] classes = ["N.FirstTests", "N.SecondTests", "N.ThirdTests"];
        var files = FilesWith(PathRules.Posix, (File, ProjectWith()));
        foreach (var name in classes) files.Write($"Calc.Tests/{name}.cs", $"namespace N; class {name.Substring(2)} {{ [Fact] void A() {{ }} }}");
        var project = Vstest.Detect(files.At(File), files)!;
        async Task<string[]> FiltersFor(int? limit)
        {
            var target = RunTarget.Partial([files.At("Calc.Tests")]);
            var plan = await Vstest.PlanAsync(project, target, ContextOf(files, commandLineLimit: limit), CancellationToken.None);
            return plan.Steps.Select(step => step.Arguments[^1]).ToArray();
        }

        // As long as the filter of the first two.
        var both = "FullyQualifiedName~N.FirstTests.|FullyQualifiedName~N.SecondTests.";
        Assert.Equal([both, "FullyQualifiedName~N.ThirdTests."], await FiltersFor(both.Length + 1));
        Assert.Equal(classes.Select(name => $"FullyQualifiedName~{name}."), await FiltersFor(both.Length));
        // One that is too long by itself has to be tried.
        Assert.Equal(3, (await FiltersFor(1)).Length);
        Assert.Single(await FiltersFor(null));
    }

    [Fact]
    public async Task A_run_that_is_cancelled_is_not_planned()
    {
        var files = FilesWith(PathRules.Windows, (File, ProjectWith()), ("Calc.Tests/CalcTests.cs", Tests));
        var project = Vstest.Detect(files.At(File), files)!;

        await Assert.ThrowsAsync<OperationCanceledException>(() => Vstest.PlanAsync(
            project, RunTarget.Partial([files.At("Calc.Tests")]), ContextOf(files), new CancellationToken(canceled: true)));
    }

    private static string ProjectWith(params string[] packages) =>
        $"""<Project Sdk="Microsoft.NET.Sdk"><ItemGroup>{References(["Microsoft.NET.Test.Sdk", .. packages])}</ItemGroup></Project>""";

    private static string MtpProject(params string[] packages) =>
        $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <OutputType>Exe</OutputType>
            <UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>
          </PropertyGroup>
          <ItemGroup>{References(packages)}</ItemGroup>
        </Project>
        """;

    private static string References(IEnumerable<string> packages) =>
        string.Concat(packages.Select(package => $"""<PackageReference Include="{package}" Version="1.0.0" />"""));

    private static MemoryReader FilesWith(PathRules rules, params (string Path, string Text)[] contents)
    {
        var files = new MemoryReader(rules);
        foreach (var (path, text) in contents) files.Write(path, text);
        return files;
    }

    private static Task<RunPlan> PlanAsync(IAdapter adapter, MemoryReader files, RunTarget target, Settings? settings = null) =>
        adapter.PlanAsync(adapter.Detect(files.At(File), files)!, target, ContextOf(files, settings), CancellationToken.None);

    private static PlanContext ContextOf(MemoryReader files, Settings? settings = null, int? commandLineLimit = null) => new()
    {
        TempDirectory = Golden.Place("tmp", files.Rules),
        Files = files,
        Settings = settings ?? Settings.Default,
        C8Bin = Golden.Place("c8", files.Rules),
        Probe = (_, _) => throw new InvalidOperationException("Nothing is asked."),
        CommandLineLimit = commandLineLimit,
    };

    private static IEnumerable<string> Named(IEnumerable<string> arguments, PathRules rules) => arguments.Select(argument => Golden.Portable(argument, rules));
}
