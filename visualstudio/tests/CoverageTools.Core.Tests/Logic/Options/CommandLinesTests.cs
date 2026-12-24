using CoverageTools.VisualStudio.Logic.Options;

namespace CoverageTools.Core.Tests.Logic.Options;

public class CommandLinesTests
{
    [Fact]
    public void A_line_is_a_directory_and_its_command_line()
    {
        Assert.Equal(
            [new("api", "make coverage"), new(".", "run --out=${coverageDir}"), new("my tools/db", "\"a b\" c")],
            CommandLines.Parse(["api = make coverage", ".=run --out=${coverageDir}", "  my tools/db   =   \"a b\" c  "]));
    }

    [Theory]
    [InlineData("make coverage")]
    [InlineData("= make coverage")]
    [InlineData("api =")]
    [InlineData("api = ")]
    public void A_line_without_one_of_the_two_is_refused(string line) =>
        Assert.Equal(
            $"Write each command as: directory = command line. This one is not: \"{line}\".",
            Assert.Throws<FormatException>(() => CommandLines.Parse(["web = npm test", line])).Message);

    [Fact]
    public void A_directory_has_one_command() =>
        Assert.Equal(
            "There are two commands for the directory \"./api\".",
            Assert.Throws<FormatException>(() => CommandLines.Parse(["api = a", "./api = b"])).Message);
}
