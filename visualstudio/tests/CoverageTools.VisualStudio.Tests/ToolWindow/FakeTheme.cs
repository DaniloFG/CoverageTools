using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Tests.ToolWindow;

/// <summary>
/// A theme of Visual Studio made up by a test: all the keys of the classes of colours that the window uses, its font, and plain styles in place of those of
/// Visual Studio, in the same colours.
/// </summary>
internal sealed class FakeTheme : ResourceDictionary
{
    private static readonly Type[] Classes =
    [
        typeof(EnvironmentColors), typeof(TreeViewColors), typeof(HeaderColors), typeof(InfoBarColors), typeof(ProgressBarColors), typeof(SearchControlColors),
        typeof(ThemedDialogColors),
    ];

    private static readonly ThemeResourceKey[] AllKeys = Classes
        .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Static))
        .Where(property => property.PropertyType == typeof(ThemeResourceKey))
        .Select(property => (ThemeResourceKey)property.GetValue(null))
        .Distinct()
        .ToArray();

    /// <summary>One colour for all that is behind, and one for all that is said.</summary>
    public FakeTheme(Color back, Color text, double fontSize = 12)
        : this(key => IsText(key) ? text : back, fontSize)
    {
    }

    private FakeTheme(Func<ThemeResourceKey, Color> colorOf, double fontSize)
    {
        foreach (var key in AllKeys)
        {
            var color = colorOf(key);
            this[key] = key.KeyType is ThemeResourceKeyType.BackgroundBrush or ThemeResourceKeyType.ForegroundBrush ? new SolidColorBrush(color) : color;
        }
        this[VsFonts.EnvironmentFontFamilyKey] = new FontFamily("Segoe UI");
        this[VsFonts.EnvironmentFontSizeKey] = fontSize;

        var plain = new ButtonKeys(
            EnvironmentColors.ToolWindowBackgroundBrushKey, EnvironmentColors.ToolWindowTextBrushKey, EnvironmentColors.ToolWindowTextBrushKey);
        this[VsResourceKeys.ButtonStyleKey] = Theme.FlatButton(plain, plain, plain, EnvironmentColors.ToolWindowTextBrushKey);
        this[VsResourceKeys.TextBoxStyleKey] = StyleOf(typeof(TextBox), new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost"), frame: 1);
        var scrollBar = StyleOf(typeof(ScrollBar), null, frame: 0);
        scrollBar.Setters.Add(new Setter(FrameworkElement.WidthProperty, 17d));
        this[typeof(ScrollBar)] = scrollBar;
        // Those of the dialogs, which get theirs without asking.
        this[typeof(Button)] = this[VsResourceKeys.ButtonStyleKey];
        this[typeof(CheckBox)] =
            new Style(typeof(CheckBox)) { Setters = { Theme.Setter(Control.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey) } };
    }

    /// <summary>About as the dark theme of Visual Studio, for the photographs.</summary>
    public static FakeTheme Dark(double fontSize = 12) => ToLookAt("#252526", "#F1F1F1", "#007ACC", "#3F3F46", "#3399FF", fontSize);

    /// <summary>About as the light theme of Visual Studio, for the photographs.</summary>
    public static FakeTheme Light(double fontSize = 12) => ToLookAt("#F5F5F5", "#1E1E1E", "#007ACC", "#CCCEDB", "#0E70C0", fontSize);

    /// <summary>A colour of its own for each key.</summary>
    public static FakeTheme WithAColorPerKey() => new(key => ColorOf(Array.IndexOf(AllKeys, key)), 12);

    /// <summary>Those of two numbers are easy to tell apart. There are 4,096, and about two thousand keys.</summary>
    private static Color ColorOf(int number) => Color.FromRgb((byte)(number % 16 * 16), (byte)(number / 16 % 16 * 16), (byte)(number / 256 * 16));

    private static FakeTheme ToLookAt(string back, string text, string active, string inactive, string bar, double fontSize) =>
        new(ColorFrom(back), ColorFrom(text), fontSize)
        {
            [TreeViewColors.FocusVisualBorderBrushKey] = new SolidColorBrush(ColorFrom(text)),
            [TreeViewColors.SelectedItemActiveBrushKey] = new SolidColorBrush(ColorFrom(active)),
            [TreeViewColors.SelectedItemActiveTextBrushKey] = new SolidColorBrush(Colors.White),
            [TreeViewColors.SelectedItemInactiveBrushKey] = new SolidColorBrush(ColorFrom(inactive)),
            [HeaderColors.SeparatorLineBrushKey] = new SolidColorBrush(ColorFrom(inactive)),
            [InfoBarColors.InfoBarBorderBrushKey] = new SolidColorBrush(ColorFrom(inactive)),
            [ProgressBarColors.IndicatorFillBrushKey] = new SolidColorBrush(ColorFrom(bar)),
        };

    private static Color ColorFrom(string text) => (Color)ColorConverter.ConvertFromString(text);

    private static bool IsText(ThemeResourceKey key) =>
        key.KeyType is ThemeResourceKeyType.ForegroundBrush or ThemeResourceKeyType.ForegroundColor
        || new[] { "Text", "Glyph", "IndicatorFill" }.Any(word => key.Name.Contains(word));

    private static Style StyleOf(Type type, FrameworkElementFactory? content, double frame)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(frame));
        border.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowTextBrushKey);
        border.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
        if (content is not null) border.AppendChild(content);
        var style = new Style(type);
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(type) { VisualTree = border }));
        style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowTextBrushKey)));
        return style;
    }
}
