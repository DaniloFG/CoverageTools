using CoverageTools.VisualStudio.Logic.Options;

namespace CoverageTools.Core.Tests.Logic.Options;

public class TextListConverterTests
{
    private readonly TextListConverter _converter = new();

    [Fact]
    public void A_list_is_written_as_in_the_settings_of_VS_Code()
    {
        Assert.Equal("""["**/bin/**", "**/obj/**"]""", _converter.ConvertToInvariantString(new[] { "**/bin/**", "**/obj/**" }));
        Assert.Equal("[]", _converter.ConvertToInvariantString(Array.Empty<string>()));
    }

    [Theory]
    [InlineData("a", "b")]
    [InlineData("São Paulo", "\"quoted\"", "back\\slash", "a, b", "[x]", "tab\t", "line\nbreak")]
    public void What_is_written_is_read_again(params string[] list)
    {
        Assert.True(_converter.CanConvertTo(typeof(string)) && _converter.CanConvertFrom(typeof(string)));
        Assert.Equal(list, _converter.ConvertFromInvariantString(_converter.ConvertToInvariantString(list)!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("[]")]
    public void Nothing_is_an_empty_list(string text) => Assert.Equal(Array.Empty<string>(), _converter.ConvertFromInvariantString(text));

    [Theory]
    [InlineData("**/bin/**")]
    [InlineData("""["a", 1]""")]
    [InlineData("""["a" """)]
    [InlineData("""{"a": "b"}""")]
    [InlineData("""["a"] ["b"]""")]
    public void Anything_else_is_refused_and_says_what_to_write(string text) =>
        Assert.Equal(
            """Write a list as ["first", "second"], or open it with the button to write one item in each line.""",
            // Not a FormatException: the page of Visual Studio keeps those to itself when it reads the options.
            Assert.Throws<ArgumentException>(() => _converter.ConvertFromInvariantString(text)).Message);
}
