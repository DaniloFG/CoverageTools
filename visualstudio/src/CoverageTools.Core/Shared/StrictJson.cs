using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core;

/// <summary>
/// JSON as JavaScript's <c>JSON.parse</c> takes it. The reader of Newtonsoft also takes comments, single quotes, names without quotes, a comma too many,
/// <c>NaN</c> and texts cut off in the middle of a list, and makes dates of texts that look like one.
/// </summary>
/// <remarks>Stateless; any thread.</remarks>
public static class StrictJson
{
    /// <summary>The value of a text; of two members with the same name, the last one.</summary>
    /// <exception cref="JsonReaderException">The text is not JSON, or is nested more than 64 levels deep.</exception>
    public static JToken Parse(string text)
    {
        using var reader = Open(text);
        return JToken.ReadFrom(reader);
    }

    /// <summary>A reader for a text that is too big to be held as a tree. The text has been checked to its end.</summary>
    /// <exception cref="JsonReaderException">The text is not JSON.</exception>
    public static JsonTextReader Open(string text)
    {
        new Checker(text).Check();
        return new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, MaxDepth = 64 };
    }

    /// <summary>Walks over a text once, by the grammar of RFC 8259.</summary>
    private sealed class Checker(string text)
    {
        private int _at;

        public void Check()
        {
            // What ends each object and list that is open.
            var ends = new Stack<char>();
            while (true)
            {
                if (OpensMembers(ends)) continue;
                while (true)
                {
                    SkipBlanks();
                    if (ends.Count == 0)
                    {
                        if (_at < text.Length) throw Unexpected();
                        return;
                    }
                    if (!Take(ends.Peek())) break;
                    ends.Pop();
                }
                Expect(',');
                if (ends.Peek() == '}') ReadName();
            }
        }

        /// <summary>Reads a value, up to the first member of an object or list that has any: then the answer is true.</summary>
        private bool OpensMembers(Stack<char> ends)
        {
            SkipBlanks();
            if (Take('{'))
            {
                SkipBlanks();
                if (Take('}')) return false;
                ends.Push('}');
                ReadName();
                return true;
            }
            if (Take('['))
            {
                SkipBlanks();
                if (Take(']')) return false;
                ends.Push(']');
                return true;
            }
            switch (Next)
            {
                case '"': ReadText(); break;
                case 't': ReadWord("true"); break;
                case 'f': ReadWord("false"); break;
                case 'n': ReadWord("null"); break;
                default: ReadNumber(); break;
            }
            return false;
        }

        private void ReadName()
        {
            SkipBlanks();
            ReadText();
            SkipBlanks();
            Expect(':');
        }

        private void ReadText()
        {
            Expect('"');
            while (!Take('"'))
            {
                if (Next < ' ') throw Unexpected();
                if (!Take('\\'))
                {
                    _at++;
                    continue;
                }
                if (Take('u'))
                {
                    for (var i = 0; i < 4; i++)
                    {
                        if (Next is not ((>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F'))) throw Unexpected();
                        _at++;
                    }
                    continue;
                }
                if (Next is not ('"' or '\\' or '/' or 'b' or 'f' or 'n' or 'r' or 't')) throw Unexpected();
                _at++;
            }
        }

        private void ReadWord(string word)
        {
            foreach (var letter in word) Expect(letter);
        }

        private void ReadNumber()
        {
            Take('-');
            if (!Take('0')) ReadDigits();
            if (Take('.')) ReadDigits();
            if (Take('e') || Take('E'))
            {
                if (!Take('+')) Take('-');
                ReadDigits();
            }
        }

        private void ReadDigits()
        {
            var start = _at;
            while (Next is >= '0' and <= '9') _at++;
            if (_at == start) throw Unexpected();
        }

        private void SkipBlanks()
        {
            while (_at < text.Length && text[_at] is ' ' or '\t' or '\n' or '\r') _at++;
        }

        /// <summary>The next character; '\0', which no value has, at the end.</summary>
        private char Next => _at < text.Length ? text[_at] : '\0';

        private bool Take(char c)
        {
            if (Next != c) return false;
            _at++;
            return true;
        }

        private void Expect(char c)
        {
            if (!Take(c)) throw Unexpected();
        }

        private JsonReaderException Unexpected() => new(
            _at < text.Length ? $"Unexpected character '{text[_at]}' at position {_at}." : "Unexpected end of the text.");
    }
}
