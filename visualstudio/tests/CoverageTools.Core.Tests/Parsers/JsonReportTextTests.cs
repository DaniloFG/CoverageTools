using System.Text;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Model;
using Newtonsoft.Json;

namespace CoverageTools.Core.Tests.Parsers;

public class JsonReportTextTests
{
    private const string Sample = """
        {"/w/a \"b\"\\\/\b\f\n\r\t\u00e9\uD83D\uDE00.ts": {"path": "", "x": [], "y": {}, "z": [[1], {"a": null}, true, false]},
         "n": [0, -0, 12, -3.25, 1e3, 1E+3, 0.5e-10, 9007199254740993] }
        """;

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(100_000)]
    public void What_is_JSON_goes_through_as_it_is(int piece)
    {
        foreach (var json in new[] { Sample, "0", " \t\r\n-1.5e+9\n", "\"\"", "null", "true ", "false", "[[[]]]", "{}" })
            Assert.Equal(json, new JsonReportText(new ReportText(new Pieces(json, piece), CancellationToken.None)).ReadToEnd());
    }

    [Theory]
    [InlineData("", "Unexpected end of the text.")]
    [InlineData(" ", "Unexpected end of the text.")]
    [InlineData("{\"a\":1", "Unexpected end of the text.")]
    [InlineData("-", "Unexpected end of the text.")]
    [InlineData("tru", "Unexpected end of the text.")]
    [InlineData("\"a", "Unexpected end of the text.")]
    [InlineData("[1,]", "Unexpected character ']' at position 3.")]
    [InlineData("{\"a\":1,}", "Unexpected character '}' at position 7.")]
    [InlineData("{,}", "Unexpected character ',' at position 1.")]
    [InlineData("[1 2]", "Unexpected character '2' at position 3.")]
    [InlineData("[1}", "Unexpected character '}' at position 2.")]
    [InlineData("{\"a\":1]", "Unexpected character ']' at position 6.")]
    [InlineData("{\"a\" 1}", "Unexpected character '1' at position 5.")]
    [InlineData("{a:1}", "Unexpected character 'a' at position 1.")]
    [InlineData("{'a':1}", "Unexpected character ''' at position 1.")]
    [InlineData("{} // done", "Unexpected character '/' at position 3.")]
    [InlineData("/* a */ {}", "Unexpected character '/' at position 0.")]
    [InlineData("1,2", "Unexpected character ',' at position 1.")]
    [InlineData("[01]", "Unexpected character '1' at position 2.")]
    [InlineData("[+1]", "Unexpected character '+' at position 1.")]
    [InlineData("[.5]", "Unexpected character '.' at position 1.")]
    [InlineData("[5.]", "Unexpected character ']' at position 3.")]
    [InlineData("[5.e1]", "Unexpected character 'e' at position 3.")]
    [InlineData("[1e]", "Unexpected character ']' at position 3.")]
    [InlineData("[1e+]", "Unexpected character ']' at position 4.")]
    [InlineData("[- 1]", "Unexpected character ' ' at position 2.")]
    [InlineData("[0x10]", "Unexpected character 'x' at position 2.")]
    [InlineData("[NaN]", "Unexpected character 'N' at position 1.")]
    [InlineData("[nul]", "Unexpected character ']' at position 4.")]
    [InlineData("[True]", "Unexpected character 'T' at position 1.")]
    [InlineData("[undefined]", "Unexpected character 'u' at position 1.")]
    [InlineData("\"a\nb\"", "Unexpected character U+000A at position 2.")]
    [InlineData("\"\\x\"", "Unexpected character 'x' at position 2.")]
    [InlineData("\"\\u12 4\"", "Unexpected character ' ' at position 5.")]
    [InlineData("\"\\u12\"", "Unexpected character '\"' at position 5.")]
    [InlineData("[1]\0", "Unexpected character U+0000 at position 3.")]
    [InlineData("\u00a0{}", "Unexpected character '\u00a0' at position 0.")]
    public void What_is_not_JSON_is_an_error_that_says_where(string text, string expected) =>
        Assert.Equal("Malformed or truncated JSON: " + expected, Assert.Throws<ReportParseException>(() => Of(text).ReadToEnd()).Message);

    /// <summary>The engine has one more check of JSON, for texts that are small: both say the same of any text.</summary>
    [Fact]
    public void Is_as_strict_as_StrictJson()
    {
        var random = new Random(7);
        const string Pieces = "{}[],:\"\\0123456789.eE+-truefalsnu/ \n'x";
        var agreed = 0;
        for (var i = 0; i < 4_000; i++)
        {
            var text = new StringBuilder(i % 2 == 0 ? Sample : """[{"a":[-1.5e3,true,null,"\u0041"]},0]""");
            for (var changes = random.Next(1, 4); changes > 0; changes--)
            {
                var at = random.Next(text.Length);
                switch (random.Next(3))
                {
                    case 0: text.Remove(at, 1); break;
                    case 1: text.Insert(at, Pieces[random.Next(Pieces.Length)]); break;
                    default: text[at] = Pieces[random.Next(Pieces.Length)]; break;
                }
            }
            var json = text.ToString();
            var expected = Record.Exception(() => StrictJson.Open(json).Close()) is null;
            Assert.True(expected == (Record.Exception(() => Of(json).ReadToEnd()) is null), json);
            if (expected) agreed++;
        }
        Assert.InRange(agreed, 200, 3_800);
    }

    [Fact]
    public void Values_nested_too_deep_are_no_report()
    {
        string Nested(int depth) => string.Concat(Enumerable.Repeat("[{\"a\":", depth / 2)) + "1" + string.Concat(Enumerable.Repeat("}]", depth / 2));

        using var deep = Of(Nested(64)).Open();
        while (deep.Read()) { }
        Assert.Throws<NotCoverageReportException>(() => Of(Nested(66)).ReadToEnd());
        Assert.IsType<NotCoverageReportException>(SmallStack.Run(() => Record.Exception(() => Of(SmallStack.Repeat("[")).ReadToEnd())));
    }

    [Fact]
    public void Texts_that_read_as_dates_stay_texts()
    {
        using var json = Of("""["2020-01-01T00:00:00Z","/Date(1)/"]""").Open();
        json.Read();
        Assert.Equal("2020-01-01T00:00:00Z", Assert.IsType<string>(json.Read() ? json.Value : null));
        Assert.Equal("/Date(1)/", Assert.IsType<string>(json.Read() ? json.Value : null));
        Assert.True(json.Read() && json.TokenType == JsonToken.EndArray && !json.Read());
    }

    private static JsonReportText Of(string text) => new(new ReportText(new StringReader(text), CancellationToken.None));
}
