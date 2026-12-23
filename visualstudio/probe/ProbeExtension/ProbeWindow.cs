using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.Probe;

[Guid(ProbeIds.WindowString)]
public sealed class ProbeWindow : ToolWindowPane
{
    public ProbeWindow()
        : base(null)
    {
        Caption = ProbeIds.WindowCaption;
        Content = new ProbeControl();
    }
}

/// <summary>WPF written in C#: what the product's window is made of, in miniature.</summary>
internal sealed class ProbeControl : UserControl
{
    private int clicks;

    public ProbeControl()
    {
        SetResourceReference(BackgroundProperty, VsBrushes.ToolWindowBackgroundKey);
        SetResourceReference(ForegroundProperty, VsBrushes.ToolWindowTextKey);

        var message = WithId(new TextBlock { Text = "Total 87.5 %", FontSize = 20 }, ProbeIds.MessageElement);
        var count = WithId(new TextBlock { Text = "Clicked 0 times" }, ProbeIds.CountElement);
        var button = WithId(new Button { Content = "Click", Width = 80, HorizontalAlignment = HorizontalAlignment.Left }, ProbeIds.ButtonElement);
        button.Click += (_, _) => count.Text = $"Clicked {++clicks} times";

        var last = WithId(new TextBlock { Text = "Nothing yet" }, ProbeIds.LastElement);
        var filter = WithId(new TextBox { Width = 200, HorizontalAlignment = HorizontalAlignment.Left }, ProbeIds.FilterElement);
        filter.TextChanged += (_, _) => last.Text = $"Filter: {filter.Text}";

        var tree = WithId(new TreeView { BorderThickness = new Thickness(0) }, ProbeIds.TreeElement);
        tree.SetResourceReference(BackgroundProperty, VsBrushes.ToolWindowBackgroundKey);
        tree.Items.Add(Node("Sample", "87.5 %", Node("Calculator.cs", "100 %"), Node("Unused.cs", "0 %")));
        tree.MouseDoubleClick += (_, _) => last.Text = $"Double click: {SelectedName(tree)}";
        tree.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                last.Text = $"Enter: {SelectedName(tree)}";
                e.Handled = true;
            }
        };

        var panel = new StackPanel { Margin = new Thickness(8) };
        foreach (var child in new UIElement[] { message, button, count, filter, last, tree })
        {
            panel.Children.Add(child);
        }

        Content = panel;
    }

    private static string SelectedName(TreeView tree) => tree.SelectedItem is TreeViewItem item ? AutomationProperties.GetName(item) : "nothing";

    private static TreeViewItem Node(string name, string percent, params TreeViewItem[] children)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(new TextBlock { Text = name, Width = 160 });
        header.Children.Add(new TextBlock { Text = percent });
        var node = new TreeViewItem { Header = header, IsExpanded = true };
        node.SetResourceReference(ForegroundProperty, VsBrushes.ToolWindowTextKey);
        AutomationProperties.SetName(node, $"{name}, {percent}");
        foreach (var child in children)
        {
            node.Items.Add(child);
        }

        return node;
    }

    private static T WithId<T>(T element, string id)
        where T : FrameworkElement
    {
        AutomationProperties.SetAutomationId(element, id);
        return element;
    }
}
