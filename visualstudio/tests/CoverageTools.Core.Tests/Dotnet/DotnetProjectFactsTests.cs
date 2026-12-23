using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Dotnet;

public class DotnetProjectFactsTests
{
    private const string Project = "tests/Calc.Tests/Calc.Tests.csproj";
    private const string TestSdk = """<ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /></ItemGroup>""";
    private const string PlatformRunner = """{ "test": { "runner": "Microsoft.Testing.Platform" } }""";

    [Fact]
    public void Adds_up_the_project_and_the_files_above_it()
    {
        var facts = Read(
            (Project, Xml("""<ItemGroup><PackageReference Include="xunit" /></ItemGroup>""")),
            ("tests/Directory.Build.props", Xml("""
                <PropertyGroup><TargetFrameworks>net8.0;net9.0</TargetFrameworks></PropertyGroup>
                <ItemGroup><PackageReference Include="coverlet.collector" /></ItemGroup>
                """)),
            ("Directory.Packages.props", Xml("""
                <ItemGroup>
                  <PackageVersion Include="xunit" Version="2.9.2" />
                  <PackageVersion Include="NUnit" Version="4.2.2" />
                  <GlobalPackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
                </ItemGroup>
                """)),
            ("Directory.Build.targets", Xml("""<ItemGroup><PackageReference Include="Extra.Package" /></ItemGroup>""")));

        Assert.True(facts.IsTest);
        Assert.False(facts.UsesTestingPlatform);
        Assert.Equal(
            ["coverlet.collector", "extra.package", "microsoft.net.test.sdk", "xunit"], facts.Packages.Order(StringComparer.Ordinal));
        Assert.Equal("Microsoft.NET.Sdk", facts.Sdk);
        Assert.Equal(["net8.0", "net9.0"], facts.TargetFrameworks);
        Assert.Equal(DotnetTestFramework.Xunit, facts.Framework);
    }

    [Fact]
    public void The_project_overrides_what_is_imported_before_it_and_comments_do_not_count()
    {
        var facts = Read(
            (Project, Xml("""
                <PropertyGroup><TargetFramework>net8.0</TargetFramework><IsTestProject>true</IsTestProject></PropertyGroup>
                <!-- <PackageReference Include="coverlet.msbuild" /> -->
                """)),
            ("tests/Calc.Tests/Directory.Build.props", Xml("<PropertyGroup><TargetFramework>net6.0</TargetFramework></PropertyGroup>")));

        Assert.Equal(["net8.0"], facts.TargetFrameworks);
        Assert.True(facts.IsTest);
        Assert.Empty(facts.Packages);
        Assert.Null(facts.Framework);
    }

    [Fact]
    public void Conditional_references_of_an_imported_file_do_not_make_a_library_a_test_project()
    {
        var facts = Read(
            (Project, Xml("")),
            ("Directory.Build.props", Xml("""
                <ItemGroup Condition="'$(IsTestProject)' == 'true'"><PackageReference Include="Microsoft.NET.Test.Sdk" /></ItemGroup>
                <ItemGroup><PackageReference Include="coverlet.collector" Condition="'$(IsTestProject)' == 'true'" /></ItemGroup>
                """)));

        Assert.False(facts.IsTest);
        Assert.Empty(facts.Packages);
    }

    [Fact]
    public void Only_the_nearest_file_of_each_name_applies()
    {
        var facts = Read(
            (Project, Xml(TestSdk)),
            ("Directory.Build.props", Xml("""
                <PropertyGroup><TestingPlatformDotnetTestSupport>true</TestingPlatformDotnetTestSupport></PropertyGroup>
                <ItemGroup><PackageReference Include="coverlet.collector" /></ItemGroup>
                """)),
            ("tests/Directory.Build.props", Xml("<PropertyGroup><Nullable>enable</Nullable></PropertyGroup>")),
            ("Directory.Build.targets", Xml("""<ItemGroup><PackageReference Include="From.Outer.Targets" /></ItemGroup>""")),
            ("tests/Calc.Tests/Directory.Build.targets", Xml("")));

        Assert.False(facts.UsesTestingPlatform);
        Assert.Equal(["microsoft.net.test.sdk"], facts.Packages);
    }

    [Theory]
    [InlineData("$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)../'))")]
    [InlineData("$([MSBuild]::GetDirectoryNameOfFileAbove($(MSBuildThisFileDirectory).., Directory.Build.props))/Directory.Build.props")]
    public void A_nearer_file_that_imports_the_one_above_lets_it_apply(string above)
    {
        var import = $"""<Import Project="{above}" Condition="Exists('{above.Replace("'", "", StringComparison.Ordinal)}')" />""";
        var outer = ("Directory.Build.props", Xml("""
            <PropertyGroup><TestingPlatformDotnetTestSupport>true</TestingPlatformDotnetTestSupport></PropertyGroup>
            """));

        var facts = Read(
            (Project, Xml(TestSdk)),
            outer,
            ("tests/Directory.Build.props", Xml(import + """<ItemGroup><PackageReference Include="Inner" /></ItemGroup>""")));
        Assert.True(facts.UsesTestingPlatform);
        Assert.Contains("inner", facts.Packages);

        var another = import.Replace("Directory.Build.props", "Other.props", StringComparison.Ordinal);
        Assert.False(Read((Project, Xml("")), outer, ("tests/Directory.Build.props", Xml(another))).UsesTestingPlatform);
    }

    [Fact]
    public void Looks_no_further_than_the_nearest_file_and_reads_no_imported_file_twice()
    {
        var files = Files(
            (Project, Xml("")),
            ("tests/Calc.Tests/Directory.Build.props", Xml("")),
            ("tests/Calc.Tests/global.json", "{}"));
        ProjectFacts.Read(files.At(Project), files);
        var first = files.Read.ToArray();

        Assert.Single(first, path => path.EndsWith("Directory.Build.props", StringComparison.Ordinal));
        Assert.Single(first, path => path.EndsWith("global.json", StringComparison.Ordinal));
        // In tests/Calc.Tests, in tests, in the root of the files and in that of the disk.
        Assert.Equal(4, first.Count(path => path.EndsWith("Directory.Build.targets", StringComparison.Ordinal)));

        files.Read.Clear();
        ProjectFacts.Read(files.At("tests/Other.Tests/Other.Tests.csproj"), files);

        Assert.Empty(files.Read.Intersect(first));
        Assert.Contains(files.At("tests/Directory.Build.targets"), first);
        Assert.Contains(files.At("tests/Directory.Build.props"), files.Read);
    }

    [Fact]
    public void The_project_file_is_read_every_time_and_another_reader_reads_everything_again()
    {
        var files = Files((Project, Xml(TestSdk)), ("Directory.Build.props", Xml("")));
        Assert.True(ProjectFacts.Read(files.At(Project), files).IsTest);

        files.Write(Project, Xml(""));
        files.Write("Directory.Build.props", Xml("<PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>"));
        Assert.False(ProjectFacts.Read(files.At(Project), files).IsTest);
        Assert.Single(files.Read, files.At("Directory.Build.props"));

        var later = MemoryReader.Of(Newtonsoft.Json.Linq.JObject.FromObject(new Dictionary<string, string>
        {
            [Project] = Xml(""),
            ["Directory.Build.props"] = Xml("<IsTestProject>true</IsTestProject>"),
        }), PathRules.Posix);
        Assert.True(ProjectFacts.Read(later.At(Project), later).IsTest);
    }

    [Fact]
    public async Task Projects_read_at_the_same_time_share_what_is_above_them()
    {
        var files = Files(("Directory.Build.props", Xml("")), ("global.json", "{}"));
        var projects = Enumerable.Range(0, 64).Select(i => $"tests/T{i}/T{i}.csproj").ToArray();
        foreach (var project in projects) files.Write(project, Xml(TestSdk));

        var facts = await Task.WhenAll(projects.Select(project => Task.Run(() => ProjectFacts.Read(files.At(project), files))));

        Assert.All(facts, read => Assert.True(read.IsTest));
        Assert.Single(files.Read, files.At("Directory.Build.props"));
        Assert.Single(files.Read, files.At("tests/Directory.Build.props"));
    }

    [Fact]
    public void Looks_twenty_folders_up_and_not_further()
    {
        string Below(int folders) => string.Concat(Enumerable.Range(0, folders).Select(i => $"d{i}/")) + "T.csproj";
        var props = ("Directory.Build.props", Xml("<PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>"));

        // The folder of the project is the first of the twenty.
        Assert.True(Read(Below(19), PathRules.Posix, (Below(19), Xml("")), props).IsTest);
        Assert.False(Read(Below(20), PathRules.Posix, (Below(20), Xml("")), props).IsTest);
    }

    [Fact]
    public void The_files_above_are_found_up_to_the_root_of_a_drive_and_of_a_share()
    {
        foreach (var root in new[] { @"C:\", @"\\server\share\" })
        {
            var files = new MemoryReader(PathRules.Windows, root);
            files.Write("Directory.Build.props", Xml("<PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>"));
            files.Write("a/T.csproj", Xml(""));

            Assert.True(ProjectFacts.Read(files.At("a/T.csproj"), files).IsTest);
        }
    }

    [Fact]
    public void IsTestProject_false_wins_over_the_test_SDK() =>
        Assert.False(Read((Project, Xml("<PropertyGroup><IsTestProject>false</IsTestProject></PropertyGroup>" + TestSdk))).IsTest);

    [Fact]
    public void A_missing_project_is_no_test_project()
    {
        var facts = Read();

        Assert.False(facts.IsTest);
        Assert.False(facts.UsesTestingPlatform);
        Assert.Empty(facts.Packages);
        Assert.Equal("", facts.Sdk);
        Assert.Empty(facts.TargetFrameworks);
        Assert.Null(facts.Framework);
    }

    [Fact]
    public void Package_names_match_in_any_case()
    {
        var facts = Read((Project, Xml("""
            <ItemGroup>
              <PackageReference Include="microsoft.net.test.SDK" Version="17.11.1" />
              <packagereference include="Coverlet.MSBuild" />
            </ItemGroup>
            """)));

        Assert.True(facts.IsTest);
        Assert.Contains("coverlet.msbuild", facts.Packages);
    }

    [Theory]
    [InlineData("""<Sdk Name="MSTest.Sdk/3.6.4" />""", true)]
    [InlineData("<EnableMSTestRunner>true</EnableMSTestRunner>", true)]
    [InlineData("<EnableNUnitRunner>true</EnableNUnitRunner>", true)]
    [InlineData("<UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>", true)]
    [InlineData("<TestingPlatformDotnetTestSupport>true</TestingPlatformDotnetTestSupport>", true)]
    [InlineData("""<PackageReference Include="TUnit" />""", true)]
    [InlineData("""<PackageReference Include="Microsoft.NET.Test.Sdk" />""", false)]
    [InlineData("<EnableMSTestRunner>false</EnableMSTestRunner>", false)]
    public void What_selects_the_testing_platform(string element, bool expected)
    {
        Assert.Equal(expected, Read((Project, $"<Project>{element}</Project>")).UsesTestingPlatform);
        Assert.True(Read((Project, """<Project Sdk="MSTest.Sdk/3.6.4" />""")).UsesTestingPlatform);
    }

    [Fact]
    public void The_nearest_global_json_may_select_the_testing_platform()
    {
        var outer = ("global.json", """
            {
              // comments are allowed
              "sdk": { "version": "10.0.100" },
              "test": { "runner": "Microsoft.Testing.Platform" }
            }
            """);

        Assert.True(Read((Project, Xml(TestSdk)), outer).UsesTestingPlatform);
        var nearer = ("tests/global.json", """{ "test": { "runner": "VSTest" } }""");
        Assert.False(Read((Project, Xml(TestSdk)), outer, nearer).UsesTestingPlatform);
    }

    [Theory]
    [InlineData("""{ "test": { "options": { "x": [1, 2] }, "runner": "Microsoft.Testing.Platform" } }""", true)]
    [InlineData("""{ "Test": { "Runner": "microsoft.testing.platform" }, }""", true)]
    [InlineData("""{ "test": { "runner": "Microsoft.Testing.Platform" """, true)]
    [InlineData("""
        {
          // "test": { "runner": "Microsoft.Testing.Platform" }
          "sdk": { "version": "8.0.100" }
        }
        """, false)]
    [InlineData("""{ "other": { "test": { "runner": "Microsoft.Testing.Platform" } } }""", false)]
    [InlineData("""{ "test": { "other": { "runner": "Microsoft.Testing.Platform" } } }""", false)]
    [InlineData("""{ "test": { "runner": ["Microsoft.Testing.Platform"] } }""", false)]
    [InlineData("""{ "test": "runner", "runner": "Microsoft.Testing.Platform" }""", false)]
    [InlineData("""["test", { "runner": "Microsoft.Testing.Platform" }]""", false)]
    [InlineData("""Microsoft.Testing.Platform""", false)]
    [InlineData("", false)]
    public void The_runner_of_global_json_is_read_as_the_SDK_reads_it(string json, bool expected) =>
        Assert.Equal(expected, Read((Project, Xml("")), ("global.json", json)).UsesTestingPlatform);

    [Fact]
    public void MSTest_Sdk_with_UseVSTest_runs_on_VSTest()
    {
        var facts = Read((Project, """
            <Project Sdk="MSTest.Sdk"><PropertyGroup><UseVSTest>true</UseVSTest></PropertyGroup></Project>
            """));

        Assert.True(facts.IsTest);
        Assert.False(facts.UsesTestingPlatform);
        Assert.Equal("MSTest.Sdk", facts.Sdk);
        Assert.Equal(DotnetTestFramework.MSTest, facts.Framework);
    }

    [Theory]
    [InlineData("MSTest.TestFramework;MSTest.TestAdapter", DotnetTestFramework.MSTest)]
    [InlineData("MSTest", DotnetTestFramework.MSTest)]
    [InlineData("NUnit;NUnit3TestAdapter", DotnetTestFramework.NUnit)]
    [InlineData("xunit.v3", DotnetTestFramework.Xunit3)]
    [InlineData("xunit.v3.mtp-v2", DotnetTestFramework.Xunit3)]
    [InlineData("xunit", DotnetTestFramework.Xunit)]
    [InlineData("xunit.core", DotnetTestFramework.Xunit)]
    [InlineData("TUnit", DotnetTestFramework.TUnit)]
    [InlineData("Microsoft.NET.Test.Sdk", null)]
    public void The_framework_is_told_by_the_packages(string packages, DotnetTestFramework? expected) =>
        Assert.Equal(expected, Read((Project, Xml(References(packages)))).Framework);

    [Fact]
    public void TUnit_and_IsTestProject_make_a_test_project()
    {
        Assert.True(Read((Project, Xml(References("TUnit")))).IsTest);
        Assert.True(Read((Project, Xml("<PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>"))).IsTest);
        Assert.False(Read((Project, Xml(References("xunit")))).IsTest);
    }

    [Fact]
    public void A_testing_platform_project_with_a_framework_needs_no_test_SDK()
    {
        const string Runner = "<UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>";
        Assert.True(Read((Project, Xml(Runner + References("xunit.v3")))).IsTest);
        Assert.False(Read((Project, Xml(Runner))).IsTest);
        Assert.False(Read((Project, Xml(Runner + "<IsTestProject>false</IsTestProject>" + References("xunit.v3")))).IsTest);
    }

    [Theory]
    [InlineData("xunit.v3.assert;xunit.v3.extensibility.core")]
    [InlineData("NUnit")]
    [InlineData("NUnit;NUnit3TestAdapter")]
    [InlineData("MSTest.TestFramework")]
    [InlineData("xunit.v3.mtp-")]
    public void A_library_under_a_testing_platform_global_json_is_no_test_project(string packages)
    {
        var facts = Read((Project, Xml(References(packages))), ("global.json", PlatformRunner));

        Assert.True(facts.UsesTestingPlatform);
        Assert.False(facts.IsTest);
    }

    [Theory]
    [InlineData("xunit.v3", "")]
    [InlineData("xunit.v3.core", "")]
    [InlineData("xunit.v3.mtp-v1", "")]
    [InlineData("xunit.v3.core.mtp-v2", "")]
    [InlineData("NUnit;NUnit3TestAdapter", "<EnableNUnitRunner>true</EnableNUnitRunner>")]
    [InlineData("MSTest", "<EnableMSTestRunner>true</EnableMSTestRunner>")]
    [InlineData("MSTest.TestAdapter;MSTest.TestFramework", "<EnableMSTestRunner>true</EnableMSTestRunner>")]
    public void A_test_application_under_a_testing_platform_global_json_is_a_test_project(string packages, string properties) =>
        Assert.True(Read(
            (Project, Xml($"<PropertyGroup>{properties}</PropertyGroup>{References(packages)}")),
            ("global.json", PlatformRunner)).IsTest);

    [Fact]
    public void A_testing_platform_project_that_is_a_library_is_no_test_project()
    {
        const string Library = "<PropertyGroup><OutputType>Library</OutputType></PropertyGroup>";
        Assert.False(Read((Project, Xml(Library + References("xunit.v3"))), ("global.json", PlatformRunner)).IsTest);
        Assert.False(Read((Project, Xml(Library + References("TUnit"))), ("global.json", PlatformRunner)).IsTest);
        Assert.False(Read((Project, $"""<Project Sdk="MSTest.Sdk">{Library}</Project>""")).IsTest);
        // On VSTest a test project is a library.
        Assert.True(Read((Project, Xml(Library + TestSdk))).IsTest);
    }

    [Fact]
    public void A_condition_with_a_sign_in_it_does_not_hide_the_element()
    {
        const string Newer = """Condition="'$(Level)' > '1'" """;
        var facts = Read((Project, $"""
            <Project {Newer} Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><IsTestProject {Newer}>true</IsTestProject></PropertyGroup>
              <ItemGroup><PackageReference {Newer} Include="xunit" /></ItemGroup>
            </Project>
            """));

        Assert.True(facts.IsTest);
        Assert.Equal("Microsoft.NET.Sdk", facts.Sdk);
        Assert.Equal(["xunit"], facts.Packages);

        var imported = Read((Project, Xml("")), ("Directory.Build.props", $"""
            <Project><PropertyGroup {Newer}><IsTestProject>true</IsTestProject></PropertyGroup></Project>
            """));
        Assert.False(imported.IsTest);
    }

    [Fact]
    public void A_conditional_element_of_an_imported_file_is_left_out_with_all_that_is_in_it()
    {
        var facts = Read((Project, Xml("")), ("Directory.Build.props", Xml("""
            <Choose>
              <When Condition="'$(A)' == '1'">
                <Choose>
                  <When Condition="'$(B)' == '1'"><PropertyGroup><Nullable>enable</Nullable></PropertyGroup></When>
                </Choose>
                <PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>
              </When>
            </Choose>
            <ItemGroup><PackageReference Include="After" /></ItemGroup>
            """)));

        Assert.False(facts.IsTest);
        Assert.Equal(["after"], facts.Packages);
    }

    [Fact]
    public void An_empty_element_sets_a_property_to_nothing()
    {
        var props = ("Directory.Build.props", Xml("<PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>"));

        Assert.True(Read((Project, Xml("")), props).IsTest);
        Assert.False(Read((Project, Xml("<PropertyGroup><IsTestProject></IsTestProject></PropertyGroup>")), props).IsTest);
        Assert.False(Read((Project, Xml("<PropertyGroup><IsTestProject /></PropertyGroup>")), props).IsTest);
    }

    [Fact]
    public void An_empty_list_of_target_frameworks_leaves_the_single_one() =>
        Assert.Equal(["net8.0"], Read(
            (Project, Xml("<TargetFrameworks></TargetFrameworks><TargetFramework>net8.0</TargetFramework>")),
            ("Directory.Build.props", Xml("<TargetFrameworks>net8.0;net9.0</TargetFrameworks>"))).TargetFrameworks);

    [Fact]
    public void Text_that_looks_like_elements_does_not_count() =>
        Assert.Empty(Read((Project, Xml("""
            <Target Name="x"><Code><![CDATA[ var s = "<PackageReference Include='xunit' /> <!--"; ]]></Code></Target>
            """))).Packages);

    [Fact]
    public void A_file_that_is_cut_short_gives_what_it_has()
    {
        var facts = Read((Project, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>
              <ItemGroup><PackageReference Include="xunit" /><PackageReference Include="nun
            """));

        Assert.True(facts.IsTest);
        Assert.Equal(["xunit"], facts.Packages);
    }

    private static ProjectFacts Read(params (string Path, string Text)[] files) => Read(Project, PathRules.Posix, files);

    private static ProjectFacts Read(string project, PathRules rules, params (string Path, string Text)[] files)
    {
        var reader = Files(rules, files);
        return ProjectFacts.Read(reader.At(project), reader);
    }

    private static MemoryReader Files(params (string Path, string Text)[] files) => Files(PathRules.Posix, files);

    private static MemoryReader Files(PathRules rules, (string Path, string Text)[] files)
    {
        var reader = new MemoryReader(rules);
        foreach (var (path, text) in files) reader.Write(path, text);
        return reader;
    }

    private static string Xml(string body) => $"<Project Sdk=\"Microsoft.NET.Sdk\">\n{body}\n</Project>\n";

    private static string References(string packages) =>
        $"<ItemGroup>{string.Concat(packages.Split(';').Select(name => $"<PackageReference Include=\"{name}\" />"))}</ItemGroup>";
}
