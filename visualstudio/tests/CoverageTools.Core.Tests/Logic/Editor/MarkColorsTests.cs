using CoverageTools.VisualStudio.Logic.Editor;

namespace CoverageTools.Core.Tests.Logic.Editor;

public class MarkColorsTests
{
    private static readonly LineState[] States = [LineState.Covered, LineState.PartiallyCovered, LineState.NotCovered];

    /// <summary>The editor and the strip beside it in the light, blue, dark and high contrast themes, and the usual colours of text on them.</summary>
    public static TheoryData<string, string[]> Themes => new()
    {
        { "#FFFFFF", ["#000000", "#0000FF", "#008000", "#A31515"] },
        { "#F5F5F5", [] },
        { "#1E1E1E", ["#DCDCDC", "#569CD6", "#57A64A", "#D69D85"] },
        { "#2D2D30", [] },
        { "#000000", ["#FFFFFF", "#3FF23F"] },
    };

    [Theory]
    [MemberData(nameof(Themes))]
    public void A_mark_stands_out_against_the_editor(string editor, string[] texts)
    {
        _ = texts;
        // 3:1 is what WCAG 2.1 asks of what is not text.
        Assert.All(States, state => Assert.InRange(Contrast(MarkColors.Of(state), Parse(editor)), 3, 21));
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Text_is_still_read_on_the_background_of_a_marked_line(string editor, string[] texts)
    {
        foreach (var text in texts)
        {
            var before = Contrast(Parse(text), Parse(editor));
            Assert.All(States, state =>
            {
                var background = Mixed(MarkColors.Of(state), Parse(editor), MarkColors.BackgroundOpacity);
                Assert.NotEqual(Parse(editor), background);
                Assert.InRange(Contrast(Parse(text), background), Math.Min(4, before), 21);
            });
        }
    }

    [Fact]
    public void The_three_are_different() => Assert.Equal(3, States.Select(MarkColors.Of).Distinct().Count());

    private static Rgb Parse(string color)
    {
        var bytes = Convert.FromHexString(color[1..]);
        return new Rgb(bytes[0], bytes[1], bytes[2]);
    }

    private static Rgb Mixed(Rgb over, Rgb under, double opacity)
    {
        byte Mix(byte top, byte bottom) => (byte)Math.Round((top * opacity) + (bottom * (1 - opacity)));
        return new Rgb(Mix(over.Red, under.Red), Mix(over.Green, under.Green), Mix(over.Blue, under.Blue));
    }

    private static double Contrast(Rgb one, Rgb other)
    {
        var (light, dark) = (Math.Max(Luminance(one), Luminance(other)), Math.Min(Luminance(one), Luminance(other)));
        return (light + 0.05) / (dark + 0.05);
    }

    private static double Luminance(Rgb color)
    {
        static double Linear(byte part)
        {
            var value = part / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
        return (0.2126 * Linear(color.Red)) + (0.7152 * Linear(color.Green)) + (0.0722 * Linear(color.Blue));
    }
}
