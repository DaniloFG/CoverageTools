using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class RowIconsTests
{
    [Theory]
    [InlineData("/w/src/Calculator.cs", nameof(RowIcon.CSharp))]
    [InlineData("/w/src/CALCULATOR.CS", nameof(RowIcon.CSharp))]
    [InlineData("/w/src/Calculator.vb", nameof(RowIcon.VisualBasic))]
    [InlineData("/w/src/Calculator.fs", nameof(RowIcon.FSharp))]
    [InlineData("/w/src/Index.razor", nameof(RowIcon.Razor))]
    [InlineData("/w/src/Index.cshtml", nameof(RowIcon.Razor))]
    [InlineData("/w/src/math.ts", nameof(RowIcon.TypeScript))]
    [InlineData("/w/src/button.tsx", nameof(RowIcon.TypeScript))]
    [InlineData("/w/src/math.mts", nameof(RowIcon.TypeScript))]
    [InlineData("/w/src/math.cts", nameof(RowIcon.TypeScript))]
    [InlineData("/w/src/math.js", nameof(RowIcon.JavaScript))]
    [InlineData("/w/src/math.mjs", nameof(RowIcon.JavaScript))]
    [InlineData("/w/src/math.cjs", nameof(RowIcon.JavaScript))]
    [InlineData("/w/src/button.jsx", nameof(RowIcon.JavaScript))]
    [InlineData("/w/src/app.py", nameof(RowIcon.Python))]
    [InlineData("/w/src/app.vue", nameof(RowIcon.Document))]
    [InlineData("/w/src/Makefile", nameof(RowIcon.Document))]
    [InlineData("/w/src.cs/Makefile", nameof(RowIcon.Document))]
    [InlineData("/w/bin/py", nameof(RowIcon.Document))]
    [InlineData("C:\\w\\src.v1\\cs", nameof(RowIcon.Document))]
    [InlineData("/w/src/what?.<cs>", nameof(RowIcon.Document))]
    public void A_file_has_the_icon_of_its_language(string path, string expected)
    {
        Assert.Equal(expected, RowIcons.Of(Row(Sample.FileNode(path))).ToString());
    }

    [Fact]
    public void A_folder_shows_whether_it_is_open()
    {
        var folder = Sample.Folder("/w/src.cs", Sample.FileNode("/w/src.cs/a.cs"));

        Assert.Equal(RowIcon.OpenFolder, RowIcons.Of(new CoverageRow(folder, 0, IsExpanded: true)));
        Assert.Equal(RowIcon.ClosedFolder, RowIcons.Of(new CoverageRow(folder, 0, IsExpanded: false)));
    }

    private static CoverageRow Row(CoverageNode node) => new(node, 0, IsExpanded: false);
}
