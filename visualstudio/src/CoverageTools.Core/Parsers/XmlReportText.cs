using System.Text;
using System.Xml;

namespace CoverageTools.Core.Parsers;

/// <summary>
/// The text of a report in XML, given to an <see cref="XmlReader"/> without what makes it stop at reports that are good enough. What comes
/// before the root element is left out, as the declaration, which may be about another encoding, and the document type have nothing to say.
/// An ampersand that begins none of the references of XML itself stands for itself: some tools write a folder such as <c>R&amp;D</c> with no
/// escape. So no entity is left to be replaced.
/// </summary>
internal sealed class XmlReportText : TextReader
{
    /// <summary>The most characters from the beginning of a tag to the next one: whoever reads keeps no more than that in memory.</summary>
    private const int MaxRun = 1024 * 1024;

    private const int MaxNameLength = 200;

    /// <summary>The longest reference worth a look: <c>#x10FFFF</c> has 8 characters, and there may be zeros before.</summary>
    private const int MaxReferenceLength = 10;

    private static readonly string[] _namedReferences = ["amp;", "lt;", "gt;", "quot;", "apos;"];

    private readonly ReportText _text;
    private int _lines;
    private int _columns;
    private int _run;
    private string _pending = "";
    private int _pendingAt;

    /// <summary>What ends the comment, the CDATA section or the processing instruction the text is in; null outside of them.</summary>
    private string? _end;

    /// <summary>Goes to the root element.</summary>
    public XmlReportText(ReportText text)
    {
        _text = text;
        RootName = FindRoot();
    }

    /// <summary>The name of the root element: null when the text ends before it does, and empty when the text is no XML.</summary>
    public string? RootName { get; }

    /// <summary>Opens the text, once. The places in its errors are those of the whole text.</summary>
    public XmlReader Open() => new XmlTextReader(this)
    {
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null,
        Namespaces = false,
        WhitespaceHandling = WhitespaceHandling.None,
    };

    public override int Read()
    {
        // Blanks in place of what was left out, so that errors tell the right place.
        if (_lines > 0)
        {
            _lines--;
            return '\n';
        }
        if (_columns > 0)
        {
            _columns--;
            return ' ';
        }
        if (_pendingAt < _pending.Length) return _pending[_pendingAt++];

        if (_end is not null) return ReadUpToEnd(_end);
        var next = _text.Read();
        if (next == '<')
        {
            _run = 0;
            _end = Pass("!--") ? "-->" : Pass("![CDATA[") ? "]]>" : Pass("?") ? "?>" : null;
        }
        else if (next == '&')
        {
            PassReference();
        }
        if (++_run > MaxRun) throw new NotCoverageReportException("Not a Cobertura report: a tag or a text in it is too long");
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

    private int ReadUpToEnd(string end)
    {
        if (_text.StartsWith(end))
        {
            Pass(end);
            _end = null;
            return _pending[_pendingAt++];
        }
        if (++_run > MaxRun) throw new NotCoverageReportException("Not a Cobertura report: a tag or a text in it is too long");
        var next = _text.Read();
        // Two hyphens in a comment are an error to XmlReader, and what a comment says is of no use.
        return end == "-->" && next >= 0 && !ReportText.IsBlank(next) ? ' ' : next;
    }

    /// <summary>Gives <paramref name="expected"/> next, as it is, if that is what comes.</summary>
    private bool Pass(string expected)
    {
        if (!_text.StartsWith(expected)) return false;
        Skip(expected.Length);
        Put(expected);
        return true;
    }

    private void PassReference()
    {
        foreach (var name in _namedReferences)
            if (Pass(name)) return;

        var isHexadecimal = _text.Peek(1) is 'x' or 'X';
        var first = isHexadecimal ? 2 : 1;
        var at = first;
        long code = 0;
        if (_text.Peek() == '#')
            for (; at < MaxReferenceLength && DigitOf(_text.Peek(at), isHexadecimal) is >= 0 and var digit; at++)
                code = code * (isHexadecimal ? 16 : 10) + digit;
        if (at == first || code > 0x10ffff || _text.Peek(at) != ';')
        {
            Put("amp;");
        }
        else if (isHexadecimal)
        {
            // XmlReader knows no capital X.
            Skip(2);
            Put("#x");
        }
    }

    private static int DigitOf(int c, bool isHexadecimal) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' when isHexadecimal => c - 'a' + 10,
        >= 'A' and <= 'F' when isHexadecimal => c - 'A' + 10,
        _ => -1,
    };

    private void Put(string pending)
    {
        _pending = pending;
        _pendingAt = 0;
    }

    private void Skip(int count)
    {
        for (; count > 0; count--) _text.Read();
    }

    private string? FindRoot()
    {
        for (;;)
        {
            while (ReportText.IsBlank(_text.Peek())) LeaveOut();
            if (_text.Peek() < 0) return null;
            if (_text.Peek() != '<') return "";
            if (_text.StartsWith("<?") || _text.StartsWith("<!"))
            {
                if (!LeaveOutMarkup()) return null;
                continue;
            }

            var name = new StringBuilder();
            for (var at = 1; name.Length < MaxNameLength; at++)
            {
                var next = _text.Peek(at);
                if (next < 0) return null;
                if (next is '/' or '>' || ReportText.IsBlank(next)) break;
                name.Append((char)next);
            }
            return name.ToString();
        }
    }

    /// <summary>Leaves out a processing instruction, a comment or a declaration. False when the text ends before it does.</summary>
    private bool LeaveOutMarkup()
    {
        if (_text.StartsWith("<?")) return LeaveOut("<?", "?>");
        if (_text.StartsWith("<!--")) return LeaveOut("<!--", "-->");

        LeaveOut();
        var brackets = 0;
        for (;;)
        {
            var next = _text.Peek();
            if (next == '<' && (_text.Peek(1) == '?' || _text.StartsWith("<!--")))
            {
                if (!LeaveOutMarkup()) return false;
                continue;
            }
            if (next is '"' or '\'')
            {
                var quote = ((char)next).ToString();
                if (!LeaveOut(quote, quote)) return false;
                continue;
            }
            if (!LeaveOut()) return false;
            if (next == '[') brackets++;
            else if (next == ']') brackets--;
            else if (next == '>' && brackets <= 0) return true;
        }
    }

    private bool LeaveOut(string start, string end)
    {
        for (var i = 0; i < start.Length; i++) LeaveOut();
        while (!_text.StartsWith(end))
            if (!LeaveOut()) return false;
        for (var i = 0; i < end.Length; i++) LeaveOut();
        return true;
    }

    private bool LeaveOut()
    {
        var next = _text.Read();
        if (next == '\n')
        {
            _lines++;
            _columns = 0;
        }
        else if (next >= 0)
        {
            _columns++;
        }
        return next >= 0;
    }
}
