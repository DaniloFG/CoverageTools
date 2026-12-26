using System.ComponentModel;
using System.Globalization;
using CoverageTools.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CoverageTools.VisualStudio.Logic.Options;

/// <summary>
/// A list of texts in one line, which is how the options page shows it and how Visual Studio keeps it: a list of JSON, as in the settings of VS Code.
/// </summary>
internal sealed class TextListConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    /// <exception cref="ArgumentException">
    /// The text is not such a list. The usual FormatException would be lost: DialogPage drops it when it reads the options.
    /// </exception>
    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is not string text) return base.ConvertFrom(context, culture, value);
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
        try
        {
            if (StrictJson.Parse(text) is JArray list && list.All(item => item.Type == JTokenType.String)) return list.Select(item => (string)item!).ToArray();
        }
        catch (JsonException)
        {
            // Told below, in words that say what to write.
        }
        throw new ArgumentException("""Write a list as ["first", "second"], or open it with the button to write one item in each line.""");
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType) =>
        value is string[] list && destinationType == typeof(string)
            ? $"[{string.Join(", ", list.Select(JsonConvert.ToString))}]"
            : base.ConvertTo(context, culture, value, destinationType);
}
