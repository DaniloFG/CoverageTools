using System.Globalization;
using System.Xml;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Model;

namespace CoverageTools.Core.Tests.Parsers;

public class XmlReportTextTests
{
    [Fact]
    public void Gives_elements_attributes_and_text_and_nothing_of_the_prolog_and_the_comments() => Assert.Equal(
        ["<a b=1 & 2>", "<d>", "t<", "</d>", "</a>"],
        Events("""<?xml version="1.0"?><!DOCTYPE coverage SYSTEM "x"><a b="1 &amp; 2"><!-- c --><d>t&lt;</d></a>"""));

    [Fact]
    public void Text_in_CDATA_is_taken_as_it_is() => Assert.Equal(
        ["<a>", "x<&y&amp;]", "&", "</a>"],
        Events("<a><![CDATA[x<&y&amp;]]]>&</a>"));

    [Fact]
    public void Takes_a_byte_order_mark_single_quotes_empty_elements_numbered_references_and_blanks() => Assert.Equal(
        ["<a x=1 y=\"'>AB\n>", "<b>", "</b>", "<c z=2>", "</c>", "</a>"],
        Events("\ufeff<?xml version=\"1.0\"?>\n<a  x = '1' y=\"&quot;&apos;&gt;&#65;&#x42;&#10;\">\n  <b/>\n  <c z=\"2\" />\n</a >\n"));

    [Theory]
    [InlineData("""<!DOCTYPE a [ <!ENTITY e "v>"> ]>""")]
    [InlineData("""<!DOCTYPE a [ <!ENTITY e "]>"> ]>""")]
    [InlineData("""<!DOCTYPE a [ <!ENTITY e ']>'> <!-- it's ]> --> <?p it's ]> ?> ]>""")]
    [InlineData("""<!DOCTYPE a SYSTEM "a>b.dtd">""")]
    [InlineData("""<!DOCTYPE a PUBLIC '-//x//"y"' "http://localhost/none.dtd" [<!ELEMENT a ANY>]  >""")]
    [InlineData("\n\n<?xml version=\"1.0\"?>")]
    [InlineData("<?xml version=\"1.1\" encoding=\"utf-16\" standalone='yes'?>")]
    [InlineData("<?xml version=\"1.0\"?><!-- <b> it's -- ?> --><?x <c> it's --> ?>\r\n\t ")]
    [InlineData("<!--->-->")]
    [InlineData("")]
    public void What_comes_before_the_root_does_not_matter(string prolog) => Assert.Equal(["<a>", "</a>"], Events(prolog + "<a/>"));

    [Theory]
    [InlineData("a & b", "a & b")]
    [InlineData("&", "&")]
    [InlineData("R&D/src", "R&D/src")]
    [InlineData("&&amp;&", "&&&")]
    [InlineData("&nbsp;&foo;&lt;", "&nbsp;&foo;<")]
    [InlineData("&averyveryverylongname; &lt;", "&averyveryverylongname; <")]
    [InlineData("&amp &lt &#65", "&amp &lt &#65")]
    [InlineData("&AMP;&#;&#x;&#xG;&# 65;&#-1;&#6.5;", "&AMP;&#;&#x;&#xG;&# 65;&#-1;&#6.5;")]
    [InlineData("&#x10FFFF;&#1114111;", "\U0010ffff\U0010ffff")]
    [InlineData("&#1114112;&#x110000;&#99999999999999999999;", "&#1114112;&#x110000;&#99999999999999999999;")]
    [InlineData("&#x1F600;&#xe9;&#233;&#XE9;&#0000233;", "\U0001f600éééé")]
    [InlineData("&#1;", "\u0001")]
    public void An_ampersand_that_begins_no_reference_stands_for_itself(string written, string expected)
    {
        Assert.Equal([$"<a b={expected}>", "</a>"], Events($"<a b=\"{written}\"/>"));
        Assert.Equal(["<a>", expected, "</a>"], Events($"<a>{written}</a>"));
        Assert.Equal(["<a>", written, "</a>"], Events($"<a><![CDATA[{written}]]></a>"));
        Assert.Equal([$"<a b={expected}>", "</a>"], Events($"<a b=\"{written}\"><!-- {written} --><?p {written}?></a>"));
    }

    /// <summary>Nothing may depend on where the pieces of the text end.</summary>
    [Fact]
    public void Every_place_a_piece_can_end_at_gives_the_same()
    {
        const string Xml = """<?xml version="1.0"?><!DOCTYPE a [<!-- ' -->]><a b="R&D &amp;&#65;&x;"><![CDATA[&amp;]]>&<!-- & --><c d='&&lt;'/></a>""";
        string[] expected = ["<a b=R&D &A&x;>", "&amp;", "&", "<c d=&<>", "</c>", "</a>"];
        for (var piece = 1; piece < 40; piece++)
        {
            using var reader = new XmlReportText(new ReportText(new Pieces(Xml, piece), CancellationToken.None)).Open();
            Assert.Equal(expected, Events(reader));
        }
    }

    [Fact]
    public void A_long_run_of_ampersands_takes_no_long_time()
    {
        var run = new string('&', SmallStack.Size);
        Assert.Equal([$"<a b={run};&>", run + "<", "</a>"], SmallStack.Run(() => Events($"<a b=\"{run};&amp;\">{run}&lt;</a>")));
        var almost = SmallStack.Repeat("&#x10FFF&#1");
        Assert.Equal(["<a>", almost, "</a>"], SmallStack.Run(() => Events($"<a>{almost}</a>")));
        var zeros = $"&#{new string('0', SmallStack.Size)}65;";
        Assert.Equal(["<a>", zeros, "</a>"], SmallStack.Run(() => Events($"<a>{zeros}</a>")));
    }

    [Theory]
    [InlineData("coverage", "coverage")]
    [InlineData("coverage/>", "coverage")]
    [InlineData("coverage\n a='", "coverage")]
    [InlineData("x:y>", "x:y")]
    [InlineData("/a>", "")]
    [InlineData(" a>", "")]
    public void Tells_the_name_of_the_root(string root, string expected)
    {
        Assert.Equal(expected, RootName($"<{root} "));
        Assert.Equal(expected, RootName($"<?xml version='1.0'?><!DOCTYPE z><!-- <y> -->\n<{root} "));
    }

    [Theory]
    [InlineData("not xml")]
    [InlineData("{}")]
    [InlineData("<?xml version='1.0'?> x <a/>")]
    public void Text_that_is_no_XML_has_a_root_without_a_name(string text) => Assert.Equal("", RootName(text));

    [Theory]
    [InlineData("")]
    [InlineData(" \n")]
    [InlineData("<")]
    [InlineData("<cover")]
    [InlineData("<?xml version='1.0'")]
    [InlineData("<?xml version='1.0'?>")]
    [InlineData("<!-- a report --")]
    [InlineData("<!-- a report --><")]
    [InlineData("<!DOCTYPE a [ <!ELEMENT a ANY> ")]
    [InlineData("<!DOCTYPE a [ <!-- ")]
    [InlineData("<!DOCTYPE a [ ']> <a/>")]
    [InlineData("<!DOCTYPE a>")]
    [InlineData("<!")]
    public void Text_that_ends_before_its_root_has_none(string text) => Assert.Null(RootName(text));

    [Fact]
    public void A_name_that_goes_on_and_on_is_cut()
    {
        var name = new string('a', SmallStack.Size);
        Assert.InRange(RootName($"<{name}>")!.Length, 100, 1000);
    }

    /// <summary>A comment may have what is no XML in it: nobody reads it.</summary>
    [Fact]
    public void What_a_comment_says_does_not_matter() => Assert.Equal(
        ["<a>", "1", "2", "</a>"],
        Events("<a><!-- run -- with \u0001 & <b> ]]> ' --->1<!---->2<!--\r\n<![CDATA[-->\n</a>"));

    [Theory]
    [InlineData("<a b=\"{0}\"/>")]
    [InlineData("<a>{0}</a>")]
    [InlineData("<a><![CDATA[{0}]]></a>")]
    [InlineData("<a><!--{0}--></a>")]
    public void A_tag_or_a_text_that_goes_on_and_on_is_refused(string xml)
    {
        Assert.NotEmpty(Events(string.Format(CultureInfo.InvariantCulture, xml, new string('x', 1024 * 1024 - 100))));
        Assert.Throws<NotCoverageReportException>(() =>
            Events(string.Format(CultureInfo.InvariantCulture, xml, new string('x', 1024 * 1024 + 100))));
    }

    [Fact]
    public void An_error_says_where_it_is_in_the_whole_text()
    {
        using var reader = Open("<?xml version=\"1.0\"?>\n<!-- a\n comment --> <a>\n  <b></c>\n</a>");
        var error = Assert.Throws<XmlException>(() => { while (reader.Read()) { } });
        Assert.Equal((4, 8), (error.LineNumber, error.LinePosition));

        using var sameLine = Open("\n<!-- a --> <a b=1/>");
        error = Assert.Throws<XmlException>(() => sameLine.Read());
        Assert.Equal((2, 17), (error.LineNumber, error.LinePosition));
    }

    [Theory]
    [InlineData("<a><b")]
    [InlineData("<a><b>")]
    [InlineData("<a x=\"1")]
    [InlineData("<a><!-- c")]
    [InlineData("<a><![CDATA[c")]
    [InlineData("<a></b>")]
    [InlineData("<a><!DOCTYPE b></a>")]
    [InlineData("<a>\0\0\0")]
    public void What_is_cut_short_or_malformed_is_an_error(string xml) => Assert.Throws<XmlException>(() => Events(xml));

    [Fact]
    public void An_entity_of_a_document_type_is_never_replaced()
    {
        const string Laughs = """<!DOCTYPE a [<!ENTITY l "ha"><!ENTITY m "&l;&l;&l;&l;"><!ENTITY f SYSTEM "file:///etc/hostname">]>""";
        Assert.Equal(["<a b=&m;&f;>", "&m;&f;", "</a>"], Events(Laughs + "<a b=\"&m;&f;\">&m;&f;</a>"));
    }

    private static string? RootName(string text) => new XmlReportText(new ReportText(new StringReader(text), CancellationToken.None)).RootName;

    private static XmlReader Open(string xml) => new XmlReportText(new ReportText(new StringReader(xml), CancellationToken.None)).Open();

    private static List<string> Events(string xml)
    {
        using var reader = Open(xml);
        return Events(reader);
    }

    private static List<string> Events(XmlReader reader)
    {
        var events = new List<string>();
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    var isEmpty = reader.IsEmptyElement;
                    var name = reader.Name;
                    var attributes = "";
                    while (reader.MoveToNextAttribute()) attributes += $" {reader.Name}={reader.Value}";
                    events.Add($"<{name}{attributes}>");
                    if (isEmpty) events.Add($"</{name}>");
                    break;
                case XmlNodeType.EndElement:
                    events.Add($"</{reader.Name}>");
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA:
                    events.Add(reader.Value);
                    break;
            }
        }
        return events;
    }
}
