using System.Net;
using System.Text;

namespace CoverageTools.Core.Adapters;

/// <summary>An element of an MSBuild file or of a <c>.slnx</c>.</summary>
internal sealed class DotnetElement(string name, IReadOnlyList<KeyValuePair<string, string>> attributes)
{
    public string Name { get; } = name;

    /// <summary>What it holds when that is text and nothing else, "" for one without content; null for one that holds elements.</summary>
    public string? Text { get; internal set; }

    /// <summary>Where the elements that are not inside this one go on in the list both are in.</summary>
    public int Next { get; internal set; }

    /// <summary>The value of an attribute; null when it does not have it.</summary>
    public string? Attribute(string name, StringComparison comparison = StringComparison.Ordinal)
    {
        foreach (var attribute in attributes)
            if (attribute.Key.Equals(name, comparison)) return attribute.Value;
        return null;
    }
}

/// <summary>
/// Reads XML that may be cut short or wrong, as a file is while it is edited: what can be made out of it is found, and nothing is an error.
/// </summary>
/// <remarks>Takes a time that grows with the length of the text, whatever is in it.</remarks>
internal static class DotnetMarkup
{
    /// <summary>The elements of a text, in the order they begin.</summary>
    public static IReadOnlyList<DotnetElement> ElementsOf(string text)
    {
        text = WithoutCommentsAndData(text);
        var elements = new List<DotnetElement>();
        var open = new Stack<DotnetElement>();
        // How many of each name are open: a closing tag that closes nothing must not look through all of them.
        var openByName = new Dictionary<string, int>(StringComparer.Ordinal);
        var contentStart = 0;
        for (var i = text.IndexOf('<'); i >= 0; i = i < text.Length ? text.IndexOf('<', i) : -1)
        {
            var tag = i;
            if (i + 1 < text.Length && text[i + 1] == '/')
            {
                i += 2;
                var closed = ReadName(text, ref i);
                SkipBlanks(text, ref i);
                if (i == text.Length || text[i] != '>' || !openByName.TryGetValue(closed, out var count) || count == 0) continue;
                if (open.Peek() is var inner && inner.Name == closed && text.IndexOf('<', contentStart) == tag)
                    inner.Text = Decode(text.Substring(contentStart, tag - contentStart));
                DotnetElement ended;
                do
                {
                    ended = open.Pop();
                    ended.Next = elements.Count;
                    openByName[ended.Name]--;
                }
                while (ended.Name != closed);
            }
            else if (ReadOpeningTag(text, ref i, out var hasContent) is { } element)
            {
                elements.Add(element);
                element.Next = elements.Count;
                if (hasContent)
                {
                    open.Push(element);
                    openByName[element.Name] = openByName.TryGetValue(element.Name, out var count) ? count + 1 : 1;
                    contentStart = i;
                }
                else
                {
                    element.Text = "";
                }
            }
        }
        foreach (var element in open) element.Next = elements.Count;
        return elements;
    }

    /// <summary>Reads the tag that begins at <paramref name="i"/>, and leaves it behind; null for what is no tag.</summary>
    private static DotnetElement? ReadOpeningTag(string text, ref int i, out bool hasContent)
    {
        hasContent = false;
        i++;
        // Neither "<?xml" nor "<!DOCTYPE", nor a sign that stands alone.
        if (i == text.Length || !(char.IsLetter(text[i]) || text[i] == '_')) return null;
        var name = ReadName(text, ref i);
        var attributes = new List<KeyValuePair<string, string>>();
        while (true)
        {
            SkipBlanks(text, ref i);
            if (i == text.Length || text[i] == '<') return null;
            if (text[i] == '>')
            {
                i++;
                hasContent = true;
                return new DotnetElement(name, attributes);
            }
            if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '>')
            {
                i += 2;
                return new DotnetElement(name, attributes);
            }
            var attribute = ReadName(text, ref i);
            if (attribute.Length == 0)
            {
                i++;
                continue;
            }
            SkipBlanks(text, ref i);
            if (i == text.Length || text[i] != '=') continue;
            i++;
            SkipBlanks(text, ref i);
            if (i == text.Length || text[i] is not ('"' or '\'')) continue;
            // XML does not allow "<" in a value: the quote that closes this one is missing.
            var end = text.IndexOfAny(text[i] == '"' ? UntilDoubleQuote : UntilSingleQuote, i + 1);
            if (end < 0 || text[end] == '<')
            {
                i = end < 0 ? text.Length : end;
                return null;
            }
            attributes.Add(new(attribute, Decode(text.Substring(i + 1, end - i - 1))));
            i = end + 1;
        }
    }

    private static readonly char[] UntilDoubleQuote = ['"', '<'];
    private static readonly char[] UntilSingleQuote = ['\'', '<'];

    private static string ReadName(string text, ref int i)
    {
        var start = i;
        while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('<' or '>' or '/' or '=' or '"' or '\'')) i++;
        return text.Substring(start, i - start);
    }

    private static void SkipBlanks(string text, ref int i)
    {
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
    }

    private static string Decode(string value) => value.IndexOf('&') < 0 ? value : WebUtility.HtmlDecode(value);

    /// <summary>Without what is not markup: no value read here is ever written as <c>CDATA</c>. What is not closed stays.</summary>
    private static string WithoutCommentsAndData(string text)
    {
        var result = new StringBuilder(text.Length);
        var kept = 0;
        var commentsEnd = true;
        var dataEnds = true;
        for (var i = text.IndexOf("<!", StringComparison.Ordinal); i >= 0; i = text.IndexOf("<!", i, StringComparison.Ordinal))
        {
            int end;
            if (commentsEnd && StartsWith(text, i, "<!--"))
            {
                end = text.IndexOf("-->", i + 4, StringComparison.Ordinal);
                commentsEnd = end >= 0;
            }
            else if (dataEnds && StartsWith(text, i, "<![CDATA["))
            {
                end = text.IndexOf("]]>", i + 9, StringComparison.Ordinal);
                dataEnds = end >= 0;
            }
            else
            {
                end = -1;
            }
            if (end < 0)
            {
                i += 2;
                continue;
            }
            result.Append(text, kept, i - kept);
            i = kept = end + 3;
        }
        return kept == 0 ? text : result.Append(text, kept, text.Length - kept).ToString();
    }

    private static bool StartsWith(string text, int at, string value) => string.CompareOrdinal(text, at, value, 0, value.Length) == 0;
}
