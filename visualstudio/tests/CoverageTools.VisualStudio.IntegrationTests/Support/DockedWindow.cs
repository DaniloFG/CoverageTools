using System.Diagnostics;
using System.Drawing;
using System.Threading;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>A window that is docked beside the editor. Visual Studio takes no size for it: the edge that it shares with the editor is dragged.</summary>
internal static class DockedWindow
{
    /// <summary>Makes a window as tall as asked. It is below the editor.</summary>
    /// <param name="frame">The whole of the window, with its title.</param>
    /// <param name="height">What has to be so tall: a part of the window, as a rule.</param>
    /// <param name="wanted">In pixels.</param>
    public static void SetHeight(Rectangle frame, Func<int> height, int wanted) =>
        Drag(distance => new Point(frame.Left + (frame.Width / 3), frame.Top - distance), missing => new Size(0, -missing), height, wanted);

    /// <summary>Makes a window as wide as asked. It is at the right of the editor.</summary>
    /// <param name="frame">The whole of the window.</param>
    /// <param name="width">What has to be so wide.</param>
    /// <param name="wanted">In pixels.</param>
    public static void SetWidth(Rectangle frame, Func<int> width, int wanted) =>
        Drag(distance => new Point(frame.Left - distance, frame.Top + (frame.Height / 3)), missing => new Size(-missing, 0), width, wanted);

    // The edge is a few pixels wide, and how far it is from the frame depends on the version.
    private static void Drag(Func<int, Point> findEdge, Func<int, Size> findWay, Func<int> read, int wanted)
    {
        for (var distance = 1; !IsDone(); distance += 2)
        {
            var edge = findEdge(distance);
            if (distance > 11)
            {
                throw new InvalidOperationException($"No edge as far as {edge} takes the window from {read()} px to {wanted}.");
            }

            Input.Drag(edge, edge + findWay(wanted - read()));
            var clock = Stopwatch.StartNew();
            while (!IsDone() && clock.Elapsed < TimeSpan.FromSeconds(2))
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(100));
            }

            HarnessLog.Write($"dragged the edge at {edge}, and the window has {read()} px");
        }

        bool IsDone() => Math.Abs(read() - wanted) <= 5;
    }
}
