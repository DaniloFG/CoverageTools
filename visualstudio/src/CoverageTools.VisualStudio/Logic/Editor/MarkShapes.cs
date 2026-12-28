using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Editor;

/// <summary>A filled rectangle.</summary>
internal readonly record struct Box(double Left, double Top, double Right, double Bottom);

/// <summary>
/// The shape of a stripe says the same as its colour, for those who do not tell green from red: a full bar is covered, half a bar covered in part, and an
/// empty one not covered.
/// </summary>
internal static class MarkShapes
{
    /// <summary>How wide the margin is when the text has its usual size.</summary>
    public const double MarginWidth = 8;

    private const double Left = 1;
    private const double Width = 6;
    private const double Border = 2;

    /// <summary>What to fill, in units of the margin.</summary>
    /// <param name="scale">How large a unit of the text is in the margin: the zoom.</param>
    /// <param name="pixels">How many pixels a unit of the margin has. Every edge is between two of them, so that none is blurred.</param>
    public static IReadOnlyList<Box> Of(Stripe stripe, double scale, double pixels)
    {
        var (left, top) = (Pixel(Left), Pixel(stripe.Top));
        var width = Math.Max(1, Pixel(Width));
        // One less than there is room for, so that a stripe is seen to end where another one follows.
        var height = Math.Max(1, Pixel(stripe.Bottom) - top - 1);
        var border = Math.Min(Pixel(Border), (Math.Min(width, height) - 1) / 2);

        return stripe.State switch
        {
            LineState.PartiallyCovered => [Fill(0, 0, Math.Max(1, width / 2), height)],
            LineState.NotCovered when border > 0 =>
            [
                Fill(0, 0, border, height),
                Fill(width - border, 0, width, height),
                Fill(border, 0, width - border, border),
                Fill(border, height - border, width - border, height),
            ],
            _ => [Fill(0, 0, width, height)],
        };

        int Pixel(double units) => (int)Math.Floor((units * scale * pixels) + 0.5);

        Box Fill(int fromLeft, int fromTop, int toLeft, int toTop) =>
            new((left + fromLeft) / pixels, (top + fromTop) / pixels, (left + toLeft) / pixels, (top + toTop) / pixels);
    }
}
