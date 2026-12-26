using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.PlatformUI;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>
/// The element of a row in sight. It shows one row after another as the list scrolls. There is no template between it and its cells, as the list makes
/// one for each row of the window at once.
/// </summary>
internal sealed class CoverageListItem : ListBoxItem
{
    private readonly ColumnsPanel _cells = new() { Margin = new Thickness(0, 2, 0, 2) };
    private readonly NameCell _name = new();
    private readonly PercentBar _bar = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _percent = NumberText();
    private readonly TextBlock _lines = NumberText();
    private readonly TextBlock _branches = NumberText();

    static CoverageListItem() => BackgroundProperty.OverrideMetadata(
        typeof(CoverageListItem), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public CoverageListItem()
    {
        OverridesDefaultStyle = true;
        _cells.Add(_name, Column.Name);
        _cells.Add(_bar, Column.Bar);
        _cells.Add(_percent, Column.Percent);
        _cells.Add(_lines, Column.Lines);
        _cells.Add(_branches, Column.Branches);
        AddVisualChild(_cells);
        _name.Arrow.MouseLeftButtonDown += OnArrowClick;
    }

    /// <summary>A click on the arrow of a folder. It does not select the row.</summary>
    public event EventHandler? ArrowClicked;

    /// <summary>A double click anywhere else.</summary>
    public event EventHandler? Activated;

    public CoverageNode? Node { get; private set; }

    protected override int VisualChildrenCount => 1;

    public static Style NewStyle()
    {
        var style = new Style(typeof(CoverageListItem));
        style.Setters.Add(Theme.Setter(ForegroundProperty, TreeViewColors.BackgroundTextBrushKey));
        style.Setters.Add(Theme.Setter(PercentBar.FillProperty, ProgressBarColors.IndicatorFillBrushKey));
        style.Setters.Add(new Setter(FocusVisualStyleProperty, Theme.FocusVisual(TreeViewColors.FocusVisualBorderBrushKey)));

        var selected = new Trigger { Property = IsSelectedProperty, Value = true };
        selected.Setters.Add(Theme.Setter(BackgroundProperty, TreeViewColors.SelectedItemInactiveBrushKey));
        selected.Setters.Add(Theme.Setter(ForegroundProperty, TreeViewColors.SelectedItemInactiveTextBrushKey));
        selected.Setters.Add(Theme.Setter(PercentBar.FillProperty, TreeViewColors.SelectedItemInactiveTextBrushKey));
        selected.Setters.Add(Theme.Setter(ImageThemingUtilities.ImageBackgroundColorProperty, TreeViewColors.SelectedItemInactiveColorKey));
        style.Triggers.Add(selected);

        var active = new MultiTrigger();
        active.Conditions.Add(new Condition(IsSelectedProperty, true));
        active.Conditions.Add(new Condition(Selector.IsSelectionActiveProperty, true));
        active.Setters.Add(Theme.Setter(BackgroundProperty, TreeViewColors.SelectedItemActiveBrushKey));
        active.Setters.Add(Theme.Setter(ForegroundProperty, TreeViewColors.SelectedItemActiveTextBrushKey));
        active.Setters.Add(Theme.Setter(PercentBar.FillProperty, TreeViewColors.SelectedItemActiveTextBrushKey));
        active.Setters.Add(Theme.Setter(ImageThemingUtilities.ImageBackgroundColorProperty, TreeViewColors.SelectedItemActiveColorKey));
        style.Triggers.Add(active);
        return style;
    }

    public void Show(CoverageRow row)
    {
        var (node, summary) = (row.Node, row.Node.Summary);
        Node = node;
        _name.Depth = row.Depth;
        _name.Arrow.Shape = !node.IsFolder ? GlyphShape.None : row.IsExpanded ? GlyphShape.OpenFolder : GlyphShape.ClosedFolder;
        _name.Icon.Moniker = MonikerOf(RowIcons.Of(row));
        _name.Text.Text = node.Name;
        _bar.Fraction = CoverageTexts.Fraction(summary);
        _percent.Text = CoverageTexts.Percent(summary);
        _lines.Text = CoverageTexts.Lines(summary);
        _branches.Text = CoverageTexts.Branches(summary);
        AutomationProperties.SetName(this, CoverageTexts.Describe(node.Name, summary));
        // Otherwise the whole tooltip would be read after the name of each row.
        AutomationProperties.SetHelpText(this, node.Path);
    }

    protected override Visual GetVisualChild(int index) => _cells;

    /// <summary>The whole row takes the clicks, not only what is drawn in it.</summary>
    protected override void OnRender(DrawingContext drawingContext) =>
        drawingContext.DrawRectangle(Background ?? Brushes.Transparent, null, new Rect(RenderSize));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2) Activated?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnToolTipOpening(ToolTipEventArgs e)
    {
        base.OnToolTipOpening(e);
        if (ToolTip is ToolTip toolTip && Node is { } node) toolTip.Content = CoverageTexts.Tooltip(node);
    }

    private static TextBlock NumberText() => new() { TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

    private static ImageMoniker MonikerOf(RowIcon icon) => icon switch
    {
        RowIcon.ClosedFolder => KnownMonikers.FolderClosed,
        RowIcon.OpenFolder => KnownMonikers.FolderOpened,
        RowIcon.CSharp => KnownMonikers.CSFileNode,
        RowIcon.VisualBasic => KnownMonikers.VBFileNode,
        RowIcon.FSharp => KnownMonikers.FSFileNode,
        RowIcon.Razor => KnownMonikers.CSRazorFile,
        RowIcon.TypeScript => KnownMonikers.TSFileNode,
        RowIcon.JavaScript => KnownMonikers.JSScript,
        RowIcon.Python => KnownMonikers.PYFileNode,
        _ => KnownMonikers.Document,
    };

    private void OnArrowClick(object sender, MouseButtonEventArgs e)
    {
        if (Node is not { IsFolder: true }) return;
        e.Handled = true;
        ArrowClicked?.Invoke(this, EventArgs.Empty);
    }
}
