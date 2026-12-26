using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Runner;

public class WindowsCommandLineTests
{
    private const string File = "command-line.json";

    public static TheoryData<string> Arguments => Golden.Names(File, "quoteForCmd");

    public static TheoryData<string> Commands => Golden.Names(File, "cmdCommandLine");

    [Theory]
    [MemberData(nameof(Arguments))]
    public void Quotes_an_argument_for_cmd(string argument)
    {
        var @case = Golden.Case(File, "quoteForCmd", argument);
        Assert.Equal((string)@case["expected"]!, WindowsCommandLine.QuoteForCmd(argument, twice: false));
        Assert.Equal((string)@case["doubled"]!, WindowsCommandLine.QuoteForCmd(argument, twice: true));
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void Writes_the_line_of_a_command_file(string name)
    {
        var @case = Golden.Case(File, "cmdCommandLine", name);
        Assert.Equal((string)@case["expected"]!, WindowsCommandLine.ForCmd((string)@case["command"]!, Golden.Texts(@case["args"])));
    }

    [Theory]
    [InlineData(@"node_modules\.bin\jest.cmd", true)]
    [InlineData(@"C:\web\node_modules\.bin\JEST.CMD", true)]
    [InlineData(@"node_modules\.bin\jest.cmd.bat", false)]
    [InlineData(@"node_modules\.bin\deeper\jest.cmd", false)]
    public void Only_the_shims_of_packages_get_their_arguments_escaped_twice(string command, bool twice) =>
        Assert.EndsWith(" " + WindowsCommandLine.QuoteForCmd("a b", twice), WindowsCommandLine.ForCmd(command, ["a b"]));

    [Theory]
    [InlineData("npm", true)]
    [InlineData("NPX", true)]
    [InlineData(@"C:\tools\build.CMD", true)]
    [InlineData("run.bat", true)]
    [InlineData("node", false)]
    [InlineData("npm.exe", false)]
    public void Knows_what_only_cmd_can_start(string command, bool expected) => Assert.Equal(expected, WindowsCommandLine.NeedsCmd(command));

    [Theory]
    [InlineData("test -p:X=1", "test", "-p:X=1")]
    [InlineData("\"a b\" \"\"", "a b", "")]
    [InlineData(@"C:\dir\ ""C:\my dir\\"" ""say \""hi\\\""""", @"C:\dir\", @"C:\my dir\", @"say ""hi\""")]
    [InlineData("\"a\tb\" a&b", "a\tb", "a&b")]
    public void Joins_arguments_as_Windows_splits_them(string expected, params string[] arguments) =>
        Assert.Equal(expected, WindowsCommandLine.Join(arguments));
}
