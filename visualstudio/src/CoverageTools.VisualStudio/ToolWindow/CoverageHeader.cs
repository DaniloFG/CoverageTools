using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using Microsoft.VisualStudio.PlatformUI;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>The headings of the columns. Those of the name and of the coverage sort the list, and show how it is sorted.</summary>
internal sealed class CoverageHeader : Border
{
    public const string NameHeading = "Name";
    public const string CoverageHeading = "Coverage";
    public const string LinesHeading = "Lines";
    public const string BranchesHeading = "Branches";

    private readonly CoverageViewModel _viewModel;
    private readonly Button _name;
    private readonly Button _coverage;

    /// <param name="rows">What scrolls the rows. The columns are as wide as they are, which leave room for the scroll bar when there is one.</param>
    public CoverageHeader(CoverageViewModel viewModel, ScrollViewer rows)
    {
        _viewModel = viewModel;
        BorderThickness = new Thickness(0, 0, 0, 1);
        this.Themed(BackgroundProperty, HeaderColors.DefaultBrushKey).Themed(BorderBrushProperty, HeaderColors.SeparatorLineBrushKey);

        var style = Theme.FlatButton(
            new ButtonKeys(HeaderColors.DefaultBrushKey, HeaderColors.DefaultTextBrushKey, HeaderColors.DefaultBrushKey),
            new ButtonKeys(HeaderColors.MouseOverBrushKey, HeaderColors.MouseOverTextBrushKey, HeaderColors.MouseOverBrushKey),
            new ButtonKeys(HeaderColors.MouseDownBrushKey, HeaderColors.MouseDownTextBrushKey, HeaderColors.MouseDownBrushKey),
            HeaderColors.DefaultTextBrushKey);
        _name = SortButton(NameHeading, TreeOrder.Name, HorizontalAlignment.Left);
        _coverage = SortButton(CoverageHeading, TreeOrder.Percent, HorizontalAlignment.Right);

        var cells = new ColumnsPanel { HorizontalAlignment = HorizontalAlignment.Left };
        cells.SetBinding(WidthProperty, new Binding(nameof(ScrollViewer.ViewportWidth)) { Source = rows, Mode = BindingMode.OneWay });
        cells.Add(_name, Column.Name);
        cells.Add(_coverage, Column.Bar, Column.Percent);
        cells.Add(Heading(LinesHeading), Column.Lines);
        cells.Add(Heading(BranchesHeading), Column.Branches);
        Child = cells;
        ShowOrder();

        Button SortButton(string text, TreeOrder order, HorizontalAlignment alignment)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(new Glyph());
            var button = new Button { Style = style, Content = content, HorizontalContentAlignment = alignment, Padding = new Thickness(2, 1, 0, 1) };
            AutomationProperties.SetName(button, text);
            button.Click += (_, _) => viewModel.Try(() => viewModel.SortBy(order));
            return button;
        }
    }

    /// <summary>What the coverage button needs besides its text: room for the arrow and its frame.</summary>
    public static double SortButtonExtra => Glyph.Side + 6;

    /// <summary>Shows the order that the view model has now.</summary>
    public void ShowOrder()
    {
        Show(_name, TreeOrder.Name);
        Show(_coverage, TreeOrder.Percent);

        void Show(Button button, TreeOrder order)
        {
            var isSorted = _viewModel.Order == order;
            var glyph = ((Panel)button.Content).Children.OfType<Glyph>().Single();
            glyph.Shape = !isSorted ? GlyphShape.None : _viewModel.IsDescending ? GlyphShape.Descending : GlyphShape.Ascending;
            AutomationProperties.SetItemStatus(button, CoverageTexts.SortStatus(isSorted, _viewModel.IsDescending));
        }
    }

    private static TextBlock Heading(string text) =>
        new TextBlock { Text = text, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center }
            .Themed(TextBlock.ForegroundProperty, HeaderColors.DefaultTextBrushKey);
}
