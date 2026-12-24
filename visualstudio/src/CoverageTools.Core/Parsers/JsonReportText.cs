using Newtonsoft.Json;

namespace CoverageTools.Core.Parsers;

/// <summary>
/// The text of a report in JSON, checked while it goes by on its way to a <see cref="JsonTextReader"/>. That one also takes comments, single quotes,
/// names without quotes, a comma too many and a text that ends before it should, which is what a report that is still being written looks like.
/// </summary>
/// <remarks>The grammar is that of RFC 8259, as in <see cref="StrictJson"/>, which has to be given the whole text.</remarks>
internal sealed class JsonReportText(ReportText text) : TextReader
{
    /// <summary>A report has a depth of 6, and the source maps in it do not add much.</summary>
    private const int MaxDepth = 64;

    private State _state;
    private int _depth;

    /// <summary>One bit for each object or list that is open, the innermost last: 1 for an object.</summary>
    private ulong _objects;

    private bool _isName;

    /// <summary>What has to follow in the middle of a word, and the place in it.</summary>
    private string _word = "";
    private int _wordAt;

    /// <summary>How many digits of a character's code are to come.</summary>
    private int _codeLeft;

    private long _position;

    /// <summary>Where in the grammar the text is.</summary>
    private enum State
    {
        Value,
        ValueOrEnd,
        Name,
        NameOrEnd,
        Colon,
        AfterValue,
        Text,
        Escape,
        Code,
        Word,
        Minus,
        Zero,
        Whole,
        Point,
        Fraction,
        Exponent,
        ExponentSign,
        ExponentDigits,
    }

    private bool IsInObject => (_objects & 1) != 0;

    /// <exception cref="ReportParseException">Thrown while it is read, where the text stops being JSON.</exception>
    /// <exception cref="NotCoverageReportException">Thrown while it is read, where the depth is more than a report has.</exception>
    public JsonTextReader Open() => new(this) { DateParseHandling = DateParseHandling.None, MaxDepth = MaxDepth };

    public override int Read()
    {
        var next = text.Read();
        // Most of a report is in texts: those characters are not looked at any closer.
        if (_state != State.Text || next < ' ' || next is '"' or '\\') _state = After(next);
        _position++;
        return next;
    }

    public override int Read(char[] buffer, int index, int count)
    {
        for (var read = 0; read < count; read++)
        {
            var next = Read();
            if (next < 0) return read;
            buffer[index + read] = (char)next;
        }
        return count;
    }

    /// <summary>The state after a character, or after the end of the text, which is -1.</summary>
    private State After(int next)
    {
        switch (_state)
        {
            case State.Text:
                return next switch
                {
                    '"' => _isName ? State.Colon : State.AfterValue,
                    '\\' => State.Escape,
                    _ => throw Unexpected(next),
                };
            case State.Escape:
                _codeLeft = 4;
                return next switch
                {
                    'u' => State.Code,
                    '"' or '\\' or '/' or 'b' or 'f' or 'n' or 'r' or 't' => State.Text,
                    _ => throw Unexpected(next),
                };
            case State.Code:
                if (next is not ((>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F'))) throw Unexpected(next);
                return --_codeLeft > 0 ? State.Code : State.Text;
            case State.Word:
                if (next != _word[_wordAt++]) throw Unexpected(next);
                return _wordAt < _word.Length ? State.Word : State.AfterValue;
            case State.Minus:
                return next == '0' ? State.Zero : ReportNumbers.IsDigit(next) ? State.Whole : throw Unexpected(next);
            case State.Whole when ReportNumbers.IsDigit(next):
                return State.Whole;
            case State.Zero or State.Whole when next == '.':
                return State.Point;
            case State.Point:
                return ReportNumbers.IsDigit(next) ? State.Fraction : throw Unexpected(next);
            case State.Fraction when ReportNumbers.IsDigit(next):
                return State.Fraction;
            case State.Zero or State.Whole or State.Fraction when next is 'e' or 'E':
                return State.Exponent;
            case State.Exponent when next is '+' or '-':
                return State.ExponentSign;
            case State.Exponent or State.ExponentSign:
                return ReportNumbers.IsDigit(next) ? State.ExponentDigits : throw Unexpected(next);
            case State.ExponentDigits when ReportNumbers.IsDigit(next):
                return State.ExponentDigits;
            case State.Zero or State.Whole or State.Fraction or State.ExponentDigits:
                // Only what comes after a number ends it.
                _state = State.AfterValue;
                return After(next);
        }

        if (ReportText.IsBlank(next)) return _state;
        switch (_state)
        {
            case State.ValueOrEnd when next == ']':
            case State.NameOrEnd when next == '}':
            case State.AfterValue when _depth > 0 && next == (IsInObject ? '}' : ']'):
                _depth--;
                _objects >>= 1;
                return State.AfterValue;
            case State.AfterValue when _depth > 0 && next == ',':
                return IsInObject ? State.Name : State.Value;
            case State.AfterValue when _depth == 0 && next < 0:
                return State.AfterValue;
            case State.Colon when next == ':':
                return State.Value;
            case State.Name or State.NameOrEnd when next == '"':
                _isName = true;
                return State.Text;
            case State.Value or State.ValueOrEnd:
                return Begin(next);
            default:
                throw Unexpected(next);
        }
    }

    private State Begin(int next)
    {
        switch (next)
        {
            case '{' or '[':
                if (_depth == MaxDepth) throw new NotCoverageReportException("Not an Istanbul report: its values are nested too deep");
                _depth++;
                _objects = (_objects << 1) | (next == '{' ? 1UL : 0);
                return next == '{' ? State.NameOrEnd : State.ValueOrEnd;
            case '"':
                _isName = false;
                return State.Text;
            case 't' or 'f' or 'n':
                _word = next switch { 't' => "true", 'f' => "false", _ => "null" };
                _wordAt = 1;
                return State.Word;
            case '-':
                return State.Minus;
            case '0':
                return State.Zero;
            default:
                return ReportNumbers.IsDigit(next) ? State.Whole : throw Unexpected(next);
        }
    }

    private ReportParseException Unexpected(int next) => new("Malformed or truncated JSON: " + next switch
    {
        < 0 => "Unexpected end of the text.",
        < ' ' => $"Unexpected character U+{next:X4} at position {_position}.",
        _ => $"Unexpected character '{(char)next}' at position {_position}.",
    });
}
