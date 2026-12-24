using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Adapters;

public class PackageJsonTests
{
    private static PackageJson? Read(string text)
    {
        var files = new MemoryReader(PathRules.Posix);
        files.Write("package.json", text);
        return PackageJson.Read(files.At("package.json"), files);
    }

    [Fact]
    public void Reads_the_name_and_the_scripts_that_are_texts()
    {
        var package = Read("""{"name":"@scope/a","scripts":{"test":"jest","n":1,"o":{"x":"y"},"":"empty"},"version":"1.0.0"}""")!;
        Assert.Equal("@scope/a", package.Name);
        Assert.Equal([":empty", "test:jest"], package.Scripts.Select(script => $"{script.Key}:{script.Value}").Order(StringComparer.Ordinal));
        Assert.Null(Read("""{"name":["a"]}""")!.Name);
        Assert.Empty(Read("""{"scripts":["test"]}""")!.Scripts);
        Assert.Empty(Read("{}")!.Scripts);
    }

    /// <summary>A tool is configured by its key, whatever the value; in what lies deeper it means nothing.</summary>
    [Fact]
    public void Knows_which_tools_it_configures()
    {
        Assert.True(Read("""{"jest":{}}""")!.Has("jest"));
        Assert.True(Read("""{"jest":null}""")!.Has("jest"));
        Assert.False(Read("""{"devDependencies":{"jest":"1"},"Jest":{},"x":"jest"}""")!.Has("jest"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("""{"name":"a",}""")]
    [InlineData("""{"name":"a"} // a comment""")]
    [InlineData("""[{"name":"a"}]""")]
    [InlineData("null")]
    [InlineData("\"{}\"")]
    public void Refuses_what_is_not_a_JSON_object(string text) => Assert.Null(Read(text));

    [Fact]
    public void Is_none_when_there_is_no_file() =>
        Assert.Null(PackageJson.Read("/golden-root/gone/package.json", new MemoryReader(PathRules.Posix)));

    [Fact]
    public void Takes_the_last_of_two_members_with_one_name()
    {
        var package = Read("""{"name":"a","scripts":{"test":"mocha","\u0074est":"jest"},"name":1,"scripts":{"test":"vitest","test":1}}""")!;
        Assert.Null(package.Name);
        Assert.Empty(package.Scripts);
        Assert.Equal("jest", Read("""{"scripts":{"test":1,"\u0074est":"jest"}}""")!.Scripts["test"]);
    }

    /// <summary>Visual Studio gives a thread 1 MB of stack, and a stack that overflows takes the whole process with it.</summary>
    [Fact]
    public void Refuses_what_is_nested_without_end()
    {
        var nested = new string('[', 200_000) + new string(']', 200_000);
        var package = PackageJson.Empty;
        var thread = new Thread(() => package = Read($$$"""{"name":"a","x":{{{nested}}}}"""), 256 * 1024);
        thread.Start();
        thread.Join();
        Assert.Null(package);
    }
}
