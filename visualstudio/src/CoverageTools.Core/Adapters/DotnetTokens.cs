using System.Globalization;
using System.Text;

namespace CoverageTools.Core.Adapters;

/// <summary>What a token of a C# source is.</summary>
internal enum DotnetTokenKind
{
    /// <summary>There is none: nothing was read yet, or everything was.</summary>
    None,

    /// <summary>A name, a keyword or a number.</summary>
    Word,

    /// <summary>A character of punctuation.</summary>
    Mark,

    /// <summary><c>#if</c>.</summary>
    If,

    /// <summary><c>#elif</c> or <c>#else</c>.</summary>
    Else,

    /// <summary><c>#endif</c>.</summary>
    EndIf,
}

/// <summary>
/// The tokens of a C# source, one at a time. What is no code is passed over: comments, characters, texts with all that is in the holes of the
/// interpolated ones, what an <c>#if false</c> leaves out, and the directives that are no conditions.
/// </summary>
/// <remarks>
/// The source may be of any version of the language, half written, or no C# at all. Reading it always ends, in a time that grows with its
/// length, and without a call for each level of nesting: Visual Studio gives a thread 1 MB of stack.
/// </remarks>
internal sealed class DotnetTokens(string source)
{
    private static readonly char[] LineEnds = ['\n', '\r', '\u0085', '\u2028', '\u2029'];

    private readonly string _source = source;

    /// <summary>Where the reading is.</summary>
    private int _at;

    /// <summary>Where the last word begins. While it is the token that was read, it ends where the reading is.</summary>
    private int _start;

    /// <summary>Whether that word has an escape or an invisible character in it.</summary>
    private bool _isDisguised;

    /// <summary>
    /// How much may still be read of interpolated texts in which a hole turns out not to be closed. These are read again, and so is what
    /// comes after them: a source made of nothing else would take a time that grows with the square of its length.
    /// </summary>
    private int _patience = source.Length;

    public DotnetTokenKind Kind { get; private set; }

    /// <summary>The character of a mark.</summary>
    public char Mark { get; private set; }

    /// <summary>A word as the language takes it: without the <c>@</c> before it, the escapes and the invisible characters.</summary>
    public string Word
    {
        get
        {
            if (!_isDisguised) return _source.Substring(_start, _at - _start);
            var word = new StringBuilder();
            for (var i = _start; i < _at;)
            {
                i += LengthOfNamePart(i, out var c);
                if (!IsInvisible(c)) word.Append(c);
            }
            return word.ToString();
        }
    }

    /// <summary>What separates words in C#. A byte order mark does too, unless it is inside one.</summary>
    public static bool IsBlank(char c) => char.IsWhiteSpace(c) || c == '\uFEFF';

    /// <summary>Whether the word is this keyword. One with an <c>@</c> before it, or with an escape in it, is a name.</summary>
    public bool Is(string keyword) =>
        _at - _start == keyword.Length && IsAt(_start, keyword) && (_start == 0 || _source[_start - 1] != '@');

    /// <summary>Goes on to the next token; false when there is none.</summary>
    public bool Read()
    {
        while (_at < _source.Length)
        {
            switch (_source[_at])
            {
                case <= ' ':
                    _at++;
                    break;
                case '#':
                    if (ReadDirective()) return true;
                    break;
                case '/' when SkipComment():
                    break;
                case '\'':
                    SkipCharacter();
                    break;
                case '"' or '@' or '$':
                    SkipText();
                    break;
                default:
                    if (ReadWord() || ReadMark()) return true;
                    break;
            }
        }
        Kind = DotnetTokenKind.None;
        return false;
    }

    private static bool IsLineEnd(char c) => c is '\n' or '\r' or '\u0085' or '\u2028' or '\u2029';

    /// <summary>Whether a character can be in a name. An invisible one can, and does not count.</summary>
    private static bool IsNamePart(char c)
    {
        if (c < 128) return c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_';
        return CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter
            or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
            or UnicodeCategory.LetterNumber or UnicodeCategory.DecimalDigitNumber
            or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.Format;
    }

    private static bool IsInvisible(char c) => c >= 128 && CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format;

    private bool IsAt(int i, string text) => string.CompareOrdinal(_source, i, text, 0, text.Length) == 0;

    private int EndOfLine(int i)
    {
        var end = _source.IndexOfAny(LineEnds, i);
        return end < 0 ? _source.Length : end;
    }

    /// <summary>Reads a word; false when none begins here. An invisible character begins none: a byte order mark can be before any.</summary>
    private bool ReadWord()
    {
        if (IsInvisible(_source[_at])) return false;
        _start = _at;
        _isDisguised = false;
        for (int length; (length = LengthOfNamePart(_at, out var c)) > 0; _at += length) _isDisguised |= length > 1 || IsInvisible(c);
        Kind = DotnetTokenKind.Word;
        return _at > _start;
    }

    /// <summary>
    /// The length of the character of a name that is here, 0 when there is none. It can be written as an escape: <c>\u0041</c> or
    /// <c>\U00000041</c>.
    /// </summary>
    private int LengthOfNamePart(int i, out char c)
    {
        c = i < _source.Length ? _source[i] : '\0';
        if (c != '\\') return IsNamePart(c) ? 1 : 0;
        var digits = IsAt(i, @"\u") ? i + 2 : IsAt(i, @"\U0000") ? i + 6 : _source.Length;
        if (digits + 4 > _source.Length) return 0;
        if (!ushort.TryParse(_source.Substring(digits, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code)) return 0;
        c = (char)code;
        return IsNamePart(c) ? digits + 4 - i : 0;
    }

    /// <summary>Reads a mark. Those of C# are all in ASCII: anything else is a blank, or in no code.</summary>
    private bool ReadMark()
    {
        Kind = DotnetTokenKind.Mark;
        Mark = _source[_at++];
        return Mark <= '~';
    }

    /// <summary>Reads the line of a directive, and passes over what it leaves out; false when it is no condition.</summary>
    private bool ReadDirective()
    {
        var word = DirectiveAt(ref _at);
        var leavesOut = word is "if" or "elif" && IsNeverMet(_at);
        _at = EndOfLine(_at);
        if (leavesOut) SkipLeftOut();
        switch (word)
        {
            case "if":
                Kind = DotnetTokenKind.If;
                return true;
            case "elif" or "else":
                Kind = DotnetTokenKind.Else;
                return true;
            case "endif":
                Kind = DotnetTokenKind.EndIf;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Goes past the word of the directive that a line has from here on, and gives it; "" when it has none.</summary>
    private string DirectiveAt(ref int i)
    {
        SkipOnLine(ref i);
        if (!IsAt(i, "#")) return "";
        i++;
        SkipOnLine(ref i);
        var start = i;
        while (i < _source.Length && _source[i] is >= 'a' and <= 'z') i++;
        return _source.Substring(start, i - start);
    }

    /// <summary>Goes past the blanks, and the brackets of one kind, that are here on the line.</summary>
    private void SkipOnLine(ref int i, char bracket = ' ')
    {
        while (i < _source.Length && !IsLineEnd(_source[i]) && (IsBlank(_source[i]) || _source[i] == bracket)) i++;
    }

    /// <summary>Whether the condition that is here is <c>false</c>, which no symbol changes.</summary>
    private bool IsNeverMet(int i)
    {
        SkipOnLine(ref i, '(');
        if (!IsAt(i, "false")) return false;
        i += "false".Length;
        SkipOnLine(ref i, ')');
        return i == EndOfLine(i) || IsAt(i, "//");
    }

    /// <summary>Goes to the directive that ends what a condition leaves out. What that is does not have to be code.</summary>
    private void SkipLeftOut()
    {
        for (var nested = 0; _at < _source.Length; _at = Math.Min(EndOfLine(_at) + 1, _source.Length))
        {
            var i = _at;
            var word = DirectiveAt(ref i);
            if (nested == 0 && word is "elif" or "else" or "endif") return;
            if (word == "if") nested++;
            else if (word == "endif") nested--;
        }
    }

    /// <summary>Skips a comment that begins here, to the end of the source when it is not closed; false when none does.</summary>
    private bool SkipComment()
    {
        if (IsAt(_at, "//"))
        {
            _at = EndOfLine(_at);
            return true;
        }
        if (!IsAt(_at, "/*")) return false;
        var end = _source.IndexOf("*/", _at + 2, StringComparison.Ordinal);
        _at = end < 0 ? _source.Length : end + 2;
        return true;
    }

    /// <summary>Skips a character; false when it is not closed, and ends with its line.</summary>
    private bool SkipCharacter()
    {
        _at++;
        while (_at < _source.Length && !IsLineEnd(_source[_at]))
        {
            var closes = _source[_at] == '\'';
            SkipOne(hasEscapes: true);
            if (closes) return true;
        }
        return false;
    }

    /// <summary>Skips what is here of a text: a character, or a backslash with what it escapes, be it the end of the line.</summary>
    private void SkipOne(bool hasEscapes) => _at = Math.Min(_at + (hasEscapes && _source[_at] == '\\' ? 2 : 1), _source.Length);

    /// <summary>Skips a text that begins here; otherwise only the signs that could have been before one.</summary>
    private void SkipText()
    {
        if (Open() is not { } text) return;
        if (text.Dollars > 0 && _patience > 0 && SkipWithHoles(text)) return;
        // Without holes it ends at the first quote that can end it, or with its line.
        text.Dollars = 0;
        ReadContent(text);
    }

    /// <summary>Goes past the signs that are here and, when they are those of a text, to its content; null when they are not.</summary>
    private Text? Open()
    {
        var text = new Text();
        for (; _at < _source.Length && _source[_at] is '@' or '$'; _at++)
        {
            if (_source[_at] == '@') text.IsVerbatim = true;
            else text.Dollars++;
        }
        var quotes = CountOf('"');
        if (quotes == 0) return null;
        // Three quotes begin a raw text, but @""" a verbatim one whose first character is a quote.
        text.Quotes = quotes >= 3 && !text.IsVerbatim ? quotes : 1;
        _at += text.Quotes;
        // A raw text can only have more lines than that of its first quotes when nothing else is on that.
        var next = _at;
        SkipOnLine(ref next);
        text.IsOneLine = text.HasEscapes || (text.IsRaw && next < _source.Length && !IsLineEnd(_source[next]));
        return text;
    }

    /// <summary>How many times a character is here in a row.</summary>
    private int CountOf(char c)
    {
        var i = _at;
        while (i < _source.Length && _source[i] == c) i++;
        return i - _at;
    }

    private enum End
    {
        Closed,
        Hole,

        /// <summary>The line of a text that has only one, or the source, is over.</summary>
        Missing,
    }

    /// <summary>Goes on in the content of a text, to where it ends or a hole begins.</summary>
    private End ReadContent(Text text)
    {
        while (_at < _source.Length)
        {
            var c = _source[_at];
            if (c == '"')
            {
                if (SkipQuotes(text)) return End.Closed;
            }
            else if (c == '{' && text.Dollars > 0)
            {
                var braces = CountOf('{');
                _at += braces;
                // Two are a brace in the text; in a raw one, as many as there are dollars begin a hole.
                if (text.IsRaw ? braces >= text.Dollars : braces % 2 == 1) return End.Hole;
            }
            else if (text.IsOneLine && IsLineEnd(c))
            {
                return End.Missing;
            }
            else
            {
                SkipOne(text.HasEscapes);
            }
        }
        return End.Missing;
    }

    /// <summary>Skips the quotes that are here in a text. Whether they end it.</summary>
    private bool SkipQuotes(Text text)
    {
        // Two are a quote in a verbatim text, and in one with escapes never together. Fewer than began a raw one are quotes in it, and more than
        // those end it too, though that is an error.
        var quotes = CountOf('"');
        _at += quotes;
        return text.IsRaw ? quotes >= text.Quotes : quotes % 2 == 1;
    }

    /// <summary>
    /// Skips an interpolated text, whose holes are code with texts of its own. When one of them is not closed it stays where it is.
    /// </summary>
    private bool SkipWithHoles(Text text)
    {
        var start = _at;
        // Each but the last is in a hole.
        var open = new Stack<Text>();
        open.Push(text);
        while (open.Count > 0)
        {
            text = open.Peek();
            if (text.InHole)
            {
                if (!ReadHole(text, out var inner)) break;
                if (inner is not null) open.Push(inner);
                else text.InHole = false;
                continue;
            }
            var end = ReadContent(text);
            if (end == End.Missing) break;
            if (end == End.Closed) open.Pop();
            else text.InHole = true;
        }
        if (open.Count == 0) return true;
        _patience -= _at - start;
        _at = start;
        return false;
    }

    /// <summary>
    /// Goes on in a hole, to its end or to the content of an interpolated text in it. False when it is seen that the hole is not closed.
    /// </summary>
    private bool ReadHole(Text text, out Text? inner)
    {
        inner = null;
        while (_at < _source.Length)
        {
            switch (_source[_at])
            {
                case '/' when SkipComment():
                    break;
                case '\'':
                    if (!SkipCharacter()) return false;
                    break;
                case '"' or '@' or '$':
                    if (Open() is not { } found) break;
                    if (found.Dollars > 0)
                    {
                        inner = found;
                        return true;
                    }
                    if (ReadContent(found) != End.Closed) return false;
                    break;
                case '(' or '[' or '{':
                    text.Brackets++;
                    _at++;
                    break;
                case ')' or ']' or '}' when text.Brackets > 0:
                    text.Brackets--;
                    _at++;
                    break;
                case '}':
                    // Of the braces that end a hole of a raw text the others are like text.
                    _at++;
                    return true;
                case ':' when text.Brackets == 0:
                    if (!SkipFormat(text)) return false;
                    break;
                case ')' or ']' or ';' when text.Brackets == 0:
                    return false;
                default:
                    _at++;
                    break;
            }
        }
        return false;
    }

    /// <summary>From the colon that ends the code of a hole to the brace that ends the hole. What is between is text again.</summary>
    private bool SkipFormat(Text text)
    {
        while (_at < _source.Length)
        {
            var c = _source[_at];
            if (c == '}') return true;
            if (text.HasEscapes && IsLineEnd(c)) return false;
            if (c != '"') SkipOne(text.HasEscapes);
            // No quote can be alone here, unless this is no format: the brackets around "x ? "a" : "b"" were forgotten.
            else if (SkipQuotes(text) && ReadContent(new Text { Quotes = 1, IsOneLine = true }) != End.Closed) return false;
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

        /// <summary>Whether it ends with its line, closed or not. A hole in it can go on for more lines.</summary>
        public bool IsOneLine;

        public bool IsRaw => Quotes > 1;

        public bool HasEscapes => !IsRaw && !IsVerbatim;
    }
}
