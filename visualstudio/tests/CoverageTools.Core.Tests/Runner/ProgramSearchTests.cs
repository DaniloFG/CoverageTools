using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Runner;

public class ProgramSearchTests
{
    private const string Project = @"C:\work\Área de teste";
    private const string SearchPath = @"C:\tools;;D:\node js\;""C:\quoted; dir"";bin;C:\last";

    [Theory]
    [InlineData("dotnet", @"C:\last\dotnet.exe", @"C:\last\dotnet.exe")]
    [InlineData("dotnet", @"C:\last\dotnet.exe|C:\tools\dotnet.exe", @"C:\tools\dotnet.exe")]
    [InlineData("node", @"D:\node js\node.exe", @"D:\node js\node.exe")]
    [InlineData("node", @"C:\quoted; dir\node.exe", @"C:\quoted; dir\node.exe")]
    [InlineData("node.exe", @"C:\tools\node.exe", @"C:\tools\node.exe")]
    [InlineData("NODE.EXE", @"C:\tools\node.exe", @"C:\tools\NODE.EXE")]
    [InlineData("python3.11", @"C:\tools\python3.11.exe", @"C:\tools\python3.11.exe")]
    [InlineData("tool", @"C:\tools\tool.exe|C:\tools\tool.com", @"C:\tools\tool.com")]
    [InlineData("tool.com", @"C:\tools\tool.com.exe|C:\tools\tool.com", @"C:\tools\tool.com")]
    [InlineData("tool", @"C:\work\Área de teste\bin\tool.exe", @"C:\work\Área de teste\bin\tool.exe")]
    public void A_name_is_looked_for_in_the_PATH_of_the_process(string command, string files, string expected) =>
        Assert.Equal(expected, Find(PathRules.Windows, command, Project, SearchPath, files));

    [Theory]
    [InlineData(@"tools\run", @"C:\work\Área de teste\tools\run.exe", @"C:\work\Área de teste\tools\run.exe")]
    [InlineData("./tools/run.exe", @"C:\work\Área de teste\tools\run.exe", @"C:\work\Área de teste\tools\run.exe")]
    [InlineData(@"..\run.exe", @"C:\work\run.exe", @"C:\work\run.exe")]
    [InlineData("C:run", @"C:\tools\run.exe|C:\work\Área de teste\run.exe", @"C:\work\Área de teste\run.exe")]
    [InlineData(@"D:\Program Files\python.exe", @"D:\Program Files\python.exe", @"D:\Program Files\python.exe")]
    [InlineData("D:/Program Files/python", @"D:\Program Files\python.exe", @"D:\Program Files\python.exe")]
    [InlineData(@"\\server\share\run.exe", @"\\server\share\run.exe", @"\\server\share\run.exe")]
    public void A_path_starts_at_the_directory_of_the_process(string command, string files, string expected) =>
        Assert.Equal(expected, Find(PathRules.Windows, command, Project, SearchPath, files));

    [Theory]
    [InlineData("dotnet", @"C:\work\Área de teste\dotnet.exe")]
    [InlineData("dotnet", @"C:\tools\dotnet")]
    [InlineData("dotnet", @"C:\tools\dotnet.cmd")]
    [InlineData("tool.txt", @"C:\elsewhere\tool.txt")]
    [InlineData("tool.", @"C:\tools\tool.")]
    [InlineData(@"tools\run", @"C:\tools\tools\run.exe")]
    [InlineData("", @"C:\tools\.exe|C:\tools")]
    public void What_is_not_there_is_not_found(string command, string files) =>
        Assert.Null(Find(PathRules.Windows, command, Project, SearchPath, files));

    [Theory]
    [InlineData("node", "/usr/bin/node|/opt/node/bin/node", "/opt/node/bin/node")]
    [InlineData("./run", "/work/api/run", "/work/api/run")]
    [InlineData("bin/run", "/work/api/bin/run", "/work/api/bin/run")]
    [InlineData("/x/run", "/x/run", "/x/run")]
    [InlineData("tool", "/work/api/tool", "/work/api/tool")]
    [InlineData(@"a\b", @"/usr/bin/a\b", @"/usr/bin/a\b")]
    [InlineData("a:b", "/usr/bin/a:b", "/usr/bin/a:b")]
    [InlineData("node", "/usr/bin/node.exe", null)]
    [InlineData("run", "/run", null)]
    public void Elsewhere_there_are_no_extensions_and_an_empty_entry_is_the_directory(string command, string files, string? expected) =>
        Assert.Equal(expected, Find(PathRules.Posix, command, "/work/api", "/opt/node/bin::/usr/bin", files));

    [Fact]
    public void Without_a_PATH_only_paths_are_found()
    {
        Assert.Null(Find(PathRules.Windows, "dotnet", Project, "", @"C:\dotnet.exe"));
        Assert.Equal(@"C:\dotnet.exe", Find(PathRules.Windows, @"C:\dotnet", Project, "", @"C:\dotnet.exe"));
    }

    private static string? Find(PathRules rules, string command, string directory, string searchPath, string files) =>
        ProgramSearch.Find(command, directory, searchPath, rules, new HashSet<string>(files.Split('|'), rules.Comparer).Contains);
}
