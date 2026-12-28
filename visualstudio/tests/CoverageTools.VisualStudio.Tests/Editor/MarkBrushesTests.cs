using System.Windows;
using System.Windows.Media;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Editor;
using CoverageTools.VisualStudio.Logic.Editor;
using Microsoft.VisualStudio.Text.Classification;
using Moq;

namespace CoverageTools.VisualStudio.Tests.Editor;

public class MarkBrushesTests
{
    [WpfFact]
    public void Tells_of_another_colour_only_when_it_is_one_of_the_marks()
    {
        var formats = new FakeFormats();
        using var brushes = new MarkBrushes(formats, 0.5, new Failures(Assert.Fail));
        var told = 0;
        brushes.Changed += (_, _) => told++;

        formats.Choose("Plain Text", Colors.Blue);
        formats.Choose(CoverageFormats.Covered, CoverageFormats.DefaultOf(LineState.Covered));
        Assert.Equal(0, told);

        formats.Choose(CoverageFormats.Covered, Colors.Blue);
        Assert.Equal(1, told);
        var brush = Assert.IsType<SolidColorBrush>(brushes[LineState.Covered]);
        Assert.Equal((Colors.Blue, 0.5, true), (brush.Color, brush.Opacity, brush.IsFrozen));
    }

    /// <summary>What an editor has for a colour may be the colour, a brush, both or nothing.</summary>
    [WpfFact]
    public void Takes_the_colour_from_what_there_is()
    {
        var formats = new Mock<IEditorFormatMap>();
        formats.Setup(map => map.GetProperties(CoverageFormats.Covered)).Returns(new ResourceDictionary());
        formats.Setup(map => map.GetProperties(CoverageFormats.PartiallyCovered))
            .Returns(new ResourceDictionary { [EditorFormatDefinition.BackgroundColorId] = Colors.Blue });
        formats.Setup(map => map.GetProperties(CoverageFormats.NotCovered))
            .Returns(new ResourceDictionary { [EditorFormatDefinition.BackgroundBrushId] = Brushes.Black });

        using var brushes = new MarkBrushes(formats.Object, 1, new Failures(Assert.Fail));

        Assert.Equal(
            [CoverageFormats.DefaultOf(LineState.Covered), Colors.Blue, Colors.Black],
            new[] { LineState.Covered, LineState.PartiallyCovered, LineState.NotCovered }.Select(state => ((SolidColorBrush)brushes[state]).Color));
    }
}
