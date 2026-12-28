using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>The keys of the colours of a button in one of its states.</summary>
internal readonly record struct ButtonKeys(object Background, object Text, object Border);

/// <summary>
/// What takes the colours of Visual Studio by their keys, and so follows a change of theme while the window is open. A style belongs to the window that
/// asks for it.
/// </summary>
internal static class Theme
{
    /// <summary>Gives a property the value of a resource, now and each time it changes. Without the resource, the property keeps its default.</summary>
    public static T Themed<T>(this T element, DependencyProperty property, object key)
        where T : FrameworkElement
    {
        element.SetResourceReference(property, key);
        return element;
    }

    /// <summary>The same, for a style.</summary>
    public static Setter Setter(DependencyProperty property, object key) => new(property, new DynamicResourceExtension(key));

    /// <summary>The frame around what has the keyboard focus. The one of WPF is black in every theme.</summary>
    public static Style FocusVisual(object stroke)
    {
        var frame = new FrameworkElementFactory(typeof(Rectangle));
        frame.SetResourceReference(Shape.StrokeProperty, stroke);
        frame.SetValue(Shape.StrokeThicknessProperty, 1d);
        frame.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var style = new Style(typeof(Control));
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = frame }));
        return style;
    }

    /// <summary>A button that is only its content until the mouse is over it.</summary>
    public static Style FlatButton(ButtonKeys normal, ButtonKeys mouseOver, ButtonKeys pressed, object focus)
    {
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var frame = new FrameworkElementFactory(typeof(Border));
        frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        frame.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        frame.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        frame.AppendChild(content);

        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Button)) { VisualTree = frame }));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, FocusVisual(focus)));
        AddTo(style.Setters, normal);
        style.Triggers.Add(When(UIElement.IsMouseOverProperty, mouseOver));
        style.Triggers.Add(When(ButtonBase.IsPressedProperty, pressed));
        return style;

        static Trigger When(DependencyProperty property, ButtonKeys keys)
        {
            var trigger = new Trigger { Property = property, Value = true };
            AddTo(trigger.Setters, keys);
            return trigger;
        }

        static void AddTo(SetterBaseCollection setters, ButtonKeys keys)
        {
            setters.Add(Setter(Control.BackgroundProperty, keys.Background));
            setters.Add(Setter(Control.ForegroundProperty, keys.Text));
            setters.Add(Setter(Control.BorderBrushProperty, keys.Border));
        }
    }
}
