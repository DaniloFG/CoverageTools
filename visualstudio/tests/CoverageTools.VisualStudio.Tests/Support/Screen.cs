using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CoverageTools.VisualStudio.Tests.Support;

/// <summary>The screen that something without a window of its own is on.</summary>
/// <remarks>
/// WPF keeps the scales of all the screens of the process in one list, and an element only its place in it. The first window of the process puts the scale of
/// the system before the others, and every element that had a scale gets that of its neighbour. Here that window comes before anything has a scale.
/// </remarks>
internal static class Screen
{
    static Screen() => new HwndSource(new HwndSourceParameters("The first window") { WindowStyle = 0 }).Dispose();

    /// <param name="root">Something that is in nothing else.</param>
    /// <param name="pixels">How many there are in a unit.</param>
    public static void SetPixels(Visual root, double pixels) => VisualTreeHelper.SetRootDpi(root, new DpiScale(pixels, pixels));
}
