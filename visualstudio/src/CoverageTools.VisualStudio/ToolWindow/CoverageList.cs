using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>
/// The folders and files. Only the rows in sight have elements, which show other rows as the list scrolls. It does all that the keys of a tree do, by
/// itself: those of a list start from the row with the focus, which goes away with its element each time the rows change.
/// </summary>
internal sealed class CoverageList : ListBox
{
    private readonly CoverageViewModel _viewModel;
    private readonly PathRules _rules;
    private readonly CoverageItems _items;
    private readonly TypeAhead _typeAhead;
    private readonly ToolTip _toolTip;

    private IReadOnlyList<CoverageRow> _rows = [];
    private bool _isShowingRows;

    public CoverageList(CoverageViewModel viewModel, PathRules rules, IClock clock)
    {
        _viewModel = viewModel;
        _rules = rules;
        _items = new CoverageItems(rules);
        _typeAhead = new TypeAhead(clock);
        _toolTip = new ToolTip()
            .Themed(BackgroundProperty, EnvironmentColors.ToolTipBrushKey)
            .Themed(ForegroundProperty, EnvironmentColors.ToolTipTextBrushKey)
            .Themed(BorderBrushProperty, EnvironmentColors.ToolTipBorderBrushKey)
            .Themed(FontFamilyProperty, VsFonts.EnvironmentFontFamilyKey)
            .Themed(FontSizeProperty, VsFonts.EnvironmentFontSizeKey);
        AutomationProperties.SetAutomationId(this, AutomationIds.Rows);
        AutomationProperties.SetName(this, CoverageTexts.ListName);

        OverridesDefaultStyle = true;
        ItemContainerStyle = CoverageListItem.NewStyle();
        IsTextSearchEnabled = false;
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Item);
        VirtualizingPanel.SetCacheLength(this, new VirtualizationCacheLength(0));
        this.Themed(ImageThemingUtilities.ImageBackgroundColorProperty, TreeViewColors.BackgroundColorKey);

        // Tab stops at the list, which passes the focus on to a row. The rows are no stops, and while one of them has the focus neither is the list:
        // otherwise Shift+Tab would go from the row to the list, and so back to the row.
        IsTabStop = true;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);

        const string viewer = "Viewer";
        var factory = new FrameworkElementFactory(typeof(ScrollViewer), viewer);
        factory.SetValue(BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        factory.SetValue(FocusableProperty, false);
        factory.SetValue(ScrollViewer.CanContentScrollProperty, true);
        factory.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        factory.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        factory.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
        Template = new ControlTemplate(typeof(CoverageList)) { VisualTree = factory };
        ApplyTemplate();
        Viewer = (ScrollViewer)GetTemplateChild(viewer);
        Viewer.ScrollChanged += OnScrollChanged;
    }

    /// <summary>What scrolls the rows, by whole rows.</summary>
    public ScrollViewer Viewer { get; }

    /// <summary>The first row in sight.</summary>
    private int Top => (int)Viewer.VerticalOffset;

    private int RowsInSight => (int)Viewer.ViewportHeight;

    /// <summary>The row the keys start from: the one with the focus, which is the selected one but after Ctrl and an arrow. -1 for none.</summary>
    private int Current => Keyboard.FocusedElement is CoverageListItem item && ItemContainerGenerator.IndexFromContainer(item) is >= 0 and var row
        ? row
        : SelectedIndex;

    /// <summary>Shows the rows of the view model, with the user at the same place in them as before.</summary>
    public void ShowRows()
    {
        if (ReferenceEquals(_rows, _viewModel.Rows)) return;
        var position = ListPosition.After(_rows, new ListPosition(SelectedIndex, Top), RowsInSight, _viewModel.Rows, _rules);
        var hadFocus = IsKeyboardFocusWithin;
        _isShowingRows = true;
        try
        {
            _rows = _viewModel.Rows;
            ItemsSource = _items.Of(_rows);
            SelectedIndex = position.Selected;
            Viewer.ScrollToVerticalOffset(position.Top);
            // The list scrolls when it is laid out. Rows that come before that would be put where these were not yet.
            UpdateLayout();
            if (!hadFocus || _rows.Count == 0) return;
            // The row with the focus went away with its element. The list keeps it when the row is out of sight, as that must not scroll there.
            if (ItemContainerGenerator.ContainerFromIndex(SelectedIndex) is CoverageListItem item) item.Focus();
            else Focus();
        }
        finally
        {
            _isShowingRows = false;
        }
    }

    /// <summary>Opens or closes a folder, and says so to a screen reader.</summary>
    public void Toggle(CoverageNode folder) => _viewModel.Try(() =>
    {
        _viewModel.Toggle(folder);
        if (UIElementAutomationPeer.FromElement(this) is not CoverageListPeer peer) return;
        foreach (CoverageItem item in Items)
            if (ReferenceEquals(item.Row.Node, folder)) peer.TellToggled(item);
    });

    protected override bool IsItemItsOwnContainerOverride(object item) => item is CoverageListItem;

    protected override DependencyObject GetContainerForItemOverride()
    {
        var item = new CoverageListItem { ToolTip = _toolTip };
        item.ArrowClicked += OnArrowClicked;
        item.Activated += OnActivated;
        return item;
    }

    /// <summary>Also called for a row that is out of sight, by a screen reader that asks for its name.</summary>
    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        if (element is CoverageListItem container && item is CoverageItem shown) container.Show(shown.Row);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new CoverageListPeer(this);

    protected override void OnIsKeyboardFocusWithinChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusWithinChanged(e);
        IsTabStop = !IsKeyboardFocusWithin;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (ReferenceEquals(e.NewFocus, this) && !_isShowingRows) _viewModel.Try(() => Go(SelectedIndex >= 0 ? SelectedIndex : Top));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyboardDevice.Modifiers == ModifierKeys.None)
        {
            // It may be part of the name that is being typed.
            if (e.Key == Key.Space && Current == SelectedIndex) return;
            _viewModel.Try(() => e.Handled = Do(e.Key));
        }
        if (!e.Handled) base.OnKeyDown(e);
    }

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled) return;
        _viewModel.Try(() =>
        {
            if (_typeAhead.Find(e.Text, _rows.Count, row => _rows[row].Node.Name, Current) is not { } found) return;
            Go(found);
            e.Handled = true;
        });
    }

    /// <summary>
    /// WPF decides whether there is a scroll bar before the rows above come down to fill a list that was at its end, and not again when that leaves nothing to
    /// scroll.
    /// </summary>
    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (Viewer.ScrollableHeight == 0 && Viewer.ComputedVerticalScrollBarVisibility == Visibility.Visible) Viewer.InvalidateMeasure();
    }

    private void OnArrowClicked(object? sender, EventArgs e)
    {
        if (sender is CoverageListItem { Node: { } node }) Toggle(node);
    }

    private void OnActivated(object? sender, EventArgs e)
    {
        if (sender is CoverageListItem { Node: { } node }) Activate(node);
    }

    private void Activate(CoverageNode node)
    {
        if (node.IsFolder) Toggle(node);
        else _ = _viewModel.ActivateAsync(node);
    }

    /// <summary>Does what a key asks for; false when that is nothing.</summary>
    private bool Do(Key key)
    {
        if (_rows.Count == 0) return false;
        switch (key)
        {
            case Key.Up:
                return Move(RowMove.Up);
            case Key.Down:
                return Move(RowMove.Down);
            case Key.PageUp:
                return Move(RowMove.PageUp);
            case Key.PageDown:
                return Move(RowMove.PageDown);
            case Key.Home:
                return Move(RowMove.First);
            case Key.End:
                return Move(RowMove.Last);
            case Key.Right:
                return Take(RowNavigation.Right(_rows, Current));
            case Key.Left:
                return Take(RowNavigation.Left(_rows, Current));
            case Key.Enter when Current >= 0:
                Activate(_rows[Current].Node);
                return true;
            default:
                return false;
        }

        bool Move(RowMove move)
        {
            Go(RowNavigation.To(move, Current, _rows.Count, Top, RowsInSight));
            return true;
        }

        bool Take(RowStep step)
        {
            if (step.Row < 0) return Move(RowMove.Down);
            Go(step.Row);
            if (step.IsToggled) Toggle(_rows[step.Row].Node);
            return true;
        }
    }

    /// <summary>Selects a row, brings it into sight and gives it the focus.</summary>
    private void Go(int row)
    {
        if (row < 0 || row >= Items.Count) return;
        SelectedIndex = row;
        // Without elements, the list would scroll only later on; and a row that was out of sight has an element once the list is laid out again.
        if (ItemContainerGenerator.Status != GeneratorStatus.ContainersGenerated) UpdateLayout();
        ScrollIntoView(Items[row]);
        UpdateLayout();
        (ItemContainerGenerator.ContainerFromIndex(row) as CoverageListItem)?.Focus();
    }
}
