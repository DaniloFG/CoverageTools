using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Model;

namespace CoverageTools.Core.Tests.Dotnet;

public class DotnetMarkupTests
{
    [Fact]
    public void Gives_the_elements_in_the_order_they_begin()
    {
        var elements = DotnetMarkup.ElementsOf("""
            <?xml version="1.0"?>
            <A x="1" y = '2'>
              <B>text &amp; &lt;more&gt;</B><C/><D z='a "quote"' />
            </A >
            <E></E>
            """);

        Assert.Equal(["A", "B", "C", "D", "E"], elements.Select(element => element.Name));
        Assert.Equal([null, "text & <more>", "", "", ""], elements.Select(element => element.Text));
        Assert.Equal([4, 2, 3, 4, 5], elements.Select(element => element.Next));
        Assert.Equal(("1", "2", null), (elements[0].Attribute("x"), elements[0].Attribute("y"), elements[0].Attribute("Y")));
        Assert.Equal("2", elements[0].Attribute("Y", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("a \"quote\"", elements[3].Attribute("z"));
    }

    [Theory]
    [InlineData("<A x='1'><B></A>", "A:1:2 B:null:2")]
    [InlineData("<A></B></A>", "A:null:1")]
    [InlineData("<A><A></A>", "A:null:2 A::2")]
    [InlineData("<A>one<!-- <B/> -->two</A>", "A:onetwo:1")]
    [InlineData("<A>one<!-- <B/>two</A>", "A:null:2 B::2")]
    [InlineData("<A><![CDATA[<B/> <!-- ]]></A><C/>", "A::1 C::2")]
    [InlineData("<A><![CDATA[<B/></A>", "A:null:2 B::2")]
    [InlineData("<!--><A/>--><B/>", "B::1")]
    [InlineData("a < b <A x>text</A> <1/> <>", "A:text:1")]
    [InlineData("<A x=1 y='2'/><B y=\"<C/>", "A:2:1 C::2")]
    [InlineData("<A x='1", "")]
    [InlineData("<A", "")]
    [InlineData("<", "")]
    [InlineData("</", "")]
    [InlineData("</A", "")]
    [InlineData("<A/", "")]
    [InlineData("<A/>/>", "A::1")]
    [InlineData("", "")]
    public void Makes_out_what_can_be_made_out(string text, string expected) =>
        Assert.Equal(expected, string.Join(" ", DotnetMarkup.ElementsOf(text).Select(element =>
            $"{element.Name}:{element.Attribute("y") ?? element.Attribute("x") ?? element.Text ?? "null"}:{element.Next}")));

    [Theory]
    [InlineData("<")]
    [InlineData("<a")]
    [InlineData("<a ")]
    [InlineData("<a x=\"")]
    [InlineData("<a x='\"")]
    [InlineData("<a x=\"1\" ")]
    [InlineData("<!--")]
    [InlineData("<![CDATA[")]
    [InlineData("<!--<![CDATA[")]
    [InlineData("<a>")]
    [InlineData("<a><b></a>")]
    [InlineData("<a></b>")]
    [InlineData("</a>")]
    [InlineData("&")]
    [InlineData("<a>&#")]
    [InlineData("<a x='&'>")]
    [InlineData("<PropertyGroup Condition=\"x\">")]
    [InlineData("<Import Project=\"GetPathOfFileAbove")]
    [InlineData("   \t\r\n")]
    public void Text_made_to_hurt_takes_no_longer_than_its_length_does(string part)
    {
        var text = SmallStack.Repeat(part);
        SmallStack.Run(() => DotnetMarkup.ElementsOf(text).Count);
        SmallStack.Run(() => DotnetMarkup.ElementsOf(part + new string(' ', SmallStack.Size) + part).Count);
        SmallStack.Run(() => DotnetMarkup.ElementsOf(new string(part[0], SmallStack.Size) + part).Count);
    }
}
