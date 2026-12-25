using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Model;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Dotnet;

public class DotnetSourceTests
{
    [Fact]
    public void File_scoped_block_and_nested_namespaces()
    {
        Assert.Equal(["A.B.CalcTests"], Classes("namespace A.B;\npublic class CalcTests { [Fact] public void T() {} }"));
        Assert.Equal(["A.B.C.First", "A.Second", "Global"], Classes("""
            namespace A
            {
                namespace B.C
                {
                    public sealed class First { [Test] public void T() { if (true) { } } }
                }
                internal partial class Second
                {
                    [TestMethod]
                    public void T() { var s = "}"; var c = '{'; }
                }
            }
            public static class Helpers { public static void H() {} }
            [TestClass]
            public class Global { [TestMethod] public void T() {} }
            """));
    }

    [Fact]
    public void Only_classes_with_test_attributes_nested_ones_with_a_plus_each_once() =>
        Assert.Equal(["Calc.Tests.Outer", "Calc.Tests.Outer+Inner", "Calc.Tests.Generic"], Classes(""""
            using Xunit;
            namespace Calc.Tests;

            // public class Commented { [Fact] public void T() {} }
            public partial class Outer
            {
                public class Fixture { public int Value => 1; }

                public class Inner
                {
                    [Theory, InlineData(1)]
                    public void T(int x) { var s = $"{x} {{ \" }}"; var v = @"a "" }"; }
                }

                [Fact] public void Top() {}
            }

            public partial class Outer { [Fact] public void More() {} }

            public record Data(int X);
            public class Generic<T> where T : class { [Fact] public void T1() {} }
            """"));

    [Theory]
    // Verbatim, with the prefix in either order.
    [InlineData("""$@"c:\{1} ""}"" {{" """)]
    [InlineData("""@$"c:\{1} ""}"" {{" """)]
    [InlineData("@\"a\n  { \"\" // /* '\n\"")]
    [InlineData("$@\"a{x}\n  {{ \"\" // /* '\n\"")]
    // Verbatim, beginning with a quote: three of them are no raw string there.
    [InlineData(""""" @"""" """"")]
    [InlineData(""""" @"""x"" {" """"")]
    [InlineData(""""" $@"""" """"")]
    [InlineData(""""" $@"""x"" {{" """"")]
    [InlineData(""""" @$"""" """"")]
    [InlineData(""""" @$"""x"" {{" """"")]
    // Raw.
    [InlineData(""""" """{ " """ """"")]
    [InlineData(""""" $"""{x} " """ """"")]
    [InlineData(""""" $$"""{ {{x}} " """ """"")]
    [InlineData("""""" """"{ """ " """" """""")]
    [InlineData(""""" $$$$$$"""{{{{{ {{{{{{x}}}}}} } " """ """"")]
    [InlineData(" \"\"\"\n  { \"\" // /* '\n  \"\"\" ")]
    [InlineData(" \"\"\" \t\n  { \"\" // /* '\n  \"\"\" ")]
    // Ended by more quotes than began it, which is an error.
    [InlineData(""""" """a"""" """"")]
    // Empty, and with escapes.
    [InlineData("""" "" """")]
    [InlineData("""" @"" """")]
    [InlineData("""" "\"{\\" """")]
    [InlineData("""" @"\" """")]
    [InlineData("""" 'x' + '\'' + '\\' + '"' + '{' + '/' """")]
    public void Texts_and_characters_hide_what_is_in_them(string text) => Assert.Equal(["A", "B", "C"], ClassesAround(text));

    [Theory]
    [InlineData("""$"{Url("http://x")}" """)]
    [InlineData("""$"{F("{")}" """)]
    [InlineData("""$"{F("}")}" """)]
    [InlineData("""$"{F("it's")}" """)]
    [InlineData("""$"{F('"')}" """)]
    [InlineData("""$"{F('}')}" """)]
    [InlineData("""$"{n} is {age} year{(age == 1 ? "" : "s")} old." """)]
    [InlineData("$\"{string.Join(\", \",\n    names)}\"")]
    [InlineData("""$"{$"{$"{F("{")}"}"}" """)]
    [InlineData("""$"{names.Select(n => { var s = "}"; return s; }).First()}" """)]
    [InlineData("""$"{x switch { 1 => "{", _ => "}" }}" """)]
    [InlineData("""$"{global::System.Math.Max(1, 2)}{" """)]
    [InlineData("""$"{when:h 'o''clock'}{" """)]
    [InlineData("""$"{when:'}" """)]
    [InlineData("""$"{when:'}{F("{")}" """)]
    [InlineData("""$"{when:h \"o'clock\"}{" """)]
    [InlineData("""$"{when:h \"}{F("{")}" """)]
    [InlineData("""F(new A { S = $"{{\"" }, "")""")]
    [InlineData("""$"{(yes ? "a" : "b"),10:'}" """)]
    [InlineData("""$"{{{n:N2}}}" """)]
    [InlineData("""$"{{{F("{")}}}" """)]
    [InlineData("""$"{F(/* } " */ 1)}" """)]
    [InlineData("$\"{F(1 // } \"\n  )}\"")]
    [InlineData(""""$@"c:\{F("}")}""{when:h ""o'clock""}{{" """")]
    [InlineData(""""@$"{(yes ? @"\" : "\"")}" """")]
    [InlineData("""""$"""{F("{")} " {F("""a " {""")} """ """"")]
    [InlineData("""""$$"""{ {{F("}}")}} } {{x:'}} """ """"")]
    [InlineData("""""$"{F("""a " { \""")}" """"")]
    [InlineData("""""$"{F($$"""{{{x}}}""")}" """"")]
    // Holes may have more lines than their text can.
    [InlineData("$\"{\n  F(\"{\")\n}\"")]
    [InlineData("$\"\"\"{\n  F(\"{\")\n} \\\"\"\"")]
    [InlineData("$@\"{x:'\n}\"")]
    [InlineData("$\"\"\"\n  {x:'\n}\n  \"\"\"")]
    [InlineData("$\"\"\"{x:'\n}\"\"\"")]
    // Without the brackets that the language asks for the rest of the condition is no format.
    [InlineData("""$"{F($"a") ? null : "{"}" """)]
    [InlineData("""$@"{F($"a") ? null : "{"}" """)]
    [InlineData("""$"{F($"a") ? null : "}"}" """)]
    public void Holes_of_interpolated_texts_are_code_with_texts_of_its_own(string text) =>
        Assert.Equal(["A", "B", "C"], ClassesAround(text));

    [Theory]
    [InlineData("""$"{x""")]
    [InlineData("""$"{x" + "}""")]
    [InlineData("""$"{F("a)}""")]
    [InlineData("""$"{F('a)}""")]
    [InlineData("""$"{x:h""")]
    [InlineData("""$"{x:h" + y""")]
    [InlineData("$\"{x:h\n; // }\" {")]
    [InlineData("$\"{F(\"a\n#region )}\" {\n#endregion")]
    [InlineData("$\"{F('a\n#region )}\" {\n#endregion")]
    [InlineData("$\"{x;\n#region }\" {\n#endregion")]
    [InlineData("F($\"{x)\n#region }\" {\n#endregion")]
    [InlineData("y[$\"{x]\n#region }\" {\n#endregion")]
    [InlineData("""$"{ a; }""")]
    [InlineData("\"not closed")]
    [InlineData("$\"not closed")]
    [InlineData("'")]
    [InlineData("\"\"\"not closed")]
    [InlineData("$$\"\"\"not {{closed}} \"\"")]
    [InlineData("$\"\"\"{F(1)")]
    public void A_text_that_is_not_closed_ends_with_its_line(string text) =>
        Assert.Equal(["A", "B"], Classes($$"""
            class A
            {
                [Fact] public void T()
                {
                    var s = {{text}}
                    ;
                }
            }
            class B { [Fact] public void T() { var s = $"{F(1)}"; } }
            """));

    [Fact]
    public void A_quote_after_a_text_that_begins_with_one_is_seen() =>
        Assert.True(DotnetSource.HasTestAttributes("""""class A { string quote = @""""; [Fact] public void T() {} }"""""));

    [Fact]
    public void Every_class_when_the_attributes_are_in_none()
    {
        Assert.Equal(["N.A", "N.B"], Classes("[Fact]\nnamespace N;\npublic class A {}\npublic class B {}"));
        Assert.Empty(Classes("public class A {}"));
        Assert.Empty(Classes("[Fact]"));
        Assert.Empty(Classes("[Fact] classes A {} [Fact] subclass B {}"));
    }

    [Theory]
    [InlineData("[Fact]")]
    [InlineData("[Theory]")]
    [InlineData("[Test]")]
    [InlineData("[TestCase(1, 2)]")]
    [InlineData("[TestMethod]")]
    [InlineData("[DataTestMethod]")]
    [InlineData("[Xunit.Fact]")]
    [InlineData("[FactAttribute]")]
    [InlineData("""[Category("x"), Test]""")]
    [InlineData("[ Test ]")]
    [InlineData("[TestCaseSource(nameof(Cases))]")]
    [InlineData("[TestCase<int>(1)]")]
    [InlineData("[TestCase<Dictionary<string, int[]>, (int, int)>(1), Category]")]
    [InlineData("[Test<int>]")]
    [InlineData("[MyFact]")]
    [InlineData("[@Fact]")]
    [InlineData("[F\\u0061ct]")]
    [InlineData("[Fac\\U00000074Attribute]")]
    [InlineData("[Other(1 < 2), Fact]")]
    [InlineData("[Other<int[]>, Fact]")]
    [InlineData("[global :: NUnit . Framework . Test]")]
    [InlineData("[X::Fact]")]
    [InlineData("[method : Fact]")]
    [InlineData("[method: global::Xunit.Fact]")]
    [InlineData("[Fact(DisplayName = \"a, [b\")]")]
    [InlineData("[Obsolete][Test]")]
    [InlineData("[Obsolete(\"]\")]\n[Test]")]
    [InlineData("#if DEBUG\n  [Test]\n#endif\n")]
    [InlineData("[Category(\"x\"),\n Test]")]
    public void Knows_an_attribute_of_a_test(string attribute)
    {
        Assert.True(DotnetSource.HasTestAttributes($"public class C {{\n{attribute} public void T() {{}} }}"));
        Assert.True(DotnetSource.HasTestAttributes($"public class C {{\r\n{attribute}\r\npublic void T() {{}} }}"));
    }

    [Theory]
    [InlineData("public class C { [Obsolete] public void T() {} }")]
    [InlineData("// [Fact]\npublic class C {}")]
    [InlineData("/* [Test] */ class C {}")]
    [InlineData("""class C { string s = "[Fact]"; }""")]
    [InlineData("class C { [TestFixture] void T() {} }")]
    [InlineData("[Testing] class C {}")]
    [InlineData("class C { [Artifact] void T() {} }")]
    [InlineData("class C { [Latest] void T() {} }")]
    [InlineData("class C { [Attribute] void T() {} }")]
    [InlineData("class C { [FactAttributes] void T() {} }")]
    [InlineData("class C { [Fact.Other] void T() {} }")]
    [InlineData("class C { [Fact::Other] void T() {} }")]
    [InlineData("class C { [Other(Fact)] void T() {} }")]
    [InlineData("class C { [Other<Fact>] void T() {} }")]
    [InlineData("class C { [Other<int, Test>] void T() {} }")]
    [InlineData("class C { [Other<Fact>, Other<int, List<Test>>(typeof(Test))] void T() {} }")]
    [InlineData("class C { [Fact = 1] void T() {} }")]
    [InlineData("class C { void T() { var a = new[] { x, Test, y }; } }")]
    [InlineData("class C { void T() { M(a, Test); } }")]
    [InlineData("class C { void T() { var v = grid[x, Test]; } }")]
    [InlineData("class C { void T() { var v = grid[Test]; } }")]
    [InlineData("class C { void T() { var t = (x, Test); } }")]
    [InlineData("class C { object o = new D { [Kind.Test] = 1, [Kind.Other] = 2 }; }")]
    [InlineData("class C { object o = new D { [Kind.Test, 1] = 1 }; }")]
    [InlineData("class C { int M(int[] x) => x switch { [Test] => 1, _ => 2 }; }")]
    [InlineData("class C { int[][] x = { [Test], [Other] }; }")]
    [InlineData("class C {\n#region [Fact]\n#endregion\n}")]
    [InlineData("Fact Theory Test")]
    [InlineData("")]
    public void Knows_what_is_no_attribute_of_a_test(string source) => Assert.False(DotnetSource.HasTestAttributes(source));

    [Theory]
    [InlineData("class A { [Fact]")]
    [InlineData("class A { [Fact,")]
    [InlineData("class A { [Fact, Other")]
    public void An_attribute_counts_where_the_source_ends_after_it(string source) => Assert.Equal(["A"], Classes(source));

    [Fact]
    public void Names_that_are_not_ASCII()
    {
        Assert.Equal(
            ["Cálculo.Testes.CálculoTests"],
            Classes("namespace Cálculo.Testes;\npublic class CálculoTests { [Fact] public void Soma() {} }"));
        Assert.Equal(["Ünï.Çödé.Äußere+内部Tests", "Ünï.Çödé.Δοκιμή_1"], Classes("""
            namespace Ünï.Çödé
            {
                public class Äußere
                {
                    public class 内部Tests { [Test] public void T() {} }
                }
                public class @Δοκιμή_1 { [Test] public void T() {} }
            }
            """));
        // A keyword that is glued to another letter is part of a name.
        Assert.Equal(["N.A"], Classes("namespace N; public class A { int éclass = 0; [Fact] public void T() {} }"));
        Assert.Equal(["N.A"], Classes("namespace N; class A { int classé = 0, x\u0301class = 0, @class = 0; [Fact] void T() {} }"));
    }

    [Fact]
    public void Generic_classes_and_those_nested_in_them() =>
        Assert.Equal(
            [new("N.G", true), new("N.G+Inner", true), new("N.Plain", false)],
            DotnetSource.TestTypesIn("""
                namespace N;
                public class G<T> { [Test] public void T1() {} public class Inner { [Test] public void T2() {} } }
                public class Plain { [Test] public void T3() {} }
                """));

    [Theory]
    [InlineData("where T : class where U : struct")]
    [InlineData("where T : struct where U : class, new()")]
    [InlineData("where T : IList<U>, new() where U : class")]
    [InlineData("where T : class?\n    where U : unmanaged")]
    [InlineData(": Base<T>, IClassFixture<U> where T :\n class where U : struct")]
    public void A_constraint_is_no_class(string constraints) =>
        Assert.Equal([new("N.G", true)], DotnetSource.TestTypesIn($"namespace N; class G<T, U> {constraints} {{ [Fact] void A() {{}} }}"));

    [Fact]
    public void Classes_structs_records_and_interfaces() =>
        Assert.Equal(
            ["A", "B", "C", "D", "E", "F", "G", "J"],
            Classes("""
                class A { [Fact] void T() {} }
                struct B { [Fact] void T() {} }
                record C { [Fact] void T() {} }
                record class D(int X) { [Fact] void T() {} }
                record struct E(int X) { [Fact] void T() {} }
                interface F { [Fact] void T() {} }
                public sealed class G(int x) : Base(x) { [Fact] void T() {} }
                public record H(int X);
                public class I;
                file static class J { enum E { X } [Fact] static void T() { foreach (var record in records) { } } }
                """));

    [Fact]
    public void Directives_are_no_code() =>
        Assert.Equal(["A", "B"], Classes("""
            class A
            {
            #region /* what is tested in class X {
                [Fact] public void T() {}
            #endregion }
              #pragma warning disable CS0001 // "
            }
            class B { [Fact] public void T() {} }
            """));

    [Fact]
    public void Every_line_end_and_blank_of_CSharp_counts()
    {
        foreach (var x in new[] { " ", "\t", "\r\n", "\r", "\u000B", "\u000C", "\u0085", "\u00A0", "\u2028", "\u2029", "\u3000" })
            Assert.Equal(["N.A"], Classes($"namespace{x}N{x};{x}class{x}A{x}{{{x}[{x}Fact{x}]void T(){{}}}}"));
        foreach (var end in new[] { "\n", "\r\n", "\r", "\u0085", "\u2028", "\u2029" })
            Assert.Equal(["A"], Classes($"class A {{ string s = \"{{{end}; [Fact] void T() {{ }} }}"));
    }

    [Fact]
    public void A_byte_order_mark_is_a_blank_before_a_word_and_nothing_in_one()
    {
        Assert.Equal(["N.A"], Classes("\uFEFF\uFEFFnamespace N;\uFEFF\uFEFFclass \uFEFFA {\uFEFF[\uFEFFFact]\uFEFF void T(){}}"));
        Assert.Equal(["N.Ab"], Classes("namespace N\uFEFF; class A\u200Bb\uFEFF { [Fa\uFEFFct] void T(){}}"));
        Assert.Equal(["A"], Classes("#if false\n\uFEFF#endif\nclass A { [Fact] void T(){} }"));
        // It makes a name of a keyword.
        Assert.Equal(["B"], Classes("name\uFEFFspace N; cl\u00ADass A { } class B { [Fact] void T(){}}"));
    }

    [Theory]
    [InlineData("\\u0041", "A")]
    [InlineData("x\\u00e9\\U000000E9", "x\u00e9\u00e9")]
    [InlineData("@\\u0063lass", "class")]
    [InlineData("\\u0063lass", "class")]
    [InlineData("A\\uFEFF", "A")]
    // What is no escape of a character of a name ends the name.
    [InlineData("A\\u0020B", "A")]
    [InlineData("A\\u00", "A")]
    [InlineData("A\\u+123", "A")]
    [InlineData("A\\U0001F600", "A")]
    [InlineData("A\\x41", "A")]
    public void A_name_may_have_escapes_in_it(string name, string expected) =>
        Assert.Equal([expected], Classes($"class {name} {{ [Fact] void T(){{}} }}"));

    [Theory]
    [InlineData("#if false")]
    [InlineData("  #  if   false  ")]
    [InlineData("#if(false)")]
    [InlineData("#if ( ( false ) ) // for now")]
    [InlineData("#if X\n#elif false")]
    [InlineData("\f#\u00A0if\u3000false\v")]
    public void What_a_condition_never_lets_in_is_no_code(string condition)
    {
        foreach (var end in new[] { "#endif", " # endif // here", "#else\n#endif", "#elif false\n } \" \n#endif", "\f#endif", "\u00A0#\u00A0endif" })
            Assert.Equal(["N.B"], Classes($$"""
                namespace N;
                {{condition}}
                it's no code: " { /* class A { [Fact] void T() { } }
                #if false
                #else
                class A { [Fact] void T() { } }
                #endif
                {{end}}
                class B { [Fact] void T() { } }
                """));
    }

    [Theory]
    [InlineData("#if FALSE")]
    [InlineData("#if falsehood")]
    [InlineData("#if !false")]
    [InlineData("#if false || X")]
    [InlineData("#if X && false")]
    [InlineData("#iffalse\n#if X")]
    [InlineData("#region if false\n#if X")]
    public void What_a_condition_may_let_in_is(string condition) =>
        Assert.Equal(["A", "B"], Classes($"{condition}\nclass A {{ [Fact] void T() {{ }} }}\n#endif\nclass B {{ [Fact] void T() {{ }} }}"));

    [Fact]
    public void Every_branch_of_a_condition_begins_where_the_condition_does()
    {
        Assert.Equal(["N.Tests"], Classes("""
            namespace N;
            #if A
            public class Tests : IDisposable {
            #elif B
            public class Tests : Base {
            #else
            public class Tests {
            #endif
                [Fact] public void T() { }
            }
            """));
        Assert.Equal(["Outer+A", "Outer+B", "C"], Classes("""
            class Outer {
            #if X
              #if Y
                class A { [Fact] void T() { }
              #else
                class A { [Fact] void T() { if (true) {
              #endif
            #else
                class B { [Fact] void T() { } }
            #endif
            }
            class C { [Fact] void T() { } }
            """));
        // Without its other half a directive is nothing.
        Assert.Equal(["A", "B"], Classes("#endif\n#else\nclass A { [Fact] void T() { } }\n#endif\n#if X\nclass B { [Fact] void T() { } }"));
    }

    [Fact]
    public void A_backslash_escapes_the_end_of_a_line_too() =>
        Assert.Equal(["A"], Classes("class A { string s = \"\\\n{\"; char c = '\\\n{'; [Fact] void T() { } }"));

    [Fact]
    public void A_name_longer_than_any_there_can_be_is_left_out()
    {
        var name = new string('x', 1000);
        Assert.Equal(
            [$"N.{name}"],
            Classes($"namespace N; class {name} {{ [Fact] void T() {{}} class {name} {{ [Fact] void T() {{}} }} }}"));
    }

    [Fact]
    public void All_short_sequences_of_what_opens_and_closes_something_are_read()
    {
        string[] symbols =
        [
            "@", "$", "\"", "'", "\\", "/", "*", "\n", "{", "}", "[", "]", "(", ")", ":", ";", "class", "namespace", "[Fact]", "\"\"\"",
        ];

        var read = Bounded.Run(() =>
        {
            var count = 0;
            var sequences = new List<string> { "" };
            for (var length = 1; length <= 4; length++)
            {
                sequences = sequences.SelectMany(start => symbols.Select(symbol => start + symbol)).ToList();
                foreach (var sequence in sequences)
                {
                    // Alone, and where a test could be hidden or shown by it.
                    foreach (var source in new[] { sequence, $"class A {{ {sequence} [Fact] void T() {{ }} }} class B {{ }}" })
                    {
                        if (DotnetSource.TestTypesIn(source).Count > 0 && !DotnetSource.HasTestAttributes(source))
                            throw new InvalidOperationException(source);
                        count++;
                    }
                }
            }
            return count;
        });

        Assert.Equal(2 * (20 + 400 + 8_000 + 160_000), read);
    }

    [Theory]
    [InlineData("@")]
    [InlineData("$")]
    [InlineData("@$")]
    [InlineData("\"")]
    [InlineData("\"\"\"")]
    [InlineData("\"\"\" ")]
    [InlineData("'")]
    [InlineData("\\")]
    [InlineData("\"\\")]
    [InlineData("/")]
    [InlineData("/*")]
    [InlineData("//\n")]
    [InlineData("\n")]
    [InlineData(" ")]
    [InlineData("#\n")]
    [InlineData("#if X\n")]
    [InlineData("#if X\nclass A {\n#else\n{\n")]
    [InlineData("#if false\n")]
    [InlineData("#if false\n#else\n")]
    [InlineData("[")]
    [InlineData("[]")]
    [InlineData("[Fact]")]
    [InlineData("[Fact")]
    [InlineData("[Fact,")]
    [InlineData("[a.")]
    [InlineData("[Fact<")]
    [InlineData("[Fact<>")]
    [InlineData("[a:")]
    [InlineData("[global::")]
    [InlineData("{")]
    [InlineData("}")]
    [InlineData("{}")]
    [InlineData("class ")]
    [InlineData("class A{")]
    [InlineData("class A{[Fact]")]
    [InlineData("class A{[Fact]}")]
    [InlineData("class A:XTests{")]
    [InlineData("class A(")]
    [InlineData("class A<")]
    [InlineData("using A=Fact;")]
    [InlineData("record class ")]
    [InlineData("record ")]
    [InlineData("namespace ")]
    [InlineData("namespace a.")]
    [InlineData("namespace a{")]
    [InlineData("namespace a.b{class A{[Fact]")]
    [InlineData("namespace a;class A{[Fact]}")]
    [InlineData("$\"")]
    [InlineData("$\"{")]
    [InlineData("$\"{\"")]
    [InlineData("$\"{\"$\"{")]
    [InlineData("$\"{(")]
    [InlineData("$\"{:")]
    [InlineData("$\"{}\"")]
    [InlineData("$@\"{")]
    [InlineData("$@\"{:\"\"")]
    [InlineData("$\"\"\"{")]
    [InlineData("$$\"\"\"{{")]
    [InlineData("$\"{\n")]
    [InlineData("$\"{/*")]
    [InlineData("a")]
    [InlineData("\u0301")]
    [InlineData("\\u0041")]
    public void Text_made_to_hurt_takes_no_longer_than_its_length_does(string part)
    {
        var filler = new string('a', Bounded.Size);
        foreach (var source in new[]
        {
            Bounded.Repeat(part),
            "class A { [Fact] void T() {} } " + Bounded.Repeat(part),
            part + filler + part,
            part + new string(' ', Bounded.Size) + part,
            new string(part[0], Bounded.Size) + part,
            "class A { [Fact(" + Bounded.Repeat(part),
        })
        {
            AssertIsBounded(source);
        }
    }

    [Theory]
    [InlineData("#if ", "(")]
    [InlineData("#if X\n", "#else\nclass A { [Fact]\n")]
    [InlineData("#if X\n", "#elif false\n")]
    [InlineData("[", "Fact,")]
    [InlineData("[", "Test")]
    [InlineData("class A", "<")]
    [InlineData("class A<", "T,")]
    [InlineData("class A : B", ".C")]
    [InlineData("\"", "\\")]
    [InlineData("@", "\"")]
    [InlineData("\"\"\"\n", "\"\"x")]
    [InlineData("$$\"\"\"\n", "{ ")]
    [InlineData("$$\"\"\"\n", "{")]
    [InlineData("$\"{", "(")]
    [InlineData("$\"{", "}")]
    public void Neither_does_what_goes_on_for_long(string start, string part) => AssertIsBounded(start + Bounded.Repeat(part));

    [Fact]
    public void Neither_do_a_long_name_and_all_that_comes_after_it()
    {
        var name = new string('n', Bounded.Size);
        AssertIsBounded($"using A = Fact; [{name}{Bounded.Repeat(",")}");
        AssertIsBounded($"using {name} = Fact;{Bounded.Repeat($"class A {{ [A] }}")}");
        AssertIsBounded($"namespace {name};{Bounded.Repeat("class A { [Fact] }")}");
        AssertIsBounded($"namespace A{Bounded.Repeat(".A")}{Bounded.Repeat(";class A : XTests")}");
        // Each of these types is another one, as deep as can be told apart.
        AssertIsBounded($"namespace {new string('n', 990)};{string.Concat(Enumerable.Range(0, 20_000).Select(i => $"class C{i} {{ [Fact] }}"))}");
        AssertIsBounded(string.Concat(Enumerable.Range(0, 30_000).Select(i => $"class C{i} {{ [Fact]")));
    }

    /// <summary>The names, which become the arguments of a command, are bounded too: they do not grow with the nesting.</summary>
    private static void AssertIsBounded(string source)
    {
        Bounded.Run(() => DotnetSource.HasTestAttributes(source));
        var types = Bounded.Run(() => DotnetSource.TestTypesIn(source));
        Assert.DoesNotContain(types, type => type.Name.Length > 1_100);
    }

    [Fact]
    public void A_test_file_is_inside_the_project_and_outside_what_is_built()
    {
        const string Tests = "namespace N; public class T { [Test] public async Task A() {} }";
        foreach (var rules in new[] { PathRules.Posix, PathRules.Windows })
        {
            var files = new MemoryReader(rules);
            string[] tests = ["T/A.cs", "T/..shared/A.cs", "T/obj/A.cs", "T/bin/A.cs", "T/x/Bin/A.cs", "T/bin.cs", "T/a.txt", "Other/A.cs"];
            foreach (var path in tests) files.Write(path, Tests);
            files.Write("T/Helper.cs", "public class Helper {}");
            bool Is(string path) => DotnetSource.IsTestFile(files.At("T"), files.At(path), files);

            Assert.True(Is("T/A.cs"));
            Assert.True(Is("T/..shared/A.cs"));
            Assert.True(Is("T/bin.cs"));
            Assert.False(Is("T/Helper.cs"));
            Assert.False(Is("T/Missing.cs"));
            files.Read.Clear();
            Assert.False(Is("T/obj/A.cs"));
            Assert.False(Is("T/bin/A.cs"));
            Assert.False(Is("T/x/Bin/A.cs"));
            Assert.False(Is("T/a.txt"));
            Assert.False(Is("Other/A.cs"));
            Assert.False(Is("T"));
            Assert.Empty(files.Read);
        }
    }

    [Fact]
    public void On_Windows_a_project_and_its_files_may_be_spelled_differently()
    {
        var files = new MemoryReader(PathRules.Windows);
        files.Write("T/A.cs", "class T { [Fact] void A() {} }");

        Assert.True(DotnetSource.IsTestFile(@"c:\GOLDEN-ROOT\t", files.At("T/A.cs"), files));
        Assert.True(DotnetSource.IsTestFile(@"C:/golden-root/T/", files.At("T/A.cs"), files));
        Assert.False(DotnetSource.IsTestFile(@"D:\golden-root\T", files.At("T/A.cs"), files));
    }

    [Fact]
    public void A_selection_reads_each_file_once_and_searches_each_folder_once()
    {
        var files = new MemoryReader(PathRules.Posix);
        files.Write("T/A.cs", "class A { [Fact] void T() {} }");
        files.Write("T/sub/B.cs", "class B { [Fact] void T() {} } class A { [Fact] void T() {} }");
        files.Write("T/sub/generated/C.cs", "class C { [Fact] void T() {} }");

        var types = DotnetSource.TestTypesOf(
            [files.At("T/sub"), files.At("T/A.cs"), files.At("T")], ["**/generated/**"], null, files, CancellationToken.None);

        Assert.Equal(["B", "A"], types.Select(type => type.Name));
        Assert.Equal([files.At("T/sub/B.cs"), files.At("T/A.cs")], files.Read);
        Assert.Equal([files.At("T/sub"), files.At("T")], files.Searched);
    }

    [Fact]
    public void A_selection_stops_when_it_is_cancelled()
    {
        var files = new MemoryReader(PathRules.Posix);
        files.Write("T/A.cs", "class A { [Fact] void T() {} }");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(() => DotnetSource.TestTypesOf([files.At("T/A.cs")], [], null, files, cancelled.Token));
        Assert.Empty(files.Read);
    }

    private static string[] Classes(string source) => DotnetSource.TestTypesIn(source).Select(type => type.Name).ToArray();

    /// <summary>The test classes found when the first of three has this in its test.</summary>
    private static string[] ClassesAround(string text) => Classes($$"""
        class A { [Fact] public void T() { var s = {{text}}; } }
        class B { [Fact] public void T() {} }
        class C { [Fact] public void T() {} }
        """);
}
