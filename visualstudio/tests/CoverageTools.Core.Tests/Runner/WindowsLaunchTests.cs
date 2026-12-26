using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Runner;

public class WindowsLaunchTests
{
    private const string Project = @"C:\work dir\api";
    private const string Cmd = @"C:\Windows\system32\cmd.exe";

    private static readonly HashSet<string> Files =
        new(StringComparer.OrdinalIgnoreCase) { Cmd, @"C:\dotnet\dotnet.exe", @"C:\Program Files\nodejs\node.exe", @"D:\my shell\cmd.exe" };

    [Theory]
    [InlineData("dotnet", @"C:\dotnet\dotnet.exe", "dotnet")]
    [InlineData(@"C:\Program Files\nodejs\node", @"C:\Program Files\nodejs\node.exe", @"""C:\Program Files\nodejs\node""")]
    public void A_program_is_started_by_its_path_and_told_the_name_it_was_called_by(string command, string program, string name) => Assert.Equal(
        new WindowsLaunch(program, name + @" test ""a b.csproj"" """" ""say \""x\"""" C:\out\"),
        Of(new CommandSpec(command, ["test", "a b.csproj", "", "say \"x\"", @"C:\out\"], Project)));

    [Theory]
    [InlineData("npx", @"npx ^""jest^"" ^""a^ b^""")]
    [InlineData("npm.CMD", @"npm.CMD ^""jest^"" ^""a^ b^""")]
    [InlineData("./tools/run.bat", @".\tools\run.bat ^""jest^"" ^""a^ b^""")]
    [InlineData("node_modules/.bin/jest.cmd", @"node_modules\.bin\jest.cmd ^^^""jest^^^"" ^^^""a^^^ b^^^""")]
    public void A_cmd_or_bat_file_is_run_by_cmd(string command, string line) =>
        Assert.Equal(new WindowsLaunch(Cmd, Cmd + @" /d /s /c """ + line + "\""), Of(new CommandSpec(command, ["jest", "a b"], Project)));

    [Fact]
    public void A_line_for_the_shell_is_given_to_it_as_it_is()
    {
        const string Line = @"npm test -- ""a b"" && echo %PATH% > ""x y.txt""";
        Assert.Equal(
            new WindowsLaunch(Cmd, Cmd + @" /d /s /c """ + Line + "\""),
            Of(new CommandSpec(Line, ["ignored"], Project) { Shell = true }));
    }

    [Fact]
    public void The_shell_is_the_one_of_the_environment()
    {
        var spec = new CommandSpec("npm", [], Project);
        Assert.Equal(new WindowsLaunch(@"D:\my shell\cmd.exe", @"""D:\my shell\cmd.exe"" /d /s /c ""npm"""), Of(spec, ("ComSpec", @"D:\my shell\cmd.exe")));
        Assert.Equal(Cmd, Of(spec, ("PATH", @"C:\Windows\system32"))?.Program);
    }

    [Fact]
    public void A_program_that_does_not_exist_is_no_launch()
    {
        Assert.Null(Of(new CommandSpec("python", [], Project)));
        Assert.Null(Of(new CommandSpec("dotnet", [], Project), ("PATH", "")));
        Assert.Null(Of(new CommandSpec("npm", [], Project), ("PATH", @"C:\nowhere")));
    }

    [Fact]
    public void The_environment_is_one_text_sorted_by_name()
    {
        var block = WindowsLaunch.EnvironmentBlock(new Dictionary<string, string>
        {
            ["b"] = "2", ["_x"] = "é 日本", ["C"] = "a=b;c", ["A"] = "", ["ProgramFiles(x86)"] = "p",
        });
        Assert.Equal("A=\0b=2\0C=a=b;c\0ProgramFiles(x86)=p\0_x=é 日本\0\0", System.Text.Encoding.Unicode.GetString(block));
    }

    private static WindowsLaunch? Of(CommandSpec spec, params (string Name, string Value)[] environment)
    {
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (environment.Length == 0) environment = [("COMSPEC", Cmd), ("Path", @"C:\Windows\system32;C:\dotnet")];
        foreach (var (name, value) in environment) variables[name] = value;
        return WindowsLaunch.Of(spec, variables, Files.Contains);
    }
}
