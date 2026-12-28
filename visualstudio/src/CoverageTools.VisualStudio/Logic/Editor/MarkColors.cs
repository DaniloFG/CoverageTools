using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Editor;

internal readonly record struct Rgb(byte Red, byte Green, byte Blue);

/// <summary>
/// The colours of the marks until the user chooses others in Fonts and Colors. There is one set for every theme, so each stands out against light and dark.
/// </summary>
internal static class MarkColors
{
    /// <summary>How much of its colour the background of a line has. The text on it is to be read as before.</summary>
    public const double BackgroundOpacity = 0.15;

    public static Rgb Of(LineState state) => state switch
    {
        LineState.Covered => new Rgb(0x3B, 0x9A, 0x3B),
        LineState.PartiallyCovered => new Rgb(0xC2, 0x7D, 0x00),
        _ => new Rgb(0xDC, 0x3C, 0x41),
    };
}
