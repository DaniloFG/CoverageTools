using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using CoverageTools.VisualStudio.Logic.Editor;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>
/// The tooltip of the margin, which is about the row that the mouse is on. The tooltips that WPF opens by itself are about a whole element: they keep
/// their text and their place until the mouse leaves it.
/// </summary>
/// <remarks>On the UI thread. Its timer only runs while the mouse rests.</remarks>
internal sealed class MarkTip
{
    private readonly FrameworkElement _margin;
    private readonly Failures _failures;
    private readonly DispatcherTimer _rest;
    private ToolTip? _tip;
    private Rect _row;

    public MarkTip(FrameworkElement margin, Failures failures)
    {
        _margin = margin;
        _failures = failures;
        _rest = new DispatcherTimer(DispatcherPriority.Normal, margin.Dispatcher) { Interval = SystemParameters.MouseHoverTime };
        _rest.Tick += OnRested;
    }

    /// <summary>What it says, or is about to say when the mouse rests; null when there is nothing to say.</summary>
    public string? Text { get; private set; }

    public bool IsOpen => _tip is { IsOpen: true };

    /// <summary>The mouse is on a row. A tip that is open goes there at once; one that is not opens when the mouse has rested on the row.</summary>
    /// <param name="text">Null when there is nothing to say of the row.</param>
    /// <param name="row">Where the row is in the margin.</param>
    public void MoveTo(string? text, Rect row)
    {
        if (text is null)
        {
            Close();
            return;
        }
        if (text == Text && row == _row) return;
        (Text, _row) = (text, row);
        if (IsOpen)
        {
            Open();
            return;
        }
        _rest.Stop();
        _rest.Start();
    }

    public void Close()
    {
        _rest.Stop();
        Text = null;
        if (_tip is not null) _tip.IsOpen = false;
    }

    /// <summary>Under the row and right of the margin, where the pointer does not cover it.</summary>
    private void Open()
    {
        _tip ??= Create();
        _tip.Content = Text;
        _tip.PlacementRectangle = new Rect(_row.Right, _row.Top, 1, _row.Height);
        _tip.IsOpen = true;
    }

    private ToolTip Create()
    {
        var tip = new ToolTip { PlacementTarget = _margin, Placement = PlacementMode.Bottom };
        tip.SetResourceReference(Control.BackgroundProperty, EnvironmentColors.ToolTipBrushKey);
        tip.SetResourceReference(Control.ForegroundProperty, EnvironmentColors.ToolTipTextBrushKey);
        tip.SetResourceReference(Control.BorderBrushProperty, EnvironmentColors.ToolTipBorderBrushKey);
        tip.SetResourceReference(Control.FontFamilyProperty, VsFonts.EnvironmentFontFamilyKey);
        tip.SetResourceReference(Control.FontSizeProperty, VsFonts.EnvironmentFontSizeKey);
        return tip;
    }

    private void OnRested(object sender, EventArgs e)
    {
        _rest.Stop();
        try
        {
            Open();
        }
        catch (Exception error)
        {
            _failures.Report("Could not open the tooltip of the coverage margin", error);
        }
    }
}
