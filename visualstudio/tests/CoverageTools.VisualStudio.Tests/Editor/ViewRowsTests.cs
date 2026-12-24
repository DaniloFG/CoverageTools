using CoverageTools.Core;
using CoverageTools.VisualStudio.Editor;

namespace CoverageTools.VisualStudio.Tests.Editor;

public class ViewRowsTests
{
    /// <summary>As in a page that mixes two languages: around the text of the file there is some that Visual Studio makes.</summary>
    [WpfFact]
    public async Task Rows_that_are_not_of_the_file_have_no_mark()
    {
        var scene = new EditorScene("a\nb\nc");
        await scene.ListenAsync(scene.View);
        await scene.CoverAsync("1+ 3-");
        var view = scene.Open(scene.Document, new FakeDocument("", "<p>\na\nb\nc\n</p>"));
        view.Show("1 2 3 4 5", top: 7);

        var rows = ViewRows.Of(view.View, scene.Documents.In(view.View)!, view.View.TextViewLines);

        Assert.Equal([null, LineState.Covered, null, LineState.NotCovered, null], Enumerable.Range(0, 5).Select(rows.StateOf));
        Assert.Equal([(10, 20), (30, 40)], rows.Stripes.Select(stripe => (stripe.Top, stripe.Bottom)));
        scene.AssertNothingFailed();
    }

    [WpfFact]
    public async Task Without_a_line_of_the_file_in_sight_there_is_nothing_to_look_for()
    {
        var scene = new EditorScene("a");
        await scene.ListenAsync(scene.View);
        await scene.CoverAsync("1+");
        var view = scene.Open(scene.Document, new FakeDocument("", "<p>\n\na"));
        view.Show("1 2");

        Assert.Empty(ViewRows.Of(view.View, scene.Documents.In(view.View)!, view.View.TextViewLines).Stripes);
        Assert.Empty(ViewRows.Of(view.View, scene.Documents.In(view.View)!, []).Stripes);
    }
}
