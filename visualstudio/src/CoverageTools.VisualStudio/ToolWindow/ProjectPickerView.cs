using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using Microsoft.VisualStudio.PlatformUI;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>
/// What is in the dialog of the project picker: a tick for each project under the name of its folder, and the buttons. Space ticks, Enter runs what is
/// ticked and Esc closes; the arrows and the first letters of a name go from one project to another.
/// </summary>
internal sealed class ProjectPickerView : UserControl
{
    private readonly ProjectPickerModel _model;
    private readonly TypeAhead _typeAhead;
    private readonly List<CheckBox> _ticks = [];
    private readonly ScrollViewer _projects;

    public ProjectPickerView(ProjectPickerModel model, IClock? clock = null)
    {
        _model = model;
        _typeAhead = new TypeAhead(clock ?? SystemClock.Instance);

        var rows = new StackPanel { Margin = new Thickness(6) };
        foreach (var row in model.Rows) rows.Children.Add(row.IsHeading ? HeadingOf(row) : TickOf(row));
        // One stop for Tab, which comes back to the project it left.
        KeyboardNavigation.SetTabNavigation(rows, KeyboardNavigationMode.Once);
        rows.PreviewKeyDown += OnKeyDown;
        rows.TextInput += OnTextInput;

        _projects = new ScrollViewer { Content = rows, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        AutomationProperties.SetAutomationId(_projects, AutomationIds.PickerProjects);
        AutomationProperties.SetName(_projects, ProjectPickerModel.Placeholder);

        var run = NewButton("Run", AutomationIds.PickerRun, () => Finish(model.Run()));
        run.IsDefault = true;
        run.SetBinding(IsEnabledProperty, new Binding(nameof(ProjectPickerModel.CanRun)) { Source = model, Mode = BindingMode.OneWay });
        var runAll = NewButton(model.RunAllText, AutomationIds.PickerRunAll, () => Finish(model.RunAll()));
        var mode = NewButton(model.SwitchText, AutomationIds.PickerMode, model.SwitchMode);
        mode.SetBinding(ContentProperty, new Binding(nameof(ProjectPickerModel.SwitchText)) { Source = model, Mode = BindingMode.OneWay });
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        Lay(cancel);

        var hint = new TextBlock { Text = ProjectPickerModel.Placeholder, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        var list = new Border { Child = _projects, BorderThickness = new Thickness(1) }
            .Themed(Border.BackgroundProperty, ThemedDialogColors.ListBoxBrushKey)
            .Themed(Border.BorderBrushProperty, ThemedDialogColors.ListBoxBorderBrushKey)
            .Themed(TextElement.ForegroundProperty, ThemedDialogColors.ListBoxTextBrushKey);
        // In a narrow window they take more than one line.
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { mode, runAll, run, cancel } };
        Grid.SetRow(list, 1);
        Grid.SetRow(buttons, 2);
        Content = new Grid
        {
            Margin = new Thickness(12),
            RowDefinitions = { new() { Height = GridLength.Auto }, new(), new() { Height = GridLength.Auto } },
            Children = { hint, list, buttons },
        };
        Loaded += OnLoaded;
    }

    /// <summary>Raised when the model has a choice, and the dialog can close.</summary>
    public event EventHandler? Chosen;

    /// <summary>The project with the focus; -1 for none.</summary>
    private int Current => _ticks.FindIndex(tick => tick.IsKeyboardFocused);

    private static TextBlock HeadingOf(ProjectPickerRow row) =>
        new() { Text = row.Label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 2) };

    private static Button NewButton(string text, string id, Action click)
    {
        var button = new Button { Content = text };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => click();
        Lay(button);
        return button;
    }

    private static void Lay(Button button)
    {
        button.Margin = new Thickness(8, 8, 0, 0);
        button.Padding = new Thickness(10, 3, 10, 3);
        button.MinWidth = 75;
    }

    private CheckBox TickOf(ProjectPickerRow row)
    {
        // Not a string, in which an underscore would be shown as the key of the next letter.
        var text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, Inlines = { new Run(row.Label), new Run("   " + row.Description) } };
        var tick = new CheckBox { Content = text, Margin = new Thickness(0, 3, 0, 3), ToolTip = row.Description };
        tick.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(ProjectPickerRow.IsTicked)) { Source = row, Mode = BindingMode.TwoWay });
        AutomationProperties.SetName(tick, row.Label);
        AutomationProperties.SetHelpText(tick, row.Description);
        _ticks.Add(tick);
        return tick;
    }

    private void Finish(bool hasChoice)
    {
        if (hasChoice) Chosen?.Invoke(this, EventArgs.Empty);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        // Counting the projects only: the headings take no focus.
        Go(_model.Rows.Take(_model.FirstRow).Count(row => !row.IsHeading));
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyboardDevice.Modifiers != ModifierKeys.None) return;
        RowMove? move = e.Key switch
        {
            Key.Up => RowMove.Up,
            Key.Down => RowMove.Down,
            Key.PageUp => RowMove.PageUp,
            Key.PageDown => RowMove.PageDown,
            Key.Home => RowMove.First,
            Key.End => RowMove.Last,
            _ => null,
        };
        var current = Current;
        if (move is not { } known || current < 0) return;
        var page = (int)(_projects.ViewportHeight / Math.Max(_ticks[current].ActualHeight, 1));
        Go(RowNavigation.To(known, current, _ticks.Count, top: current, page));
        e.Handled = true;
    }

    private void OnTextInput(object sender, TextCompositionEventArgs e)
    {
        if (_typeAhead.Find(e.Text, _ticks.Count, tick => AutomationProperties.GetName(_ticks[tick]), Current) is not { } found) return;
        Go(found);
        e.Handled = true;
    }

    private void Go(int tick)
    {
        if (tick < 0 || tick >= _ticks.Count) return;
        _ticks[tick].BringIntoView();
        _ticks[tick].Focus();
    }
}
