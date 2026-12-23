using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace CoverageTools.Probe;

[Export(typeof(IWpfTextViewMarginProvider))]
[Name(ProbeMargin.MarginName)]
[MarginContainer(PredefinedMarginNames.LeftSelection)]
[Order(Before = PredefinedMarginNames.Spacer)]
[ContentType("text")]
[TextViewRole(PredefinedTextViewRoles.PrimaryDocument)]
internal sealed class ProbeMarginProvider : IWpfTextViewMarginProvider
{
    public IWpfTextViewMargin CreateMargin(IWpfTextViewHost wpfTextViewHost, IWpfTextViewMargin marginContainer) =>
        new ProbeMargin(wpfTextViewHost.TextView);
}

/// <summary>Asks for what nobody offers, to find out where Visual Studio says so.</summary>
[Export(typeof(BrokenPart))]
internal sealed class BrokenPart
{
    [ImportingConstructor]
    public BrokenPart([Import("CoverageTools.Probe.Missing")] object missing) => Missing = missing;

    public object Missing { get; }
}

/// <summary>A coloured strip beside the lines: green on the odd ones, red on the even ones.</summary>
internal sealed class ProbeMargin : FrameworkElement, IWpfTextViewMargin
{
    public const string MarginName = "CoverageToolsProbe";

    private readonly IWpfTextView view;

    public ProbeMargin(IWpfTextView view)
    {
        this.view = view;
        Width = 8;
        ClipToBounds = true;
        AutomationProperties.SetAutomationId(this, ProbeIds.MarginElement);
        view.LayoutChanged += OnLayoutChanged;
    }

    public FrameworkElement VisualElement => this;

    public double MarginSize => ActualWidth;

    public bool Enabled => true;

    public ITextViewMargin? GetTextViewMargin(string marginName) => marginName == MarginName ? this : null;

    public void Dispose() => view.LayoutChanged -= OnLayoutChanged;

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (view.IsClosed || view.InLayout || view.TextViewLines is not { } lines)
        {
            return;
        }

        foreach (var line in lines)
        {
            var number = line.Start.GetContainingLine().LineNumber + 1;
            var brush = number % 2 == 1 ? Brushes.LimeGreen : Brushes.Crimson;
            drawingContext.DrawRectangle(brush, null, new Rect(1, line.TextTop - view.ViewportTop, 6, line.TextHeight));
        }
    }

    // A plain FrameworkElement has no automation peer: without this one the margin does not exist for UI Automation.
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    private void OnLayoutChanged(object sender, TextViewLayoutChangedEventArgs e)
    {
        AutomationProperties.SetName(this, $"Marks on {view.TextSnapshot.LineCount} lines");
        InvalidateVisual();
    }
}
