using System.Globalization;

namespace CoverageTools.Core.Adapters;

/// <summary>
/// C# source with blanks in the place of what is no code: comments, directives, characters, and texts with all that is in the holes of
/// the interpolated ones. What is left can be read by its brackets and its words.
/// </summary>
/// <remarks>
/// The source may be of any version of the language, half written, or no C# at all. Reading it always ends, in a time that grows with its
/// length, and without a call for each level of nesting: Visual Studio gives a thread 1 MB of stack.
/// </remarks>
internal sealed class DotnetCode
{
    private static readonly char[] LineEnds = ['\n', '\r', '\u0085', '\u2028', '\u2029'];

    private readonly string _source;
    private readonly char[] _code;

    /// <summary>
    /// How much may still be read of interpolated texts in which a hole turns out not to be closed. These are read again, and so is what
    /// comes after them: a source made of nothing else would take a time that grows with the square of its length.
    /// </summary>
    private int _patience;

    private DotnetCode(string source)
    {
        _source = source;
        _code = source.ToCharArray();
        _patience = source.Length;
    }

    /// <summary>The source, as long as it was, with blanks for what is no code.</summary>
    public static string Of(string source) => new DotnetCode(source).Read();

    /// <summary>What separates words in C#: a byte order mark is a blank, also in the middle of a file.</summary>
    public static bool IsBlank(char c) => char.IsWhiteSpace(c) || c == '\uFEFF';

    /// <summary>Whether a name can begin with a character.</summary>
    public static bool IsNameStart(char c) =>
        c == '_' || char.IsLetter(c) || char.GetUnicodeCategory(c) == UnicodeCategory.LetterNumber;

    /// <summary>Whether a character can be in a name.</summary>
    public static bool IsNamePart(char c)
    {
        if (c < 128) return c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_';
        return IsNameStart(c) || (!IsBlank(c) && char.GetUnicodeCategory(c) is UnicodeCategory.DecimalDigitNumber
            or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.Format);
    }

    private static bool IsLineEnd(char c) => c is '\n' or '\r' or '\u0085' or '\u2028' or '\u2029';

    private string Read()
    {
        var atLineStart = true;
        for (var i = 0; i < _source.Length;)
        {
            var start = i;
            var c = _source[i];
            if (IsBlank(c))
            {
                atLineStart |= IsLineEnd(c);
                i++;
                continue;
            }
            if (c == '#' && atLineStart)
            {
                i = EndOfLine(i);
            }
            else if (!SkipComment(ref i, out _))
            {
                atLineStart = false;
                if (!SkipText(ref i)) continue;
            }
            for (var k = start; k < i; k++) _code[k] = ' ';
        }
        return new string(_code);
    }

    private int EndOfLine(int i)
    {
        var end = _source.IndexOfAny(LineEnds, i);
        return end < 0 ? _source.Length : end;
    }

    private bool SkipComment(ref int i, out bool closed)
    {
        closed = true;
        if (_source[i] != '/' || i + 1 == _source.Length) return false;
        if (_source[i + 1] == '/')
        {
            i = EndOfLine(i);
            return true;
        }
        if (_source[i + 1] != '*') return false;
        var end = _source.IndexOf("*/", i + 2, StringComparison.Ordinal);
        closed = end >= 0;
        i = closed ? end + 2 : _source.Length;
        return true;
    }

    /// <summary>Skips a text or a character that begins here; otherwise only what cannot begin one, and gives false.</summary>
    private bool SkipText(ref int i)
    {
        if (_source[i] == '\'')
        {
            SkipCharacter(ref i);
            return true;
        }
        if (Open(ref i) is not { } text) return false;
        if (text.Dollars > 0 && _patience > 0 && SkipWithHoles(text, ref i)) return true;
        // Without holes it ends at the first quote that can end it, or with its line.
        text.Dollars = 0;
        ReadContent(text, ref i);
        return true;
    }

    private bool SkipCharacter(ref int i)
    {
        for (i++; i < _source.Length && !IsLineEnd(_source[i]); i++)
        {
            if (_source[i] == '\'')
            {
                i++;
                return true;
            }
            SkipEscape(ref i);
        }
        return false;
    }

    /// <summary>From a backslash to what it escapes, which is on the same line.</summary>
    private void SkipEscape(ref int i)
    {
        if (_source[i] == '\\' && i + 1 < _source.Length && !IsLineEnd(_source[i + 1])) i++;
    }

    /// <summary>Goes from the prefix of a text to its content; null for what begins none, which it skips.</summary>
    private Text? Open(ref int i)
    {
        var text = new Text();
        var start = i;
        for (; i < _source.Length && _source[i] is '@' or '$'; i++)
        {
            if (_source[i] == '@') text.IsVerbatim = true;
            else text.Dollars++;
        }
        if (i == _source.Length || _source[i] != '"')
        {
            if (i == start) i++;
            return null;
        }
        // Three quotes begin a raw text, but @""" a verbatim one whose first character is a quote.
        var quotes = CountOf('"', i);
        text.Quotes = quotes >= 3 && !text.IsVerbatim ? quotes : 1;
        i += text.Quotes;
        return text;
    }

    private int CountOf(char c, int i)
    {
        var start = i;
        while (i < _source.Length && _source[i] == c) i++;
        return i - start;
    }

    private enum End
    {
        Closed,
        Hole,

        /// <summary>The line of a text that has only one, or the source, is over.</summary>
        Missing,
    }

    /// <summary>Goes on in the content of a text, to where it ends or a hole begins.</summary>
    private End ReadContent(Text text, ref int i)
    {
        while (i < _source.Length)
        {
            var c = _source[i];
            if (c == '"')
            {
                var quotes = CountOf('"', i);
                if (text.IsRaw)
                {
                    i += Math.Min(quotes, text.Quotes);
                    if (quotes >= text.Quotes) return End.Closed;
                }
                else if (text.IsVerbatim)
                {
                    // Two are a quote in the text.
                    i += quotes;
                    if (quotes % 2 == 1) return End.Closed;
                }
                else
                {
                    i++;
                    return End.Closed;
                }
            }
            else if (c == '{' && text.Dollars > 0)
            {
                var braces = CountOf('{', i);
                i += braces;
                // Two are a brace in the text; in a raw one, as many as there are dollars begin a hole.
                if (text.IsRaw ? braces >= text.Dollars : braces % 2 == 1) return End.Hole;
            }
            else if (text.IsOneLine && IsLineEnd(c))
            {
                return End.Missing;
            }
            else
            {
                if (text.IsOneLine) SkipEscape(ref i);
                i++;
            }
        }
        return End.Missing;
    }

    /// <summary>
    /// Skips an interpolated text, whose holes are code with texts of its own. When one of them is not closed it stays where it is.
    /// </summary>
    private bool SkipWithHoles(Text text, ref int i)
    {
        var start = i;
        // Each but the last is in a hole.
        var open = new Stack<Text>();
        open.Push(text);
        while (open.Count > 0)
        {
            text = open.Peek();
            if (text.InHole)
            {
                if (!ReadHole(text, ref i, out var inner)) break;
                if (inner is not null) open.Push(inner);
                else text.InHole = false;
                continue;
            }
            var end = ReadContent(text, ref i);
            if (end == End.Missing) break;
            if (end == End.Closed) open.Pop();
            else text.InHole = true;
        }
        if (open.Count == 0) return true;
        _patience -= i - start;
        i = start;
        return false;
    }

    /// <summary>
    /// Goes on in a hole, to its end or to the content of an interpolated text in it. False when it is seen that the hole is not closed.
    /// </summary>
    private bool ReadHole(Text text, ref int i, out Text? inner)
    {
        inner = null;
        while (i < _source.Length)
        {
            var c = _source[i];
            switch (c)
            {
                case '/' when SkipComment(ref i, out var closed):
                    if (!closed) return false;
                    break;
                case '\'':
                    if (!SkipCharacter(ref i)) return false;
                    break;
                case '"' or '@' or '$':
                    if (Open(ref i) is not { } found) break;
                    if (found.Dollars > 0)
                    {
                        inner = found;
                        return true;
                    }
                    if (ReadContent(found, ref i) != End.Closed) return false;
                    break;
                case '(' or '[' or '{':
                    text.Brackets++;
                    i++;
                    break;
                case ')' or ']' or '}' when text.Brackets > 0:
                    text.Brackets--;
                    i++;
                    break;
                case '}':
                    i += Math.Min(CountOf('}', i), text.IsRaw ? text.Dollars : 1);
                    return true;
                case ':' when text.Brackets == 0 && i + 1 < _source.Length && _source[i + 1] == ':':
                    i += 2;
                    break;
                case ':' when text.Brackets == 0:
                    if (!SkipFormat(text, ref i)) return false;
                    break;
                case ')' or ']' or ';' when text.Brackets == 0:
                    return false;
                default:
                    i++;
                    break;
            }
        }
        return false;
    }

    /// <summary>From the colon that ends the code of a hole to the brace that ends the hole. What is between is text again.</summary>
    private bool SkipFormat(Text text, ref int i)
    {
        for (; i < _source.Length; i++)
        {
            var c = _source[i];
            if (c == '}') return true;
            if (c == '"')
            {
                var quotes = CountOf('"', i);
                if (text.IsRaw ? quotes >= text.Quotes : !text.IsVerbatim || quotes % 2 == 1) return false;
                i += quotes - 1;
            }
            else if (text.IsOneLine)
            {
                if (IsLineEnd(c)) return false;
                SkipEscape(ref i);
            }
        }
        return false;
    }

    /// <summary>A text that is being read.</summary>
    private sealed class Text
    {
        public bool IsVerbatim;

        /// <summary>How many end it.</summary>
        public int Quotes;

        /// <summary>More than 0 when it is interpolated.</summary>
        public int Dollars;

        public bool InHole;

        /// <summary>How many are open in the hole.</summary>
        public int Brackets;

        public bool IsRaw => Quotes > 1;

        /// <summary>With escapes, and without line ends.</summary>
        public bool IsOneLine => !IsRaw && !IsVerbatim;
    }
}
