using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Shared;

/// <summary>Each text was given to <c>JSON.parse</c> of Node 22, which takes or refuses it as said here.</summary>
public class StrictJsonTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData(" [ 1 , {\"a\" : [ ] } ]\r\n\t")]
    [InlineData("\"text\"")]
    [InlineData("null")]
    [InlineData("[true,false,null]")]
    [InlineData("[0,-0,-1.5,10,1e3,1E+3,1.25e-2]")]
    [InlineData("[\"\\u00e9\\\"\\\\\\/\\b\\f\\n\\r\\t\"]")]
    [InlineData("[\"\u2028 \u007f\"]")]
    [InlineData("{\"\":{\"a\":1,\"b\":[[],[2]]},\"c\":\"\"}")]
    public void Takes_JSON(string text) => Assert.NotNull(StrictJson.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("{")]
    [InlineData("[1")]
    [InlineData("[1,")]
    [InlineData("{\"a\":1")]
    [InlineData("{\"a\"")]
    [InlineData("\"abc")]
    [InlineData("[1,]")]
    [InlineData("{\"a\":1,}")]
    [InlineData("[,1]")]
    [InlineData("[1 2]")]
    [InlineData("{\"a\" 1}")]
    [InlineData("{a:1}")]
    [InlineData("{'a':1}")]
    [InlineData("{1:1}")]
    [InlineData("['a']")]
    [InlineData("[1}")]
    [InlineData("{} {}")]
    [InlineData("{}x")]
    [InlineData("]")]
    [InlineData("[1] // comment")]
    [InlineData("/* comment */ {}")]
    [InlineData("NaN")]
    [InlineData("[Infinity]")]
    [InlineData("undefined")]
    [InlineData("tru")]
    [InlineData("nullx")]
    [InlineData("True")]
    [InlineData("01")]
    [InlineData("+1")]
    [InlineData(".5")]
    [InlineData("1.")]
    [InlineData("1e")]
    [InlineData("0x10")]
    [InlineData("-")]
    [InlineData("\"\\x\"")]
    [InlineData("\"\\u12g4\"")]
    [InlineData("\"a\nb\"")]
    [InlineData("\"a\tb\"")]
    [InlineData("\uFEFF{}")]
    [InlineData("\u00a0{}")]
    [InlineData("[\0]")]
    public void Refuses_what_is_not(string text) => Assert.Throws<JsonReaderException>(() => StrictJson.Parse(text));

    [Fact]
    public void Leaves_texts_as_they_are_and_keeps_the_last_of_two_members()
    {
        var value = (JObject)StrictJson.Parse("{\"when\":\"2026-01-02T03:04:05Z\",\"a\":1,\"a\":2}");

        Assert.Equal(JTokenType.String, value["when"]!.Type);
        Assert.Equal("2026-01-02T03:04:05Z", (string?)value["when"]);
        Assert.Equal(2, (int)value["a"]!);
    }

    [Fact]
    public void Says_where_the_text_goes_wrong()
    {
        Assert.Equal("Unexpected character ',' at position 3.", Assert.Throws<JsonReaderException>(() => StrictJson.Parse("[1,,2]")).Message);
        Assert.Equal("Unexpected end of the text.", Assert.Throws<JsonReaderException>(() => StrictJson.Parse("[1,")).Message);
    }

    [Fact]
    public void A_text_nested_without_end_is_refused_and_does_not_exhaust_the_stack() =>
        Assert.Throws<JsonReaderException>(() => StrictJson.Parse(new string('[', 200_000) + new string(']', 200_000)));

    [Fact]
    public void Opens_a_checked_text_for_reading_member_by_member()
    {
        using var reader = StrictJson.Open("{\"a\":[1,2]}");
        var tokens = new List<JsonToken>();
        while (reader.Read()) tokens.Add(reader.TokenType);

        Assert.Equal(
            [
                JsonToken.StartObject, JsonToken.PropertyName,
                JsonToken.StartArray, JsonToken.Integer, JsonToken.Integer, JsonToken.EndArray,
                JsonToken.EndObject,
            ],
            tokens);
        Assert.Throws<JsonReaderException>(() => StrictJson.Open("{\"a\":[1,2]"));
    }
}
