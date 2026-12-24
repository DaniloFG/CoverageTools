using CoverageTools.Core.Tests.Model;
using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Projects;

public class SolutionFilesGoldenTests
{
    private const string File = "dotnet.json";

    public static TheoryData<string> Solutions => Golden.Names(File, "solutions");

    [Theory]
    [MemberData(nameof(Solutions))]
    public void Lists_the_projects(string name)
    {
        var @case = Golden.Case(File, "solutions", name);
        foreach (var rules in Golden.RulesOf(@case))
        {
            var solution = new MemoryReader(rules).At((string)@case["path"]!);
            var projects = SolutionFiles.ProjectsIn(Golden.Text(@case["text"]!), solution, rules);
            Golden.Equal(Golden.Expected(@case, rules), Golden.Portable(new JArray(projects), rules));
        }
    }
}

public class SolutionFilesTests
{
    private const string Calc = "src/Calc/Calc.csproj";
    private const string CalcTests = "tests/Calc.Tests/Calc.Tests.csproj";

    [Theory]
    [InlineData("/w/All.sln", true)]
    [InlineData(@"C:\w\All.SLNX", true)]
    [InlineData("/w/Some.slnf", true)]
    [InlineData("All.sln", true)]
    [InlineData("/w/All.sln.bak", false)]
    [InlineData("/w/Calc.csproj", false)]
    [InlineData("/w/sln", false)]
    [InlineData("", false)]
    public void Knows_a_solution_by_its_name(string path, bool isSolution) => Assert.Equal(isSolution, SolutionFiles.IsSolution(path));

    [Fact]
    public void Reads_the_lines_of_a_solution()
    {
        const string Text =
            """
            Microsoft Visual Studio Solution File, Format Version 12.00
            # Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Old", "old\Old.csproj", "{1}"
            Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Calc", "src\Calc\Calc.csproj", "{195BA372-0D4F-47FF-B623-DC02915BBF73}"
            EndProject
            Project("{2150E333-8FDC-42A3-9474-1A3956D46DE8}") = "tests", "tests", "{11111111-1111-1111-1111-111111111111}"
            	ProjectSection(SolutionItems) = preProject
            		a.csproj = a.csproj
            	EndProjectSection
            EndProject
            Project("{F2A71F9B-5D33-465A-A702-920D77279786}") = "F", "src\F\F.fsproj", "{2}"
            EndProject
              Project("{9A19103F-16F7-4668-BE54-9A1E7A4F7556}")="Calc.Tests" , "tests/Calc.Tests/Calc.Tests.csproj" , "{3}"
            EndProject
            Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Cut", "src\Cut\Cut.csproj
            Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Cut"
            Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}" = "Wrong", "src\Wrong\Wrong.csproj", "{4}"
            Global
            """;

        foreach (var end in new[] { "\n", "\r\n", "\r" })
            Check([Calc, CalcTests], "Calc.sln", Text.ReplaceLineEndings(end));
    }

    [Fact]
    public void Reads_the_elements_of_a_solution()
    {
        const string Text =
            """
            <Solution>
              <Folder Name="/tests/ > old">
                <Project Path="tests/Calc.Tests/Calc.Tests.csproj" />
              </Folder>
              <Project Type="a > b" Path='src\Calc\Calc.csproj'><BuildDependency Project="other/Other.csproj" /></Project>
              <!-- <Project Path="old/Old.csproj" /> -->
              <Project Path="R&amp;D/R&#x26;D.csproj" />
              <Project Path="web/web.esproj" />
              <Project />
            </Solution>
            """;

        Check([CalcTests, Calc, "R&D/R&D.csproj"], "Calc.slnx", Text);
        // What is written that way is read that way, whatever its name says.
        Check([CalcTests, Calc, "R&D/R&D.csproj"], "Calc.sln", " \n" + Text);
    }

    [Fact]
    public void Reads_a_filter_whose_projects_are_relative_to_its_solution()
    {
        const string Text =
            """
            // Written by hand.
            {
              "solution": {
                "path": "..\\..\\All.sln", /* two up */
                "projects": [
                  "src\\Calc\\Calc.csproj",
                  "src/F/F.fsproj",
                  1, null, ["x.csproj"],
                  "tests\\Calc.Tests\\Calc.Tests.csproj",
                ],
              }
            }
            """;

        Check([Calc, CalcTests], "filters/ci/Tests.slnf", Text);
        Check([Calc], "Tests.slnf", """{ "solution": { "path": "All.slnx", "projects": ["src/Calc/Calc.csproj"] } }""");
    }

    [Theory]
    [InlineData("Tests.slnf", "")]
    [InlineData("Tests.slnf", "{")]
    [InlineData("Tests.slnf", "[]")]
    [InlineData("Tests.slnf", "null")]
    [InlineData("Tests.slnf", "{}")]
    [InlineData("Tests.slnf", """{ "solution": "All.sln" }""")]
    [InlineData("Tests.slnf", """{ "solution": { "projects": ["A.csproj"] } }""")]
    [InlineData("Tests.slnf", """{ "solution": { "path": 1, "projects": ["A.csproj"] } }""")]
    [InlineData("Tests.slnf", """{ "solution": { "path": "All.sln" } }""")]
    [InlineData("Tests.slnf", """{ "solution": { "path": "All.sln", "projects": "A.csproj" } }""")]
    [InlineData("Tests.slnf", """Project("{1}") = "A", "A.csproj", "{2}" """)]
    [InlineData("All.sln", "")]
    [InlineData("All.sln", """{ "solution": { "path": "All.sln", "projects": ["A.csproj"] } }""")]
    [InlineData("All.slnx", """Project("{1}") = "A", "A.csproj", "{2}" """)]
    public void Text_that_is_not_what_its_name_says_lists_nothing(string path, string text) => Check([], path, text);

    [Fact]
    public void Paths_from_a_root_and_out_of_the_folder()
    {
        string Line(string path) => $"Project(\"{{1}}\") = \"A\", \"{path}\", \"{{2}}\"\n";
        var text = Line(@"D:\x\A.csproj") + Line(@"..\B\B.CSPROJ") + Line(@".\C\..\C.csproj");

        Assert.Equal([@"D:\x\A.csproj", @"C:\B\B.CSPROJ", @"C:\w\C.csproj"], SolutionFiles.ProjectsIn(text, @"C:\w\All.sln", PathRules.Windows));
        Assert.Equal(["/B/B.CSPROJ", "/w/C.csproj"], SolutionFiles.ProjectsIn(text, "/w/All.sln", PathRules.Posix).Skip(1));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n ")]
    [InlineData("\"")]
    [InlineData("Project(\"")]
    [InlineData("Project(\"\n")]
    [InlineData("Project(\"\") = \"\", \"\"\n")]
    [InlineData("<Project ")]
    [InlineData("<Project Path=\"")]
    [InlineData("<Project Path=\"a.csproj\"/>")]
    [InlineData("<!--")]
    [InlineData("[")]
    [InlineData("{\"solution\":")]
    [InlineData("{\"solution\":{\"path\":\"a\",\"projects\":[")]
    [InlineData("/*")]
    public void Text_made_to_hurt_takes_no_longer_than_its_length_does(string part)
    {
        foreach (var path in new[] { "/w/a.sln", "/w/a.slnx", "/w/a.slnf" })
            SmallStack.Run(() => SolutionFiles.ProjectsIn(SmallStack.Repeat(part), path, PathRules.Windows).Count);
    }

    private static void Check(string[] expected, string path, string text)
    {
        foreach (var rules in new[] { PathRules.Posix, PathRules.Windows })
        {
            var root = new MemoryReader(rules);
            Assert.Equal(expected.Select(root.At), SolutionFiles.ProjectsIn(text, root.At(path), rules));
        }
    }
}
