using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>
/// What is said in place of an empty list, with a button for what can be done about it. Without a button the text takes the focus, which would leave the
/// window otherwise, and not be there when the list comes.
/// </summary>
internal sealed class EmptyView : StackPanel
{
    private readonly TextBlock _text = new()
    {
        FocusVisualStyle = Theme.FocusVisual(EnvironmentColors.ToolWindowTextBrushKey),
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
    };
    private readonly Button _action = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, 8, 0, 0),
        Padding = new Thickness(12, 3, 12, 3),
    };

    public EmptyView(CoverageViewModel viewModel)
    {
        Margin = new Thickness(12);
        AutomationProperties.SetAutomationId(_text, AutomationIds.EmptyText);
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        Children.Add(_text);
        Children.Add(_action.Themed(StyleProperty, VsResourceKeys.ButtonStyleKey));
        _action.Click += (_, _) => _ = viewModel.RunEmptyActionAsync();
        Show(null);
    }

    public void Show(EmptyState? state)
    {
        Visibility = state is null ? Visibility.Collapsed : Visibility.Visible;
        if (state is null) return;
        _action.Content = state.ActionText;
        _action.Visibility = state.ActionText is null ? Visibility.Collapsed : Visibility.Visible;
        _text.Focusable = state.ActionText is null;
        if (_text.Text == state.Text) return;
        _text.Text = state.Text;
        ElementPeer.Announce(_text);
    }
}
