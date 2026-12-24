namespace CoverageTools.Core.Parsers;

/// <summary>The text of a report, read as it is taken, so that a big one never is in memory as a whole. A byte order mark is left out.</summary>
/// <remarks>One thread at a time. The token is asked before each piece is read: whoever reads from here stops when it says so.</remarks>
internal sealed class ReportText
{
    private const int MaxLineLength = 1024 * 1024;

    private readonly TextReader _source;
    private readonly CancellationToken _cancellationToken;
    private char[] _buffer = new char[16 * 1024];
    private int _start;
    private int _end;

    public ReportText(TextReader source, CancellationToken cancellationToken)
    {
        _source = source;
        _cancellationToken = cancellationToken;
        if (Peek() == '\ufeff') _start++;
    }

    /// <summary>Whether a character is blank to JSON and XML. The end of the text is not.</summary>
    public static bool IsBlank(int c) => c is ' ' or '\t' or '\n' or '\r';

    /// <summary>The next character, which is taken; -1 at the end.</summary>
    public int Read() => _start < _end || Fill() ? _buffer[_start++] : -1;

    /// <summary>A character that is still to come, which stays; -1 beyond the end.</summary>
    public int Peek(int offset = 0)
    {
        while (_end - _start <= offset)
            if (!Fill()) return -1;
        return _buffer[_start + offset];
    }

    /// <summary>Whether <paramref name="text"/> comes next, or after <paramref name="offset"/> characters.</summary>
    public bool StartsWith(string text, int offset = 0)
    {
        for (var i = 0; i < text.Length; i++)
            if (Peek(offset + i) != text[i]) return false;
        return true;
    }

    /// <summary>
    /// The next line, without the line feed it ends in and a carriage return before that; null at the end. One that goes on and on, as in a file that
    /// is no text, comes in pieces.
    /// </summary>
    public string? ReadLine()
    {
        var length = 0;
        do
        {
            var end = Array.IndexOf(_buffer, '\n', _start + length, _end - _start - length);
            if (end >= 0) return TakeLine(end - _start, 1);
            length = _end - _start;
        }
        while (length < MaxLineLength && Fill());
        return length > 0 ? TakeLine(length, 0) : null;
    }

    /// <summary>
    /// Goes to the first line that is not blank, which stays as it is, with at least one of the blanks it begins with. False when there is
    /// no such line.
    /// </summary>
    public bool SkipBlankLines()
    {
        do
        {
            for (var i = _start; i < _end; i++)
            {
                if (!IsBlank(_buffer[i])) return true;
                if (_buffer[i] == '\n') _start = i + 1;
            }
            if (_start < _end) _start = _end - 1;
        }
        while (Fill());
        return false;
    }

    private string TakeLine(int length, int lineFeed)
    {
        var start = _start;
        _start += length + lineFeed;
        if (length > 0 && _buffer[start + length - 1] == '\r') length--;
        return new string(_buffer, start, length);
    }

    /// <summary>Reads more, after what is there. False at the end.</summary>
    private bool Fill()
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (_start > 0)
        {
            Array.Copy(_buffer, _start, _buffer, 0, _end - _start);
            _end -= _start;
            _start = 0;
        }
        if (_end == _buffer.Length) Array.Resize(ref _buffer, 2 * _buffer.Length);
        var read = _source.Read(_buffer, _end, _buffer.Length - _end);
        _end += read;
        return read > 0;
    }
}
