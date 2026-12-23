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
        Assert.Null(PackageJson.Read("/golden-root/gone/package.json", new MemoryReader(PathRules.Posix)));
    }

    /// <summary>A tool is configured by its key, whatever the value; in what lies deeper it means nothing.</summary>
    [Fact]
    public void Knows_which_tools_it_configures()
    {
        Assert.True(Read("""{"jest":{}}""")!.Has("jest"));
        Assert.True(Read("""{"jest":null}""")!.Has("jest"));
        Assert.False(Read("""{"devDependencies":{"jest":"1"},"Jest":{},"x":"jest"}""")!.Has("jest"));
    }

    /// <summary>npm takes nothing but what the standard has, so neither may this: Json.NET alone reads most of these.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("{")]
    [InlineData("}")]
    [InlineData("""{"a" """)]
    [InlineData("""{"a":""")]
    [InlineData("""{"a":1""")]
    [InlineData("""{"a":1,""")]
    [InlineData("""{"a":1,}""")]
    [InlineData("""{,"a":1}""")]
    [InlineData("""{"a":1,,"b":2}""")]
    [InlineData("""{"a":1 "b":2}""")]
    [InlineData("""{"a" 1}""")]
    [InlineData("""{"a"::1}""")]
    [InlineData("""{"a":[1,]}""")]
    [InlineData("""{"a":[,1]}""")]
    [InlineData("""{"a":[1 2]}""")]
    [InlineData("""{"a":[1}""")]
    [InlineData("""{"a":{]}""")]
    [InlineData("""{"a":[}]""")]
    [InlineData("""{"a":[1:2]}""")]
    [InlineData("""{a:1}""")]
    [InlineData("""{1:1}""")]
    [InlineData("""{'a':1}""")]
    [InlineData("""{"a":'b'}""")]
    [InlineData("""{"a":1} x""")]
    [InlineData("""{"a":1}{}""")]
    [InlineData("""{"a":1}//""")]
    [InlineData("""{/**/"a":1}""")]
    [InlineData("""{"a":01}""")]
    [InlineData("""{"a":-}""")]
    [InlineData("""{"a":-a}""")]
    [InlineData("""{"a":+1}""")]
    [InlineData("""{"a":.5}""")]
    [InlineData("""{"a":1.}""")]
    [InlineData("""{"a":1e}""")]
    [InlineData("""{"a":1e+}""")]
    [InlineData("""{"a":0x1}""")]
    [InlineData("""{"a":1_0}""")]
    [InlineData("""{"a":NaN}""")]
    [InlineData("""{"a":Infinity}""")]
    [InlineData("""{"a":undefined}""")]
    [InlineData("""{"a":True}""")]
    [InlineData("""{"a":nul}""")]
    [InlineData("""{"a":nullx}""")]
    [InlineData("""{"a":new Date(1)}""")]
    [InlineData("""{"a":"b}""")]
    [InlineData("""{"a":"\"}""")]
    [InlineData("""{"a":"\x41"}""")]
    [InlineData("""{"a":"\'"}""")]
    [InlineData("""{"a":"\u12g4"}""")]
    [InlineData("""{"a":"\u123"}""")]
    [InlineData("{\"a\":\"\t\"}")]
    [InlineData("{\"a\":\"b\nc\"}")]
    [InlineData("{\"a\":\"b\\\nc\"}")]
    [InlineData("\ufeff{}")]
    [InlineData("{\u00a0}")]
    [InlineData("{}\u0085")]
    [InlineData("{}\0")]
    [InlineData("[]")]
    [InlineData("""[{"a":1}]""")]
    [InlineData("null")]
    [InlineData("1")]
    [InlineData("\"{}\"")]
    public void Refuses_what_is_not_a_JSON_object(string text) => Assert.Null(Read(text));

    [Theory]
    [InlineData("{}")]
    [InlineData(" \t\r\n{ \t\r\n} \t\r\n")]
    [InlineData("""{"a":[],"b":{},"c":[[],{}],"d":[1,"2",null,true,false,{"e":[3]}]}""")]
    [InlineData("""{ "a" : [ 1 , 2 ] , "b" : { "c" : 3 } }""")]
    [InlineData("""{"a":0,"b":-0,"c":10,"d":-1.50,"e":1e5,"f":1E-5,"g":0.1e+05}""")]
    [InlineData("""{"a":"\"\\\/\b\f\n\r\t\u00e9\uD83D\uDE00\ud800"}""")]
    [InlineData("{\"a\":\"\u007f\u2028\u2029\ud800\"}")]
    [InlineData("""{"\u0061":1,"a":2}""")]
    public void Reads_all_that_is_one(string text) => Assert.NotNull(Read(text));

    [Theory]
    [InlineData("""\"\\\/\b\f\n\r\t""", "\"\\/\b\f\n\r\t")]
    [InlineData("""\u00e9\u00E9 \uD83D\uDE00""", "\u00e9\u00e9 \ud83d\ude00")]
    [InlineData("""a\\u0041""", "a\\u0041")]
    [InlineData("", "")]
    [InlineData("'", "'")]
    public void Reads_escapes(string written, string expected)
    {
        Assert.Equal(expected, Read($$"""{"name":"{{written}}"}""")!.Name);
        Assert.Equal(expected, Read($$$"""{"scripts":{"{{{written}}}":"{{{written}}}"}}""")!.Scripts[expected]);
    }

    [Fact]
    public void Takes_the_last_of_two_members_with_one_name()
    {
        var package = Read("""{"name":"a","scripts":{"test":"mocha","\u0074est":"jest"},"name":1,"scripts":{"test":"vitest","test":1}}""")!;
        Assert.Null(package.Name);
        Assert.Empty(package.Scripts);
        Assert.Equal("jest", Read("""{"scripts":{"test":1,"test":"jest"}}""")!.Scripts["test"]);
    }

    /// <summary>Visual Studio gives a thread 1 MB of stack, and a stack that overflows takes the whole process with it.</summary>
    [Fact]
    public void Reads_what_is_nested_deeper_than_a_stack()
    {
        const int depth = 200_000;
        var nested = string.Concat(Enumerable.Repeat("[", depth)) + string.Concat(Enumerable.Repeat("]", depth));
        PackageJson? package = null;
        var thread = new Thread(() => package = Read($$$"""{"x":{{{nested}}},"name":"a","scripts":{"y":{{{nested}}},"test":"jest"}}"""), 256 * 1024);
        thread.Start();
        thread.Join();
        Assert.Equal("a", package!.Name);
        Assert.Equal("jest", package.Scripts["test"]);
        Assert.Null(Read($$"""{"x":{{nested}}]}"""));
    }
}
