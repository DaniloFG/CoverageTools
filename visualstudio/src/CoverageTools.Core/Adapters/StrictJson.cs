using System.Globalization;
using System.Text;

namespace CoverageTools.Core.Adapters;

/// <summary>
/// JSON as the standard has it, which is what npm takes a <c>package.json</c> for. Json.NET would also take comments, single quotes and commas too
/// many, and gives up at a depth of 64. Linear, and without recursion: a file can be nested deeper than the stack.
/// </summary>
internal static class StrictJson
{
    private enum Next
    {
        Value,
        ValueOrEnd,
        Name,
        NameOrEnd,
        CommaOrEnd,
    }

    private static readonly string[] Words = ["true", "false", "null"];

    /// <summary>
    /// The members of an object, each with its value as it is written; the last of those with one name. Null when the text is
    /// not one JSON object.
    /// </summary>
    public static IReadOnlyDictionary<string, string>? Members(string json)
    {
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        var closers = new Stack<char>();
        var next = Next.Value;
        var name = "";
        var valueStart = 0;
        for (var at = SkipSpace(json, 0); at < json.Length; at = SkipSpace(json, at))
        {
            var c = json[at];
            var closes = c is '}' or ']';
            if (closes)
            {
                if (next is not (Next.ValueOrEnd or Next.NameOrEnd or Next.CommaOrEnd) || closers.Pop() != c) return null;
                at++;
            }
            else if (next == Next.CommaOrEnd)
            {
                if (c != ',') return null;
                next = closers.Peek() == '}' ? Next.Name : Next.Value;
                at++;
                continue;
            }
            else if (next is Next.Name or Next.NameOrEnd)
            {
                var end = c == '"' ? EndOfText(json, at) : -1;
                if (end < 0) return null;
                var colon = SkipSpace(json, end);
                if (colon == json.Length || json[colon] != ':') return null;
                if (closers.Count == 1) name = Text(json.Substring(at, end - at))!;
                at = SkipSpace(json, colon + 1);
                if (closers.Count == 1) valueStart = at;
                next = Next.Value;
                continue;
            }
            else if (c is '{' or '[')
            {
                if (closers.Count == 0 && c == '[') return null;
                closers.Push(c == '{' ? '}' : ']');
                next = c == '{' ? Next.NameOrEnd : Next.ValueOrEnd;
                at++;
                continue;
            }
            else
            {
                at = closers.Count == 0 ? -1 : c == '"' ? EndOfText(json, at) : EndOfWord(json, at);
                if (at < 0) return null;
            }

            // A value ends here.
            if (closers.Count == 0) return SkipSpace(json, at) == json.Length ? members : null;
            if (closers.Count == 1) members[name] = json.Substring(valueStart, at - valueStart);
            next = Next.CommaOrEnd;
        }
        return null;
    }

    /// <summary>What a value of <see cref="Members"/> says when it is a text; null when it is something else.</summary>
    public static string? Text(string value)
    {
        if (value[0] != '"') return null;
        var result = new StringBuilder(value.Length);
        for (var i = 1; i < value.Length - 1; i++)
        {
            var c = value[i];
            if (c == '\\')
            {
                c = value[++i];
                if (c == 'u')
                {
                    c = (char)int.Parse(value.Substring(i + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                    i += 4;
                }
                else
                {
                    c = c switch { 'b' => '\b', 'f' => '\f', 'n' => '\n', 'r' => '\r', 't' => '\t', _ => c };
                }
            }
            result.Append(c);
        }
        return result.ToString();
    }

    private static int SkipSpace(string json, int at)
    {
        while (at < json.Length && json[at] is ' ' or '\t' or '\n' or '\r') at++;
        return at;
    }

    /// <summary>Where the text that starts at a quote ends, after its last quote; -1 when it is not valid.</summary>
    private static int EndOfText(string json, int start)
    {
        for (var i = start + 1; i < json.Length; i++)
        {
            var c = json[i];
            if (c == '"') return i + 1;
            if (c < ' ') return -1;
            if (c != '\\') continue;
            if (++i == json.Length || "\"\\/bfnrtu".IndexOf(json[i]) < 0) return -1;
            if (json[i] != 'u') continue;
            for (var end = i + 4; i < end;)
                if (++i == json.Length || !IsHexDigit(json[i])) return -1;
        }
        return -1;
    }

    /// <summary>Where a number, <c>true</c>, <c>false</c> or <c>null</c> ends; -1 when it is none of them.</summary>
    private static int EndOfWord(string json, int start)
    {
        foreach (var word in Words)
            if (string.CompareOrdinal(json, start, word, 0, word.Length) == 0) return start + word.Length;

        var at = json[start] == '-' ? start + 1 : start;
        var whole = SkipDigits(json, at);
        if (whole == at || (json[at] == '0' && whole > at + 1)) return -1;
        at = whole;
        if (at < json.Length && json[at] == '.')
        {
            var fraction = SkipDigits(json, at + 1);
            if (fraction == at + 1) return -1;
            at = fraction;
        }
        if (at < json.Length && json[at] is 'e' or 'E')
        {
            at++;
            if (at < json.Length && json[at] is '+' or '-') at++;
            var exponent = SkipDigits(json, at);
            if (exponent == at) return -1;
            at = exponent;
        }
        return at;
    }

    private static int SkipDigits(string json, int at)
    {
        while (at < json.Length && json[at] is >= '0' and <= '9') at++;
        return at;
    }

    private static bool IsHexDigit(char c) => c is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');
}
