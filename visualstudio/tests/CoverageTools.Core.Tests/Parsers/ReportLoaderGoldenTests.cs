using System.Text;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Parsers;

public sealed class ReportLoaderGoldenTests : IDisposable
{
    private const string File = "parsers.json";

    private readonly TemporaryFolder _folder = new();

    public static TheoryData<string> Cases => Golden.Names(File, "load");

    public void Dispose() => _folder.Dispose();

    [Theory]
    [MemberData(nameof(Cases))]
    public void Loads_as_expected(string name)
    {
        var @case = Golden.Case(File, "load", name);
        var path = _folder.At((string)@case["file"]!);
        _folder.Write("src/a.js", "");
        if (@case["text"] is { } text)
        {
            var encoding = EncodingOf((string?)@case["encoding"]);
            _folder.Write((string)@case["file"]!, [.. encoding.GetPreamble(), .. encoding.GetBytes(Golden.Text(text))]);
        }

        ParserCases.CheckGolden(@case["expected"]!, () => new ReportLoader().Load(path, [_folder.Path]), _folder.Path);
    }

    private static Encoding EncodingOf(string? name) => name switch
    {
        null or "utf-8" => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        "utf-8-bom" => new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
        "utf-16le" => new UnicodeEncoding(bigEndian: false, byteOrderMark: true),
        "utf-16be" => new UnicodeEncoding(bigEndian: true, byteOrderMark: true),
        _ => throw new InvalidOperationException($"No such encoding: {name}"),
    };
}
