namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>How much of a bar is filled.</summary>
internal static class BarFill
{
    /// <summary>In proportion, but for the ends: only nothing looks empty, and only everything looks full.</summary>
    /// <param name="width">That of the whole bar.</param>
    /// <param name="fraction">From 0 to 1.</param>
    /// <returns>From 0 to <paramref name="width"/>, whatever it is given.</returns>
    public static double WidthOf(double width, double fraction)
    {
        if (!(width > 0) || !(fraction > 0)) return 0;
        return fraction >= 1 ? width : Math.Max(Math.Min(Math.Max(width * fraction, 1), width - 1), 0);
    }
}
