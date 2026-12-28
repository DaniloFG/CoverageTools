namespace CoverageTools.Core.Tests.Parsers;

/// <summary>Gives a text in pieces of at most <paramref name="size"/> characters, as a file does.</summary>
internal sealed class Pieces(string text, int size) : TextReader
{
    private int _at;

    public override int Read(char[] buffer, int index, int count)
    {
        var length = Math.Min(Math.Min(count, size), text.Length - _at);
        text.CopyTo(_at, buffer, index, length);
        _at += length;
        return length;
    }
}
