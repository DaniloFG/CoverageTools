using CoverageTools.Core.Adapters;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Support;

public class GoldenTests
{
    [Fact]
    public void A_case_without_rules_holds_for_both_platforms()
    {
        Assert.Equal([PathRules.Posix, PathRules.Windows], Golden.RulesOf(new JObject()));
        Assert.Equal([PathRules.Posix], Golden.RulesOf(new JObject { ["rules"] = "posix" }));
        Assert.Equal([PathRules.Windows], Golden.RulesOf(new JObject { ["rules"] = "windows" }));
    }

    [Fact]
    public void Only_what_differs_on_Windows_is_written_twice()
    {
        var @case = new JObject { ["expected"] = "a" };
        Assert.Equal("a", (string?)Golden.Expected(@case, PathRules.Windows));

        @case["windows"] = JValue.CreateNull();
        Assert.Equal(JTokenType.Null, Golden.Expected(@case, PathRules.Windows).Type);
        Assert.Equal("a", (string?)Golden.Expected(@case, PathRules.Posix));
    }

    [Fact]
    public void Results_get_the_names_of_the_places()
    {
        Assert.Equal(
            @"node ${c8} ""${root}\a b"" -o ${tmp}",
            Golden.Named(@"node C:\golden-c8\c8.js ""C:\golden-root\a b"" -o C:\golden-tmp", PathRules.Windows));
        Assert.Equal("${root}/a/b.cs", Golden.Portable(@"C:\golden-root\a\b.cs", PathRules.Windows));
        Assert.Equal(@"${root}/a\b", Golden.Portable(@"/golden-root/a\b", PathRules.Posix));
        Assert.Equal("${root}/src", Golden.Portable(@"D:\x\src", PathRules.Windows, root: @"D:\x"));

        var state = new JObject { [@"project:C:\golden-root\p"] = new JArray(@"C:\golden-root\p\a.cs", 1, true, JValue.CreateNull()) };
        var expected = new JObject { ["project:${root}/p"] = new JArray("${root}/p/a.cs", 1, true, JValue.CreateNull()) };
        Golden.Equal(expected, Golden.Portable(state, PathRules.Windows));
    }

    [Fact]
    public void A_difference_is_shown_where_it_is()
    {
        var expected = new JObject { ["a"] = 1, ["b"] = new JArray(1, 2) };
        Golden.Equal(expected, expected.DeepClone());

        var failure = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Golden.Equal(expected, new JObject { ["a"] = 1, ["b"] = new JArray(1, 3) }, "the case"));
        Assert.StartsWith("the case\nThey part at line 5. Expected:\n  {", failure.Message);
        Assert.Contains("\n>     2", failure.Message);
        Assert.Contains("\n>     3", failure.Message);

        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Golden.Equal(expected, new JObject { ["b"] = new JArray(1, 2), ["a"] = 1 }));
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Golden.Equal(new JArray(), new JArray(1)));
    }

    [Fact]
    public void Settings_are_the_defaults_with_what_differs()
    {
        Assert.Equal(Settings.Default, Golden.SettingsOf(null, new JObject()));

        var settings = Golden.SettingsOf(
            new JObject { ["nestedProjects"] = "outer", ["nodeExtraArgs"] = new JArray("--ci"), ["commands"] = new JObject { ["api"] = "make" } },
            new JObject { ["nodeExtraArgs"] = new JArray("--bail") });

        Assert.Equal(
            Settings.Default with { NestedProjects = NestedProjects.Outer, NodeExtraArgs = ["--bail"], Commands = [new("api", "make")] },
            settings);
    }

    [Theory]
    [InlineData("samples", "node-jest", "src/calc.test.js")]
    [InlineData("custom", "a command that names the coverage directory twice", "legacy app/x.txt")]
    public void The_files_of_a_case_are_its_own_or_those_of_the_repository(string section, string name, string file)
    {
        var files = MemoryReader.OfCase(Golden.Case("plans.json", section, name), PathRules.Windows);
        Assert.Equal(PathKind.File, files.KindOf(files.At(file)));
    }
}
