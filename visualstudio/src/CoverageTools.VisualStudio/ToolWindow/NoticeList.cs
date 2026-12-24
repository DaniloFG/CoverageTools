using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>The notices at the top of the window, the worst first. They scroll when they would take too much of it.</summary>
internal sealed class NoticeList : ScrollViewer
{
    private readonly CoverageViewModel _viewModel;
    private readonly StackPanel _panel = new();

    public NoticeList(CoverageViewModel viewModel)
    {
        _viewModel = viewModel;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Focusable = false;
        Content = _panel;
        ShowNotices();
    }

    /// <summary>Raised when the notice that had the focus went away, and there is no other one.</summary>
    public event EventHandler? Emptied;

    /// <summary>Shows the notices that the view model has now. One that stays keeps its element, and so the focus.</summary>
    public void ShowNotices()
    {
        var notices = _viewModel.Notices;
        var focused = _panel.Children.OfType<NoticeView>().ToList().FindIndex(view => view.IsKeyboardFocusWithin);
        var hadFocus = focused >= 0 ? _panel.Children[focused] : null;
        for (var i = 0; i < notices.Count; i++)
        {
            while (i < _panel.Children.Count && !notices.Skip(i).Contains(NoticeAt(i))) _panel.Children.RemoveAt(i);
            if (i >= _panel.Children.Count || !NoticeAt(i).Equals(notices[i])) _panel.Children.Insert(i, new NoticeView(notices[i], _viewModel));
        }
        _panel.Children.RemoveRange(notices.Count, _panel.Children.Count - notices.Count);
        Visibility = notices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (hadFocus is null || _panel.Children.Contains(hadFocus)) return;
        if (notices.Count == 0) Emptied?.Invoke(this, EventArgs.Empty);
        else ((NoticeView)_panel.Children[Math.Min(focused, notices.Count - 1)]).FocusDismiss();
    }

    private Notice NoticeAt(int index) => ((NoticeView)_panel.Children[index]).Notice;
}

/// <summary>A notice, with a button that opens the output when that says more, and one that dismisses it.</summary>
internal sealed class NoticeView : Border
{
    private readonly Button _dismiss;

    public NoticeView(Notice notice, CoverageViewModel viewModel)
    {
        Notice = notice;
        AutomationProperties.SetAutomationId(this, AutomationIds.Notice);
        AutomationProperties.SetName(this, notice.Text);
        AutomationProperties.SetLiveSetting(this, notice.Severity == NoticeSeverity.Error ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        BorderThickness = new Thickness(0, 0, 0, 1);
        this.Themed(BackgroundProperty, InfoBarColors.InfoBarBackgroundBrushKey)
            .Themed(BorderBrushProperty, InfoBarColors.InfoBarBorderBrushKey)
            .Themed(ImageThemingUtilities.ImageBackgroundColorProperty, InfoBarColors.InfoBarBackgroundColorKey);

        var icon = new CrispImage
        {
            Width = Glyph.Side,
            Height = Glyph.Side,
            VerticalAlignment = VerticalAlignment.Top,
            Moniker = notice.Severity switch
            {
                NoticeSeverity.Error => KnownMonikers.StatusError,
                NoticeSeverity.Warning => KnownMonikers.StatusWarning,
                _ => KnownMonikers.StatusInformation,
            },
        };
        var text = new TextBlock { Text = notice.Text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }
            .Themed(TextBlock.ForegroundProperty, InfoBarColors.InfoBarBackgroundTextBrushKey);
        // The button goes below the text when there is no room for it at its side.
        var message = new WrapPanel { Margin = new Thickness(6, 0, 6, 0), Children = { text } };
        if (notice.ShowOutput)
        {
            var showOutput = new Button { Content = "Show Output", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8, 0, 8, 0) }
                .Themed(StyleProperty, VsResourceKeys.ButtonStyleKey);
            AutomationProperties.SetAutomationId(showOutput, AutomationIds.ShowOutput);
            showOutput.Click += (_, _) => _ = viewModel.ShowOutputAsync();
            message.Children.Add(showOutput);
        }

        _dismiss = new Button
        {
            Content = new Glyph { Shape = GlyphShape.Cross },
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            ToolTip = "Dismiss",
            Style = Theme.FlatButton(
                new ButtonKeys(InfoBarColors.CloseButtonBrushKey, InfoBarColors.CloseButtonGlyphBrushKey, InfoBarColors.CloseButtonBorderBrushKey),
                new ButtonKeys(
                    InfoBarColors.CloseButtonHoverBrushKey, InfoBarColors.CloseButtonHoverGlyphBrushKey, InfoBarColors.CloseButtonHoverBorderBrushKey),
                new ButtonKeys(
                    InfoBarColors.CloseButtonDownBrushKey, InfoBarColors.CloseButtonDownGlyphBrushKey, InfoBarColors.CloseButtonDownBorderBrushKey),
                InfoBarColors.InfoBarBackgroundTextBrushKey),
        };
        AutomationProperties.SetAutomationId(_dismiss, AutomationIds.Dismiss);
        AutomationProperties.SetName(_dismiss, "Dismiss");
        _dismiss.Click += (_, _) => viewModel.Try(() => viewModel.Dismiss(notice));

        Grid.SetColumn(message, 1);
        Grid.SetColumn(_dismiss, 2);
        Child = new Grid
        {
            Margin = new Thickness(6, 3, 4, 3),
            ColumnDefinitions = { new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto } },
            Children = { icon, message, _dismiss },
        };
        Loaded += OnLoaded;
    }

    public Notice Notice { get; }

    public void FocusDismiss() => _dismiss.Focus();

    protected override AutomationPeer OnCreateAutomationPeer() => new ElementPeer(this, AutomationControlType.Group);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // It is loaded again each time the window is shown, but is news only once.
        Loaded -= OnLoaded;
        ElementPeer.Announce(this);
    }
}
