import type { DotnetTestFramework } from '../../../src/adapters/dotnetShared';
import type { Files } from './fs';

/** The project whose facts are asked for. */
export const PROJECT = 'tests/Calc.Tests/Calc.Tests.csproj';

const project = (body: string, sdk = 'Microsoft.NET.Sdk'): string => `<Project Sdk="${sdk}">\n${body}\n</Project>\n`;
const properties = (body: string, attributes = ''): string => `<PropertyGroup${attributes}>${body}</PropertyGroup>`;
const packages = (...names: string[]): string => `<ItemGroup>${names.map(n => `<PackageReference Include="${n}" />`).join('')}</ItemGroup>`;

const TEST_SDK = 'Microsoft.NET.Test.Sdk';
const MTP_SUPPORT = properties('<TestingPlatformDotnetTestSupport>true</TestingPlatformDotnetTestSupport>');
const MTP_GLOBAL_JSON = '{ "test": { "runner": "Microsoft.Testing.Platform" } }';
const FILE_ABOVE = '<Import Project="$([MSBuild]::GetPathOfFileAbove(\'Directory.Build.props\', \'$(MSBuildThisFileDirectory)../\'))" />';
const DIRECTORY_ABOVE =
  '<Import Project="$([MSBuild]::GetDirectoryNameOfFileAbove($(MSBuildThisFileDirectory).., Directory.Build.props))/Directory.Build.props"' +
  ' Condition="Exists(\'$([MSBuild]::GetDirectoryNameOfFileAbove($(MSBuildThisFileDirectory).., Directory.Build.props))/Directory.Build.props\')" />';

const alone = (name: string, text: string): { name: string; files: Files } => ({ name, files: { [PROJECT]: text } });
const underMtp = (name: string, body: string, sdk?: string): { name: string; files: Files } =>
  ({ name: `global.json selects Microsoft.Testing.Platform: ${name}`, files: { [PROJECT]: project(body, sdk), 'global.json': MTP_GLOBAL_JSON } });

export const FACTS: ReadonlyArray<{ name: string; files: Files }> = [
  { name: 'the project file is missing', files: {} },
  alone('a library', project(properties('<TargetFramework>net8.0</TargetFramework>'))),
  {
    name: 'the project and the files MSBuild imports for it',
    files: {
      [PROJECT]: project(packages('xunit')),
      'tests/Directory.Build.props': project(properties('<TargetFrameworks>net8.0;net9.0</TargetFrameworks>') + packages('coverlet.collector')),
      'Directory.Packages.props': project(
        '<ItemGroup><PackageVersion Include="xunit" Version="2.9.2" /><PackageVersion Include="NUnit" Version="4.2.2" />' +
        `<GlobalPackageReference Include="${TEST_SDK}" Version="17.11.1" /></ItemGroup>`),
      'Directory.Build.targets': project(packages('Extra.Package')),
    },
  },
  {
    name: 'the project overrides what is imported before it, comments do not count',
    files: {
      [PROJECT]: project(`${properties('<TargetFramework>net8.0</TargetFramework><IsTestProject>true</IsTestProject>')}\n<!-- <PackageReference Include="coverlet.msbuild" />\n -->`),
      'tests/Calc.Tests/Directory.Build.props': project(properties('<TargetFramework>net6.0</TargetFramework>')),
    },
  },
  {
    name: 'what is imported after the project overrides it',
    files: {
      [PROJECT]: project(properties('<IsTestProject>true</IsTestProject><TargetFramework>net8.0</TargetFramework>')),
      'Directory.Build.targets': project(properties('<IsTestProject>false</IsTestProject>')),
    },
  },
  {
    name: 'elements with a condition are left out of the imported files',
    files: {
      [PROJECT]: project(''),
      'Directory.Build.props': project(
        `<ItemGroup Condition="'$(IsTestProject)' == 'true'"><PackageReference Include="${TEST_SDK}" /></ItemGroup>` +
        "<ItemGroup><PackageReference Include=\"coverlet.collector\" Condition=\"'$(IsTestProject)' == 'true'\" /><PackageReference Include=\"Kept\" /></ItemGroup>" +
        "<PropertyGroup><IsTestProject Condition='$(X) > 1'>true</IsTestProject><Nullable>enable</Nullable></PropertyGroup>"),
    },
  },
  alone('elements with a condition count in the project itself', project(
    `<PropertyGroup Condition="'$(X)' == ''"><TargetFrameworks>net9.0</TargetFrameworks></PropertyGroup><ItemGroup Condition="'$(X)' == ''"><PackageReference Include="${TEST_SDK}" /></ItemGroup>`)),
  {
    name: 'only the nearest file of each name counts',
    files: {
      [PROJECT]: project(packages(TEST_SDK)),
      'Directory.Build.props': project(MTP_SUPPORT + packages('coverlet.collector')),
      'tests/Directory.Build.props': project(properties('<Nullable>enable</Nullable>')),
      'Directory.Build.targets': project(packages('From.Outer.Targets')),
      'tests/Calc.Tests/Directory.Build.targets': project(''),
    },
  },
  ...[['GetPathOfFileAbove', FILE_ABOVE], ['GetDirectoryNameOfFileAbove', DIRECTORY_ABOVE]].flatMap(([how, element]) => [
    {
      name: `a file that imports the one above it with ${how}`,
      files: { [PROJECT]: project(packages(TEST_SDK)), 'Directory.Build.props': project(MTP_SUPPORT), 'tests/Directory.Build.props': project(element + packages('Inner')) },
    },
    {
      name: `a file that imports another one above it with ${how}`,
      files: { [PROJECT]: project(''), 'Directory.Build.props': project(MTP_SUPPORT), 'tests/Directory.Build.props': project(element.replace(/Directory\.Build\.props/g, 'Other.props')) },
    },
  ]),
  {
    name: 'an import of the file above in a comment',
    files: { [PROJECT]: project(''), 'Directory.Build.props': project(MTP_SUPPORT), 'tests/Directory.Build.props': project(`<!-- ${FILE_ABOVE} -->`) },
  },
  {
    name: 'three files in a chain: the nearest overrides',
    files: {
      [PROJECT]: project(packages('xunit')),
      'Directory.Build.props': project(`${properties('<TargetFramework>net6.0</TargetFramework><OutputType>Library</OutputType>')}${packages('Outer')}`),
      'tests/Directory.Build.props': project(FILE_ABOVE + properties('<TargetFramework>net7.0</TargetFramework>') + packages('Middle')),
      'tests/Calc.Tests/Directory.Build.props': project(FILE_ABOVE + properties('<targetframework> net8.0 </targetframework>') + packages('Inner')),
    },
  },
  alone('IsTestProject false wins over the test SDK', project(properties('<IsTestProject>false</IsTestProject>') + packages(TEST_SDK))),
  alone('names in any case, lists, quotes and unknown names', project(
    "<packagereference include='Coverlet.MSBuild' /><PackageReference Include=\" microsoft.net.test.SDK ; xunit;$(Extra);; \" Version=\"1.0\" /><PackageReference\n  Version=\"1\"\n  Include=\"Two.Lines\" />" +
    '<PackageReference Update="Updated" /><PackageReference Remove="Removed" /><ProjectReference Include="..\\Calc\\Calc.csproj" />')),
  alone('frameworks in a list, with blanks and an unknown one', project(properties('<TargetFramework>net6.0</TargetFramework><TargetFrameworks> net8.0 ; $(More);net9.0;</TargetFrameworks>'))),
  alone('a framework that is not known', project(properties('<TargetFramework>$(TheFramework)</TargetFramework>'))),
  alone('several SDKs, with versions', project('', 'Aspire.AppHost.Sdk/9.0.0;MSTest.Sdk/3.6.4')),
  alone('an SDK element', `<Project>\n  <Sdk Name="MSTest.Sdk" Version="3.6.4" />\n  ${properties('<TargetFramework>net8.0</TargetFramework>')}\n</Project>`),
  alone('single quotes around the SDK, after another attribute', `<Project ToolsVersion="15.0"\n  Sdk='Microsoft.NET.Sdk.Web'></Project>`),
  alone('no SDK', '<Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003"><Import Project="x.props" /></Project>'),
  alone('MSTest.Sdk', project('', 'MSTest.Sdk/3.6.4')),
  alone('MSTest.Sdk with VSTest', project(properties('<UseVSTest>true</UseVSTest>'), 'MSTest.Sdk')),
  alone('MSTest.Sdk, a library', project(properties('<OutputType>Library</OutputType>'), 'MSTest.Sdk')),
  ...['EnableMSTestRunner', 'EnableNUnitRunner', 'UseMicrosoftTestingPlatformRunner', 'TestingPlatformDotnetTestSupport'].flatMap(name => [
    alone(`${name} true`, project(properties(`<${name}>True</${name}>`))),
    alone(`${name} false`, project(properties(`<${name}>false</${name}>`) + packages(TEST_SDK))),
  ]),
  ...([
    ['MSTest.TestFramework', 'MSTest.TestAdapter'], ['MSTest'], ['NUnit', 'NUnit3TestAdapter'], ['xunit.v3'], ['xunit.v3.mtp-v2'], ['xunit.v3.assert'], ['xunit'], ['xunit.core'], ['xunit.assert'], ['TUnit'], [TEST_SDK],
    ['xunit', 'NUnit'], ['MSTest', 'NUnit', 'TUnit'], ['NUnit.Analyzers'], ['MSTestX'],
  ] as const).map(names => alone(`packages ${names.join(' and ')}`, project(packages(...names)))),
  alone('IsTestProject true', project(properties('<IsTestProject>true</IsTestProject>'))),
  alone('the platform\'s runner with a test framework', project(properties('<UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>') + packages('xunit.v3'))),
  alone('NUnit\'s runner, but no test project', project(properties('<IsTestProject>false</IsTestProject><EnableNUnitRunner>true</EnableNUnitRunner>') + packages('NUnit', 'NUnit3TestAdapter'))),
  {
    name: 'global.json with comments', files: {
      [PROJECT]: project(packages(TEST_SDK)),
      'global.json': '{\n  // comments are allowed\n  "sdk": { "version": "10.0.100" },\n  "test": { "runner": "Microsoft.Testing.Platform" }\n}',
    },
  },
  { name: 'only the nearest global.json counts', files: { [PROJECT]: project(packages(TEST_SDK)), 'global.json': MTP_GLOBAL_JSON, 'tests/global.json': '{ "test": { "runner": "VSTest" } }' } },
  { name: 'a nearer global.json without a runner', files: { [PROJECT]: project(packages(TEST_SDK)), 'global.json': MTP_GLOBAL_JSON, 'tests/global.json': '{ "sdk": { "version": "8.0.100" } }' } },
  { name: 'a runner in small letters', files: { [PROJECT]: project(packages('NUnit')), 'global.json': '{"TEST":{"other":1,"Runner":"microsoft.testing.platform"}}' } },
  underMtp('assertions of xunit.v3 only', packages('xunit.v3.assert', 'xunit.v3.extensibility.core')),
  underMtp('NUnit only', packages('NUnit')),
  underMtp('NUnit and its adapter, without its runner', packages('NUnit', 'NUnit3TestAdapter')),
  underMtp('MSTest.TestFramework only', packages('MSTest.TestFramework')),
  underMtp('xunit.v3', packages('xunit.v3')),
  underMtp('xunit.v3.mtp-v1', packages('xunit.v3.mtp-v1')),
  underMtp('xunit.v3.core.mtp-v2', packages('xunit.v3.core.mtp-v2')),
  underMtp('NUnit, its adapter and its runner', properties('<EnableNUnitRunner>true</EnableNUnitRunner>') + packages('NUnit', 'NUnit3TestAdapter')),
  underMtp('MSTest and its runner', properties('<EnableMSTestRunner>true</EnableMSTestRunner>') + packages('MSTest')),
  underMtp('MSTest.TestAdapter and its runner', properties('<EnableMSTestRunner>true</EnableMSTestRunner>') + packages('MSTest.TestAdapter', 'MSTest.TestFramework')),
  underMtp('xunit.v3, a library', properties('<OutputType>Library</OutputType>') + packages('xunit.v3')),
  underMtp('TUnit, a library', properties('<OutputType> library </OutputType>') + packages('TUnit')),
  underMtp('the test SDK, a library', properties('<OutputType>Library</OutputType>') + packages(TEST_SDK)),
];

const TESTED = '[Fact] public void T() { }';
/** `A`, whose test has this code in it, and `B` after it. */
const inTest = (code: string): string => `class A { [Fact] public void T() { ${code} } }\nclass B { ${TESTED} }`;

/** One rule of the reading of C# each, with the test classes that are there: the unit tests hold the reader to them. */
export const READING: ReadonlyArray<{ name: string; framework?: DotnetTestFramework; source: string; classes: readonly string[] }> = [
  { name: 'a text in a hole', source: inTest('var s = $"{(on ? "{" : "a")}";'), classes: ['A', 'B'] },
  { name: 'a verbatim text in the hole of a verbatim one', source: inTest('var s = $@"{F(@"{""")}";'), classes: ['A', 'B'] },
  { name: 'a raw text in the hole of a raw one', source: inTest('var s = $"""{F("""{""")}""";'), classes: ['A', 'B'] },
  { name: 'a raw text in a hole of two braces', source: inTest('var s = $$"""{ {{F("""}} {""")}} """;'), classes: ['A', 'B'] },
  { name: 'fewer braces than dollars open no hole', source: inTest('var s = $$$$"""{{{ " {{{{F("""{""")}}}} """;'), classes: ['A', 'B'] },
  { name: 'two braces open no hole, a third one does', source: inTest('var s = $"{{ "; var t = $"{{{F("{")}}}";'), classes: ['A', 'B'] },
  { name: 'texts in the holes of texts in holes', source: inTest('var s = $"{F($"{F("{")}")}";'), classes: ['A', 'B'] },
  { name: 'more braces than dollars: the last ones open a hole', source: inTest('var s = $$"""{{{F("""{""")}}}""";'), classes: ['A', 'B'] },
  { name: 'a character in a hole', source: inTest(`var s = $"{(c == '"' ? 1 : 2)}";`), classes: ['A', 'B'] },
  { name: 'comments and a line end in a hole', source: inTest('var s = $"{x /* " { */ + // " {\n 1}";'), classes: ['A', 'B'] },
  { name: 'brackets in a hole', source: inTest('var s = $"{F(new { X = "a" }, "{")}";'), classes: ['A', 'B'] },
  { name: 'a format in a hole', source: inTest('var s = $"{d:HH\\"h\\"mm}";'), classes: ['A', 'B'] },
  { name: 'every line end of C#', source: ['\n', '\r', '\u0085', '\u2028', '\u2029', ''].map((end, i) => `class A${i} { ${TESTED} } // {${end}`).join(''), classes: ['A0', 'A1', 'A2', 'A3', 'A4', 'A5'] },
  { name: 'every kind of character in a name', source: `class A\u2163\u0663\u0301\u0903\u203f { ${TESTED} }`, classes: ['A\u2163\u0663\u0301\u0903\u203f'] },
  { name: 'an escape that cannot be in a name', source: `class A\\u007cB { ${TESTED} }`, classes: ['A'] },
  { name: 'escapes, an at sign and an invisible character in names', source: `namespace N.\\u0041 { class Tes\\U00000074s { ${TESTED} } class @where { ${TESTED} } class C\u00adD { ${TESTED} class wh\\u0065re { ${TESTED} } } }`, classes: ['N.A.Tests', 'N.A.where', 'N.A.CD', 'N.A.CD+where'] },
  { name: 'blanks that are not ASCII', source: `class\u00a0A\u3000{\u2002\ufeff${TESTED} }`, classes: ['A'] },
  { name: 'a region whose name looks like code', source: `namespace N {\n  #region } /* "\nclass A { ${TESTED} }\n# endregion\n}`, classes: ['N.A'] },
  { name: 'a comment that begins with a slash', source: `/*/ class Not { ${TESTED} } */ class A { ${TESTED} }`, classes: ['A'] },
  { name: 'text that is never compiled', source: `#if false // for now\nIt's } not """ code /*\n#if X\n#else\n#endif\nclass Not { ${TESTED}\n#endif\nclass A { ${TESTED} }`, classes: ['A'] },
  { name: 'code beside text that is never compiled', source: `#if false\n/*\n#else\nclass A { ${TESTED} }\n#endif\n#if X\nclass B { ${TESTED} }\n#elif (false)\n/*\n#endif\nclass C { ${TESTED} }`, classes: ['A', 'B', 'C'] },
  { name: 'blanks around the mark of a directive', source: `  # if false\nclass Not { ${TESTED}\n    #if X\n    #  else\n    # endif\n  #\tendif\nclass A { ${TESTED} }`, classes: ['A'] },
  { name: 'text that is never compiled, before another condition', source: `#if false\n"""\n#elif X\nclass A { ${TESTED} }\n#endif`, classes: ['A'] },
  { name: 'a condition that only begins with false', source: `#if false || X\nclass A { ${TESTED} }\n#endif`, classes: ['A'] },
  { name: 'a class that every branch opens', source: `#if X\nclass A : One {\n#elif Y\nclass A : Two {\n#else\nclass A {\n#endif\n${TESTED} }\nclass B { ${TESTED} }`, classes: ['A', 'B'] },
  { name: 'a class that each of two branches opens', source: `#if X\nclass A : One {\n#elif Y\nclass A : Two {\n#endif\n${TESTED} }\nclass B { ${TESTED} }`, classes: ['A', 'B'] },
  { name: 'branches in a branch', source: `#if X\nclass A : One {\n#if Y\nvoid M() { }\n#endif\n#else\nclass A {\n#endif\n${TESTED} }\nclass B { ${TESTED} }`, classes: ['A', 'B'] },
  { name: 'a namespace under each of two conditions: the last one counts', source: `#if X\nnamespace N.X;\n#endif\n#if !X\nnamespace N.Y;\n#endif\nclass A { ${TESTED} }`, classes: ['N.Y.A'] },
  { name: 'a class that every branch closes', source: `namespace N {\nclass A {\n#if X\n${TESTED} }\n#else\n}\n#endif\nclass B { ${TESTED} }\n}`, classes: ['N.A', 'N.B'] },
  { name: 'a class that every branch names: the last one counts', source: `#if X\nclass A<T>\n#elif Y\nabstract class B\n#else\nclass C\n#endif\n{ ${TESTED} }`, classes: ['C'] },
  { name: 'an attribute that every branch ends', source: `class A {\n[Fact\n#if X\n(Skip = "x")]\n#else\n]\n#endif\npublic void T() { } }`, classes: ['A'] },
  { name: 'branches of no condition', source: `#else\nclass A { ${TESTED} }\n#endif\n#elif X\nclass B { ${TESTED} }`, classes: ['A', 'B'] },
  { name: 'braces and semicolons in the header of a class', source: `class A(int x) : Base(new[] { x }, () => { F(); }) { ${TESTED} }\nclass B { ${TESTED} }`, classes: ['A', 'B'] },
  { name: 'a bracket closed after a word that can begin a declaration', source: `class A { void M() { F(record as B); } ${TESTED} }\nclass C { ${TESTED} }`, classes: ['A', 'C'] },
  { name: 'a class with two constraints', source: `class A<T, U> where T : class where U : struct { ${TESTED} }\nclass B { ${TESTED} }`, classes: ['A', 'B'] },
  {
    name: 'words that declare no class that inherits tests',
    source: `class A
{
    void M<T, U>() where T : class where U : XTests { var record = on ? new Other() : new XTests(); }
    bool N => record.On ? new Other() : new XTests();
    void O() { F(record as Other); using var x = a < b ? c : new XTests { }; }
    string P => @class A : XTests;
}
class BTests : X { }`,
    classes: ['BTests'],
  },
  { name: 'another name for a test attribute', source: 'using Caso = Xunit.FactAttribute;\nusing Outro = System.ObsoleteAttribute;\nclass A { [Caso] void T() { } }\nclass B { [Outro] void T() { } }', classes: ['A'] },
  { name: 'classes named like test classes, with a base class', source: 'class ATest : X { } class BTests : X { } class CSpec : X { } class DSpecs : X { } class Contest : X { } class TestsOf : X { } class Tests { }', classes: ['ATest', 'BTests', 'CSpec', 'DSpecs'] },
  { name: 'base classes named like test classes', source: 'class A : XTest { } class B : XTests { } class C : XSpec { } class D : XSpecs { } class E : TestsBase { } class F : XSpecBase { } class G : Contest { } class H : Base { } class I : TestsOf { }', classes: ['A', 'B', 'C', 'D', 'E', 'F'] },
  {
    name: 'the ways to write a base class',
    source: 'namespace N; class A : M.XTests<int, Other> { } class B : global::M.XTests { } class C(int x) : XTests(x), IOther { } class D<T> : XTests<T> where T : Other { } record E : XTests; class F() : XTests; record class G : @XTests { } class H : Outer<int>.XTests { }',
    classes: ['N.A', 'N.B', 'N.C', 'N.D', 'N.E', 'N.F', 'N.G', 'N.H'],
  },
  { name: 'a lambda between the base class and an interface', source: 'class A() : XTests(x => x.Y), IDisposable { }', classes: ['A'] },
  { name: 'test classes that are not the base class', source: 'class A : Other<XTests> { } class B : Other(new XTests()) { } class C : Other, XTests { } class D<T> where T : XTests { } class E<T> : Other where T : XTests { } class F(XTests x) { }', classes: [] },
  { name: 'an interface is not a base class', source: 'class ATests : IDisposable { } class B : IStorageTests { } class CTests : I\u00c1rvore { } class D : IOTests { } class E : IntegrationTests { }', classes: ['D', 'E'] },
  { name: 'only classes inherit tests, and not the abstract and the static ones', source: 'public abstract class ATests : XTests { } static class BTests : XTests { } struct CTests : X { } record struct DTests : X { } interface ETests : X { }', classes: [] },
  { name: 'nested classes that inherit tests', source: 'class Outer { abstract class ATests : XTests { } class BTests : XTests { } }', classes: ['Outer+BTests'] },
  { name: 'an abstract class leaves its tests to the classes that derive from it', source: `abstract class XTests { ${TESTED} public abstract int X { get; } }\nclass A : XTests { }`, classes: ['A'] },
  { name: 'only an abstract class', source: `public abstract class XTests { ${TESTED} }\nclass Helper { }`, classes: [] },
  { name: 'a class that is abstract in one of its parts', source: `partial class A { ${TESTED} }\nabstract partial class A { }\nclass B { ${TESTED} }`, classes: ['B'] },
  { name: 'a generic abstract class, and a class of the same name', source: `abstract class XTests<T> { ${TESTED} }\nclass XTests : XTests<int> { }`, classes: ['XTests'] },
  { name: 'an abstract class with fewer type parameters', source: `abstract class XTests<T> { ${TESTED} }\nclass XTests<T, U> : XTests<T> { }`, classes: ['XTests'] },
  { name: 'an abstract member does not make the next class abstract', source: `abstract class X { public abstract void M(); class A { ${TESTED} } }`, classes: ['X+A'] },
  { name: 'a static class runs its own tests', source: `static class A { ${TESTED} }`, classes: ['A'] },
  { name: 'a class and a generic one of the same name', source: `class A { ${TESTED} }\nclass A<T> { ${TESTED} }`, classes: ['A'] },
  { name: 'a generic class and another one of the same name', source: `class A<T> { ${TESTED} }\nclass A { ${TESTED} }`, classes: ['A'] },
  { name: 'a generic class in a generic class', source: `class A<T> { class B<U> { ${TESTED} } }`, classes: ['A+B'] },
  { name: 'only one part of a class has what makes it a test class', source: `partial class A { ${TESTED} }\npartial class A { }\npartial class BTests : X { }\npartial class BTests { }\nabstract partial class C { ${TESTED} }\npartial class C { }`, classes: ['A', 'BTests'] },
  { name: 'an attribute in a method is one of its class', source: 'class A { void M() { [LongTest] void F() { } } }\nclass B { }', classes: ['A'] },
  { name: 'an attribute in no class, and a variable that is disposed of', source: '[assembly: LongTest]\nclass A { void M() { using var x = new X { }; } }', classes: ['A'] },
  {
    name: 'a class without tests that names one in brackets, and a class with a test after such brackets',
    source: `class A { object x = new() { [Kind.Test] = 1 }; int M(int[] x) => x switch { [Test] => 1, _ => 2 }; }\nclass B { int[][] x = { [Test] }; int N => new[] { 1 }[Test]; ${TESTED} }`,
    classes: ['B'],
  },
  {
    name: 'TUnit: a class inherits tests only when it says so, whatever its name',
    framework: 'tunit',
    source: `abstract class XTests { ${TESTED} }\nclass ATests : XTests { }\n[InheritsTests] class BTests : XTests { }\n[InheritsTests] class C : X { }\nclass D : XTests { ${TESTED} }\nclass ETests : BTests { }`,
    classes: ['BTests', 'C', 'D'],
  },
  {
    name: 'TUnit: the ways to say so',
    framework: 'tunit',
    source: `[InheritsTestsAttribute] class A : X { }
[global::TUnit.Core.InheritsTests()] public sealed class B : X { }
[Category("x"), InheritsTests] class C : X { }
[InheritsTests]
[Category("x")] class D<T> : X<T> { }
[InheritsTests] partial class E;
partial class E : X { }
class F { [InheritsTests] class G : X { } class HTests : X { } }
[InheritsTests] record I : X;
#if X
[InheritsTests]
#endif
class J : X { }`,
    classes: ['A', 'B', 'C', 'D', 'E', 'F+G', 'I', 'J'],
  },
  {
    name: 'TUnit: what does not say so',
    framework: 'tunit',
    source: `[InheritsTests] abstract class ATests : X { }
[InheritsTests] class B : X { }
class CTests : X { }
[NeverInheritsTests, InheritsTestsLater] class DTests : X { }
[Other(typeof(InheritsTests))] class ETests : X { }
class FTests : X { object x = new() { [Kind.InheritsTests] = 1 }; }`,
    classes: ['B'],
  },
  { name: 'an attribute that only TUnit has', framework: 'nunit', source: '[InheritsTests] class A : X { } class BTests : X { }', classes: ['BTests'] },
];

export const SOURCES: ReadonlyArray<{ name: string; framework?: DotnetTestFramework; source: string }> = [
  { name: 'a file-scoped namespace', source: 'namespace A.B;\npublic class CalcTests { [Fact] public void T() {} }' },
  {
    name: 'namespaces in blocks, braces in texts and characters, a class outside them',
    source: `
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
public abstract class Global { [TestMethod] public void T() {} }
`,
  },
  {
    name: 'nested, partial and generic classes, comments, interpolated and verbatim texts',
    source: `
using Xunit;
namespace Calc.Tests;

// public class Commented { [Fact] public void T() {} }
public partial class Outer
{
    public class Fixture { public int Value => 1; }

    public class Inner
    {
        [Theory, InlineData(1)]
        public void T(int x) { var s = $"{x} {{ \\" }}"; var v = @"a "" }"; }
    }

    [Fact] public void Top() {}
}

public partial class Outer { [Fact] public void More() {} }

public record Data(int X);
public class Generic<T> where T : class { [Fact] public void T1() {} }
`,
  },
  {
    name: 'raw texts with braces, quotes and code in them',
    source: `
namespace N;
public class Raw
{
    const string A = """{ "a": 1 """;
    const string B = """"
        class NotOne { [Fact] void T() { """ } }
        """";
    string C(int x) => $$"""
        { "x": {{x}} }}}
        """;
    [Fact] public void T() {}
}
public class After { [Fact] public void T() {} }
`,
  },
  {
    name: 'every kind of text and character',
    source: `
namespace N;
class Texts
{
    string a = "", b = @"", c = $"", d = $@"C:\\{1}\\", e = $@"""}""", f = "\\\\", g = "\\"}", h = @"\\", i = $"{(true ? "{" : "}")}";
    char q = '"', r = '\\'', s = '\\\\', t = '{', u = '\\u007b';
    // it's a comment with a " quote and a {
    /* and another: " ' { */
    int slash = 4 / 2; // }
    [Test] void T() { }
}
class Later { [Test] void T() { } }
`,
  },
  {
    name: 'verbatim interpolated texts, the prefix in either order',
    source: `
namespace N;
class A { [Fact] void T() { var s = @$"c:\\{1} ""}"" {{\\"; } }
class B { [Fact] void T() { var s = $@"c:\\{1} ""}"" {{\\"; var e = @$""; } }
class C { [Fact] void T() { } }
`,
  },
  {
    name: 'verbatim texts that begin with a quote',
    source: `
namespace N;
class A { [Fact] void T() { var s = @""""; } }
class B { [Fact] void T() { var s = @"""x"" {"; } }
class C { [Fact] void T() { var s = $@""""; } }
class D { [Fact] void T() { var s = $@"""x"" {{"; } }
class E { [Fact] void T() { var s = @$""""; } }
class F { [Fact] void T() { var s = @$"""x"" {{"; } }
class G { [Fact] void T() { } }
`,
  },
  {
    name: 'raw texts with a quote in them, and any number of dollars',
    source: `
namespace N;
class A { [Fact] void T() { var s = """{ " """; } }
class B { [Fact] void T() { var s = $"""{x} " """; } }
class C { [Fact] void T() { var s = $$"""{ {{x}} " """; } }
class D { [Fact] void T() { } }
`,
  },
  {
    name: 'a text that is not closed ends with its line',
    source: 'namespace N;\nclass A {\n  string s = "open {\n  ;\n  char c = \'{\n  ;\n  [Fact] void T() { }\n}\nclass B { [Fact] void T() { } }',
  },
  { name: 'a comment that is not closed', source: 'namespace N;\nclass A { [Fact] void T() { } }\n/* class B { [Fact] void T() { } }' },
  {
    name: 'records, structs, interfaces and primary constructors',
    source: `
namespace N;
public record class RecordClass(int X) { [Fact] public void T() {} }
public readonly record struct RecordStruct(int X) { [Fact] public void T() {} }
public record Plain { [Fact] public void T() {} }
public struct Value { [Fact] public void T() {} }
public interface IContract { [Fact] void T() {} }
public class Primary(Fixture fixture) : Base<int>(fixture), IClassFixture<Fixture> { [Fact] public void T() {} }
public record Empty;
public class Semicolon;
public class Last { [Fact] public void T() {} }
`,
  },
  {
    name: 'words that look like declarations',
    source: `
namespace N;
public class Words
{
    int éclass = 0; string @class = "x"; int record = 1;
    void M<T>() where T : class, new() { foreach (var record in new[] { 1 }) { } }
    T Get<T>() where T : struct { return default; }
    [Fact] public void T() { var type = typeof(Words); }
}
public class @event { [Fact] public void T() {} }
`,
  },
  {
    name: 'names that are not ASCII',
    source: `
namespace \u00dcn\u00ef.\u00c7\u00f6d\u00e9
{
    public class \u00c4u\u00dfere
    {
        public class \u5185\u90e8Tests { [Test] public void T() {} }
    }
    public class @\u0394\u03bf\u03ba\u03b9\u03bc\u03ae_1 { [Test] public void T() {} }
}
`,
  },
  { name: 'a file-scoped namespace that is not ASCII', source: 'namespace C\u00e1lculo.Testes;\npublic class C\u00e1lculoTests { [Fact] public void Soma() {} }' },
  { name: 'blanks inside a namespace', source: 'namespace A . B\n  .C\n{ class T1 { [Test] void T() { } } }' },
  {
    name: 'generic classes, and classes nested in them',
    source: `
namespace N;
public class G<T> { [Test] public void T1() {} public class Inner { [Test] public void T2() {} public class Deep { [Test] public void T3() {} } } }
public class Pair <A, B> { [Test] public void T4() {} }
public class Plain { [Test] public void T5() {} class Open<T> { [Test] public void T6() {} } }
`,
  },
  { name: 'the attribute is in no class: every class', source: '[Fact]\nnamespace N;\npublic class A {}\npublic class B {}\npublic class A {}' },
  { name: 'no attribute', source: 'namespace N; public class A { [Obsolete] void T() { } }' },
  { name: 'only the class that has the attribute', source: 'namespace N; class A { class B { [Fact] void T() { } } void H() { } } class C { }' },
  { name: 'one class in two files\' worth of namespaces', source: 'namespace N { class A { [Fact] void T() { } } }\nnamespace M { class A { [Fact] void T() { } } }\nnamespace N { class A { [Fact] void U() { } } }' },
  { name: 'Windows line ends and directives', source: 'namespace N;\r\n#region [Fact] }\r\n#if DEBUG\r\nclass A\r\n{\r\n#endif\r\n  [Fact]\r\n#pragma warning disable\r\n  void T() { }\r\n}\r\n#endregion\r\n' },
  { name: 'too many closing braces', source: 'namespace N { class A { [Fact] void T() { } } } } } class B { [Fact] void T() { } }' },
  { name: 'nothing', source: '' },
  ...READING,
];

const inClass = (attribute: string): string => `public class C { ${attribute} public void T() {} }`;

/** Sources that only name a test attribute in brackets: those of an index, of a list or of a pattern. */
export const NAMED_IN_BRACKETS: readonly string[] = [
  ...[
    'object x = new() { [Kind.Test] = 1 };', 'object x = new X(1) { [Kind.Test, 1] = { 1 } };', 'object x = new X { Y = { [Kind.Test] = 1 } };', 'object x = new X { { [Test], 1 } };',
    'object x = new() { [Kind.Test] /* c */\n#pragma warning disable X\n= 1 };', 'int[][] x = { [Test], [Test] };', 'int[][] x = { [Test] };', 'int[][] x = new int[][] { [Test] };',
    'int N => new[] { 1, 2 }[Test];', 'int N => new[] { "a", "b" }[Test].Length;', 'void M() { N(new[] { 1, 2 }[Test]); }',
  ].map(member => `class A { ${member} }`),
  ...['[Test]', '[Test, Fact]', '[Test] when x.Length > 1', '[Test] or [2]', '[Test] and [_]', '[Test] y', '[Test, ..] y when y.Length > 1'].map(
    pattern => `class A { int M(int[] x) => x switch { ${pattern} => 1, _ => 2 }; }`),
  'class A { int M(int[] x) => x switch // {\n#nullable disable\n{ [Test] => 1, _ => 2 }; }',
];

/** Sources that apply a test attribute, and sources that only look like it. */
export const ATTRIBUTES: readonly string[] = [
  ...[
    '[Fact]', '[Theory]', '[Test]', '[TestCase(1, 2)]', '[TestMethod]', '[DataTestMethod]', '[TestCaseSource(nameof(Cases))]', '[Xunit.Fact]', '[FactAttribute]', '[global::Xunit.FactAttribute]', '[global :: NUnit . Framework . Test]',
    '[Category("x"), Test]', '[ Test ]', '[Test, Category("x")]', '[Obsolete][Test]', '[Obsolete] /* c */ [Test]', '[method: Test]', '[method: Obsolete, Test]', '[TestCase(new[] { 1, 2 }, "a]b")]', '[InlineData("x"), Theory]',
    '[Category("x"),\n   Test]', '\n#if DEBUG\n  [Test]\n#endif\n ', '[Fact(Skip = "no")]', '[Fact<int>]',
    '[fact]', '[Facts]', '[TestFixture]', '[TestClass]', '[Testing]', '[InlineData("x, Test")]', '[InlineData(1, Test)]', '[Test.Other]', '[Obsolete("[Test]")]', '[MyFact]', '[My_Test]', '[Test1]', '[\u00c9Test]', '[return: NotNull]', '[]',
    '[SkippableFact]', '[StaFactAttribute]', '[Wpf.WpfTheory]', '[RetryFact(3)]', '[STATestMethod]', '[TestCase<int>(1)]', '[TestCase<(int, List<string>)>(1), Other]', '[X::Fact]', '[@Fact]', '[F\\u0061ct]', '[Other(1 < 2), Fact]', '[Other<int[]>, Fact]',
    '[Latest]', '[Contest]', '[Protest(1)]', '[Artifact]', '[Other<Fact>]', '[Other(typeof(Fact))]', '[Attribute]', '[FactAttributes]',
  ].map(inClass),
  '// [Fact]\npublic class C {}', '/* [Test] */ class C {}', 'class C { string s = "[Fact]"; }', 'class C { string s = @"\n[Fact]"; }', 'class C { string s = @""""; [Fact] void T() { } }', '[Testing] class C {}', '[Fact] class C {}', '#region [Fact]\n',
  'class C { void T() { var a = new[] { x, Test, y }; } }', 'class C { void T() { M(a, Test); } }', 'class C { void T() { var v = grid[x, Test]; } }', 'class C { void T() { grid[Test] = 1; } }',
  'class C { object o = new Dictionary<Kind, string> { [Kind.Other] = "a", [Kind.UnitTest] = "b" }; }', 'class C { void T() { var t = (x, Test); } }',
  'class C { int[] a = [Test]; }', 'class C { void M([Test] int x) { } }', 'class C { void T() { var f = [Fact] () => 1; } }', 'class C { void T() { M([Fact]); } }', '',
  ...NAMED_IN_BRACKETS,
  'class C { [Test] (int, int) T() => (1, 2); }', 'class C { [Test][Other] void T() { } }', 'class C { [Test]\n#region X\nvoid T() { } }', 'class C { int @switch { [Test] get; } }',
  'class C { void M(int x) { switch (x) { case 1: { [LongTest] void F() { } break; } } } }', 'class C { void M() { N(() => { [LongTest] void F() { } }); } }',
];

const TEST = (name: string): string => `namespace N;\npublic class ${name} { [Fact] public void T() { } }\n`;

/** The files of one project and around it, for `isTestSourceFile` and `testTypesOf`. */
export const TREE: { projectDir: string; files: Files; asked: readonly string[] } = {
  projectDir: 'tests/Calc.Tests',
  files: {
    'tests/Calc.Tests/AddTests.cs': TEST('AddTests'),
    'tests/Calc.Tests/Upper.CS': TEST('Upper'),
    'tests/Calc.Tests/Helper.cs': 'namespace N;\n// [Fact]\npublic class Helper { }\n',
    'tests/Calc.Tests/Notes.txt': TEST('Notes'),
    'tests/Calc.Tests/Deep/SubTests.cs': TEST('SubTests'),
    'tests/Calc.Tests/Deep/AddTests.cs': TEST('AddTests'),
    'tests/Calc.Tests/Deep/Generated/GeneratedTests.cs': TEST('GeneratedTests'),
    'tests/Calc.Tests/bin/Debug/OldTests.cs': TEST('OldTests'),
    'tests/Calc.Tests/Deep/OBJ/OldTests.cs': TEST('UpperObj'),
    'tests/Calc.Tests/obj/OldTests.cs': TEST('OldObj'),
    'tests/Calc.Tests/bin.cs': TEST('Bin'),
    'tests/Calc.Tests.Other/OtherTests.cs': TEST('OtherTests'),
    'tests/Calc.Tests/Contracts/StorageContract.cs': 'namespace N;\npublic abstract class StorageContract { [Fact] public void Reads() { } }\n',
    'tests/Calc.Tests/Contracts/SqlStorageTests.cs': 'namespace N;\npublic class SqlStorageTests : StorageContract { }\n',
    'tests/Calc.Tests/Contracts/SqlStorage.cs': 'namespace N;\npublic class SqlStorage : Storage { }\n',
    'tests/Calc.Tests/Generic/ListTests.cs': TEST('ListTests'),
    'tests/Calc.Tests/Generic/ListTestsOfT.cs': TEST('ListTests<T>'),
  },
  asked: [
    'tests/Calc.Tests/AddTests.cs', 'tests/Calc.Tests/Upper.CS', 'tests/Calc.Tests/Helper.cs', 'tests/Calc.Tests/Notes.txt', 'tests/Calc.Tests/Deep/SubTests.cs', 'tests/Calc.Tests/bin/Debug/OldTests.cs',
    'tests/Calc.Tests/Deep/OBJ/OldTests.cs', 'tests/Calc.Tests/obj/OldTests.cs', 'tests/Calc.Tests/bin.cs', 'tests/Calc.Tests.Other/OtherTests.cs', 'tests/Calc.Tests/Gone.cs', 'tests/Calc.Tests', 'tests/Calc.Tests/Deep',
    'tests/Calc.Tests/Contracts/StorageContract.cs', 'tests/Calc.Tests/Contracts/SqlStorageTests.cs', 'tests/Calc.Tests/Contracts/SqlStorage.cs',
  ],
};

export const SELECTIONS: ReadonlyArray<{ name: string; paths: readonly string[]; exclude: readonly string[] }> = [
  { name: 'one file', paths: ['tests/Calc.Tests/AddTests.cs'], exclude: [] },
  { name: 'a directory', paths: ['tests/Calc.Tests/Deep'], exclude: [] },
  { name: 'a directory, with an exclusion', paths: ['tests/Calc.Tests/Deep'], exclude: ['**/Generated/**'] },
  { name: 'the project, without build output', paths: ['tests/Calc.Tests'], exclude: [] },
  { name: 'a file and the directory that holds it, in the order given', paths: ['tests/Calc.Tests/Deep/SubTests.cs', 'tests/Calc.Tests/Deep', 'tests/Calc.Tests/AddTests.cs'], exclude: [] },
  { name: 'a file without tests and one that is gone', paths: ['tests/Calc.Tests/Helper.cs', 'tests/Calc.Tests/Gone.cs'], exclude: [] },
  { name: 'nothing', paths: [], exclude: [] },
  { name: 'a class and a generic one of the same name, each in a file', paths: ['tests/Calc.Tests/Generic/ListTests.cs', 'tests/Calc.Tests/Generic/ListTestsOfT.cs'], exclude: [] },
  { name: 'an abstract class: its tests run with the classes that derive from it', paths: ['tests/Calc.Tests/Contracts/StorageContract.cs'], exclude: [] },
  { name: 'a class that inherits its tests', paths: ['tests/Calc.Tests/Contracts/SqlStorageTests.cs'], exclude: [] },
  { name: 'the directory of an abstract class and of one that derives from it', paths: ['tests/Calc.Tests/Contracts'], exclude: [] },
];

const CSHARP = '{9A19103F-16F7-4668-BE54-9A1E7A4F7556}';
const entry = (name: string, path: string, type = CSHARP): string => `Project("${type}") = "${name}", "${path}", "{590483DE-DC0C-431E-B238-1F53888B84AF}"`;

export const SOLUTIONS: ReadonlyArray<{ name: string; path: string; text: string }> = [
  {
    name: '.sln',
    path: 'Calc.sln',
    text: [
      '', 'Microsoft Visual Studio Solution File, Format Version 12.00', '# Visual Studio Version 17',
      entry('Calc', 'src\\Calc\\Calc.csproj'), 'EndProject', entry('tests', 'tests', '{2150E333-8FDC-42A3-9474-1A3956D46DE8}'), 'EndProject',
      entry('Calc.Tests', 'tests\\Calc.Tests\\Calc.Tests.csproj'), '\tProjectSection(ProjectDependencies) = postProject', '\t\t{195BA372-0D4F-47FF-B623-DC02915BBF73} = {195BA372-0D4F-47FF-B623-DC02915BBF73}', '\tEndProjectSection', 'EndProject',
      entry('Native', 'native\\Native.vcxproj'), 'EndProject', entry('Web', 'web\\Web.CSPROJ'), 'EndProject', `  ${entry('Indented', 'lib\\Shared Code\\Shared.csproj')}`, 'EndProject', `# ${entry('Off', 'off\\Off.csproj')}`, 'Global', 'EndGlobal', '',
    ].join('\r\n'),
  },
  { name: '.sln with slashes and Unix line ends, in a directory', path: 'build/All.sln', text: `${entry('A', '../src/A/A.csproj')}\nEndProject\n${entry('B', './B.csproj')}\nEndProject\n` },
  {
    name: '.slnx',
    path: 'Calc.slnx',
    text: `<Solution>
  <Folder Name="/tests/">
    <Project Path="tests/Calc.Tests/Calc.Tests.csproj" />
  </Folder>
  <Project Path="src\\Calc\\Calc.csproj" Type="Classic C#" />
  <Project Type='x'
           Path='src/Two Lines/T.csproj' />
  <Project Path="docs/docs.shproj" />
  <!-- <Project Path="old/Old.csproj" /> -->
</Solution>`,
  },
  { name: '.sln that is XML', path: 'Calc.sln', text: '  <Solution><Project Path="a/A.csproj" /></Solution>' },
  { name: 'an empty .sln', path: 'Calc.sln', text: '' },
];
