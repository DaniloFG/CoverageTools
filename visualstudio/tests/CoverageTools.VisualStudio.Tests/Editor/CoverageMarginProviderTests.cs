using CoverageTools.VisualStudio.Editor;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Moq;

namespace CoverageTools.VisualStudio.Tests.Editor;

public class CoverageMarginProviderTests
{
    [WpfFact]
    public void An_editor_of_a_file_has_the_margin()
    {
        var scene = new EditorScene("a");

        var margin = Create(scene, scene.View, scene.FormatMaps);

        scene.AssertNothingFailed();
        Assert.NotNull(margin);
        Assert.Same(margin, margin.GetTextViewMargin("CoverageTools.Margin"));
        Assert.Null(margin.GetTextViewMargin(PredefinedMarginNames.LineNumber));
    }

    [WpfFact]
    public void What_is_not_a_file_has_none()
    {
        var scene = new EditorScene("a");
        Assert.Null(Create(scene, scene.Open(null), scene.FormatMaps));
        scene.AssertNothingFailed();
    }

    [WpfFact]
    public void What_fails_leaves_the_editor_without_the_margin_and_is_told_in_the_output()
    {
        var scene = new EditorScene("a");
        var formatMaps = new Mock<IEditorFormatMapService>();
        formatMaps.Setup(maps => maps.GetEditorFormatMap(It.IsAny<ITextView>())).Throws(new InvalidOperationException("No colours."));

        Assert.Null(Create(scene, scene.View, formatMaps.Object));

        Assert.StartsWith("Could not add the coverage margin: System.InvalidOperationException: No colours.", Assert.Single(scene.Failures));
    }

    private static IWpfTextViewMargin? Create(EditorScene scene, FakeView view, IEditorFormatMapService formatMaps)
    {
        var host = Mock.Of<IWpfTextViewHost>(host => host.TextView == view.View);
        return new CoverageMarginProvider(scene.Documents, formatMaps).CreateMargin(host, Mock.Of<IWpfTextViewMargin>());
    }
}
