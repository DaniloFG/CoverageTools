using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>
/// The content of the window: the notices, the total with its bar, the filter and the list of folders and files. The list is virtualized, and every colour
/// is one of the theme's.
/// </summary>
internal sealed class CoverageControl : UserControl
{
    private readonly CoverageViewModel _viewModel;
    private readonly NoticeList _notices;
    private readonly TotalLine _total = new();
    private readonly FilterBox _filter;
    private readonly TopPanel _top;
    private readonly CoverageList _list;
    private readonly CoverageHeader _header;
    private readonly DockPanel _table = new();
    private readonly EmptyView _empty;

    /// <param name="rules">How paths compare; those of the platform when omitted.</param>
    public CoverageControl(CoverageViewModel viewModel, PathRules? rules = null, IClock? clock = null)
    {
        _viewModel = viewModel;
        _notices = new NoticeList(viewModel);
        _filter = new FilterBox(viewModel);
        _top = new TopPanel(_total, _filter) { Margin = new Thickness(6, 4, 6, 4) };
        _list = new CoverageList(viewModel, rules ?? PathRules.Current, clock ?? SystemClock.Instance);
        _header = new CoverageHeader(viewModel, _list.Viewer);
        _empty = new EmptyView(viewModel);

        UseLayoutRounding = true;
        ImageThemingUtilities.SetThemeScrollBars(this, true);
        this.Themed(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey)
            .Themed(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey)
            .Themed(PercentBar.FillProperty, ProgressBarColors.IndicatorFillBrushKey)
            .Themed(FontFamilyProperty, VsFonts.EnvironmentFontFamilyKey)
            .Themed(FontSizeProperty, VsFonts.EnvironmentFontSizeKey);
        _list.Themed(BackgroundProperty, TreeViewColors.BackgroundBrushKey);

        foreach (var part in new UIElement[] { _notices, _top, _header }) DockPanel.SetDock(part, Dock.Top);
        _table.Children.Add(_header);
        _table.Children.Add(_list);
        Content = new DockPanel { Children = { _notices, _top, new Grid { Children = { _table, _empty } } } };

        // The focus comes into the window at the list. From there, Tab goes around it from top to bottom.
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetTabIndex(_list, 0);
        foreach (var (part, order) in new (DependencyObject, int)[] { (_empty, 0), (_notices, 1), (_filter, 2), (_header, 3) })
        {
            KeyboardNavigation.SetTabNavigation(part, KeyboardNavigationMode.Local);
            KeyboardNavigation.SetTabIndex(part, order);
        }

        _filter.Exited += (_, _) => _list.Focus();
        _notices.Emptied += (_, _) => FocusFirst();
        viewModel.PropertyChanged += OnViewModelChanged;
        ShowTotal();
        ShowRows();
    }

    /// <summary>Clears the filter if the user is in its box; false when there is nothing to clear.</summary>
    public bool ClearFilter()
    {
        var isCleared = false;
        _viewModel.Try(() => isCleared = _filter.Clear());
        return isCleared;
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        // Those of Visual Studio come when it takes the window in. The first ones change before there is anything here.
        var isFont = e.Property == FontSizeProperty || e.Property == FontFamilyProperty || e.Property == TextOptions.TextFormattingModeProperty;
        if (isFont && _empty is not null) MeasureColumns();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        MeasureColumns();
    }

    /// <summary>The notices leave most of the window to the list.</summary>
    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        _notices.MaxHeight = Math.Max(sizeInfo.NewSize.Height / 3, 40);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CoverageViewModel.Rows):
            case nameof(CoverageViewModel.Empty):
                ShowRows();
                break;
            case nameof(CoverageViewModel.Total):
                ShowTotal();
                break;
            case nameof(CoverageViewModel.Notices):
                _notices.ShowNotices();
                break;
            case nameof(CoverageViewModel.Filter):
                _filter.ShowFilter();
                break;
            case nameof(CoverageViewModel.Order):
            case nameof(CoverageViewModel.IsDescending):
                _header.ShowOrder();
                break;
        }
    }

    private void ShowRows()
    {
        var hadFocus = IsKeyboardFocusWithin;
        var hasRows = _viewModel.Rows.Count > 0;
        _table.Visibility = hasRows ? Visibility.Visible : Visibility.Collapsed;
        _list.ShowRows();
        _empty.Show(_viewModel.Empty);
        _top.Visibility = hasRows || _viewModel.Empty == EmptyState.NoMatch ? Visibility.Visible : Visibility.Collapsed;
        // What had the focus may be gone now.
        if (hadFocus && Keyboard.FocusedElement is not UIElement { IsVisible: true, Focusable: true }) FocusFirst();
    }

    private void ShowTotal()
    {
        _total.Visibility = _viewModel.Total is null ? Visibility.Collapsed : Visibility.Visible;
        if (_viewModel.Total is not { } total) return;
        _total.Show(total);
        MeasureColumns();
    }

    private bool FocusFirst() => MoveFocus(new TraversalRequest(FocusNavigationDirection.First));

    /// <summary>The numbers of no row are longer than those of the total.</summary>
    private void MeasureColumns()
    {
        if (_viewModel.Total is not { } total) return;
        const double gap = ColumnsPanel.Gap;
        var branches = CoverageTexts.Branches(total);
        var needed = new ColumnWidths(
            Name: 12 * FontSize,
            Bar: gap + 5 * FontSize,
            Percent: gap + Math.Max(WidthOf("100.00%"), WidthOf(CoverageHeader.CoverageHeading) + CoverageHeader.SortButtonExtra),
            Lines: gap + Math.Max(WidthOf(CoverageTexts.Lines(total)), WidthOf(CoverageHeader.LinesHeading)),
            Branches: branches.Length == 0 ? 0 : gap + Math.Max(WidthOf(branches), WidthOf(CoverageHeader.BranchesHeading)));
        SetValue(ColumnsPanel.NeededProperty, needed);
    }

    private double WidthOf(string text)
    {
        var block = new TextBlock { Text = text, FontFamily = FontFamily, FontSize = FontSize, FontStretch = FontStretch, FontWeight = FontWeight };
        TextOptions.SetTextFormattingMode(block, TextOptions.GetTextFormattingMode(this));
        // By itself it would be measured for the main screen, and letters are not as wide in pixels of another size.
        VisualTreeHelper.SetRootDpi(block, VisualTreeHelper.GetDpi(this));
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        // One more than it says, as the rows round where they begin to the pixels of the screen.
        return Math.Ceiling(block.DesiredSize.Width) + 1;
    }
}
