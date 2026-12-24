using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>The box that filters the list as the user types.</summary>
internal sealed class FilterBox : Grid
{
    private readonly CoverageViewModel _viewModel;
    private readonly TextBox _box = new() { VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(2) };
    private readonly TextBlock _hint = new Hint
    {
        Text = CoverageTexts.FilterHint,
        IsHitTestVisible = false,
        Margin = new Thickness(6, 0, 6, 0),
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public FilterBox(CoverageViewModel viewModel)
    {
        _viewModel = viewModel;
        AutomationProperties.SetAutomationId(_box, AutomationIds.Filter);
        AutomationProperties.SetName(_box, CoverageTexts.FilterHint);
        Children.Add(_box.Themed(StyleProperty, VsResourceKeys.TextBoxStyleKey));
        Children.Add(_hint.Themed(TextBlock.ForegroundProperty, SearchControlColors.UnfocusedWatermarkTextBrushKey));
        _box.TextChanged += (_, _) => _viewModel.Try(OnTextChanged);
        _box.PreviewKeyDown += (_, e) => _viewModel.Try(() => OnKey(e));
        ShowFilter();
    }

    /// <summary>Raised for the key that goes from the box to the list.</summary>
    public event EventHandler? Exited;

    /// <summary>Clears the box if the user is in it; false when there is nothing to clear.</summary>
    public bool Clear()
    {
        if (!_box.IsKeyboardFocusWithin || _box.Text.Length == 0) return false;
        _box.Clear();
        return true;
    }

    /// <summary>Shows the filter that the view model has now, which not only this box changes.</summary>
    public void ShowFilter()
    {
        if (_box.Text != _viewModel.Filter) _box.Text = _viewModel.Filter;
    }

    private void OnTextChanged()
    {
        _hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        _viewModel.Filter = _box.Text;
    }

    private void OnKey(KeyEventArgs e)
    {
        if (e.KeyboardDevice.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.Escape) e.Handled = Clear();
        if (e.Key != Key.Down) return;
        e.Handled = true;
        Exited?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A screen reader has it as the name of the box.</summary>
    private sealed class Hint : TextBlock
    {
        protected override AutomationPeer? OnCreateAutomationPeer() => null;
    }
}
