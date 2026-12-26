using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using CoverageTools.VisualStudio.Editor;
using CoverageTools.VisualStudio.Logic.Editor;

namespace CoverageTools.VisualStudio.Tests.Editor;

public class MarkTipTests
{
    [WpfFact]
    public async Task Opens_when_the_mouse_rests_and_goes_along_with_it()
    {
        var margin = new Border { Width = 8, Height = 100 };
        var window = new Window { Content = margin, Width = 200, Height = 200, ShowActivated = false, ShowInTaskbar = false };
        window.Show();
        try
        {
            var failures = new List<string>();
            var tip = new MarkTip(margin, new Failures(failures.Add));

            tip.MoveTo("Covered, 1 hit", new Rect(0, 0, 8, 10));
            Assert.False(tip.IsOpen);
            var waited = Stopwatch.StartNew();
            while (!tip.IsOpen && failures.Count == 0 && waited.Elapsed < TimeSpan.FromSeconds(20))
            {
                await Task.Delay(20);
                // The mouse stirs on the row, and the editor lays its lines out again where they were.
                tip.MoveTo("Covered, 1 hit", new Rect(0, 0, 8, 10));
            }
            Assert.Empty(failures);
            Assert.True(tip.IsOpen, "It did not open.");

            tip.MoveTo("Not covered", new Rect(0, 10, 8, 10));
            Assert.Equal((true, "Not covered"), (tip.IsOpen, tip.Text));

            tip.MoveTo(null, new Rect(0, 20, 8, 10));
            Assert.Equal((false, null), (tip.IsOpen, tip.Text));
        }
        finally
        {
            window.Close();
        }
    }
}
