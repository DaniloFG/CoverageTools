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

export const SOURCES: ReadonlyArray<{ name: string; source: string }> = [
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
];

const inClass = (attribute: string): string => `public class C { ${attribute} public void T() {} }`;

/** Sources that apply a test attribute, and sources that only look like it. */
export const ATTRIBUTES: readonly string[] = [
  ...[
    '[Fact]', '[Theory]', '[Test]', '[TestCase(1, 2)]', '[TestMethod]', '[DataTestMethod]', '[TestCaseSource(nameof(Cases))]', '[Xunit.Fact]', '[FactAttribute]', '[global::Xunit.FactAttribute]', '[global :: NUnit . Framework . Test]',
    '[Category("x"), Test]', '[ Test ]', '[Test, Category("x")]', '[Obsolete][Test]', '[Obsolete] /* c */ [Test]', '[method: Test]', '[method: Obsolete, Test]', '[TestCase(new[] { 1, 2 }, "a]b")]', '[InlineData("x"), Theory]',
    '[Category("x"),\n   Test]', '\n#if DEBUG\n  [Test]\n#endif\n ', '[Fact(Skip = "no")]', '[Fact<int>]',
    '[fact]', '[Facts]', '[TestFixture]', '[TestClass]', '[Testing]', '[InlineData("x, Test")]', '[InlineData(1, Test)]', '[Test.Other]', '[Obsolete("[Test]")]', '[MyFact]', '[My_Test]', '[Test1]', '[\u00c9Test]', '[return: NotNull]', '[]',
  ].map(inClass),
  '// [Fact]\npublic class C {}', '/* [Test] */ class C {}', 'class C { string s = "[Fact]"; }', 'class C { string s = @"\n[Fact]"; }', 'class C { string s = @""""; [Fact] void T() { } }', '[Testing] class C {}', '[Fact] class C {}', '#region [Fact]\n',
  'class C { void T() { var a = new[] { x, Test, y }; } }', 'class C { void T() { M(a, Test); } }', 'class C { void T() { var v = grid[x, Test]; } }', 'class C { void T() { var t = (x, Test); } }',
  'class C { int[] a = [Test]; }', 'class C { void M([Test] int x) { } }', 'class C { void T() { var f = [Fact] () => 1; } }', 'class C { void T() { M([Fact]); } }', '',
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
  },
  asked: [
    'tests/Calc.Tests/AddTests.cs', 'tests/Calc.Tests/Upper.CS', 'tests/Calc.Tests/Helper.cs', 'tests/Calc.Tests/Notes.txt', 'tests/Calc.Tests/Deep/SubTests.cs', 'tests/Calc.Tests/bin/Debug/OldTests.cs',
    'tests/Calc.Tests/Deep/OBJ/OldTests.cs', 'tests/Calc.Tests/obj/OldTests.cs', 'tests/Calc.Tests/bin.cs', 'tests/Calc.Tests.Other/OtherTests.cs', 'tests/Calc.Tests/Gone.cs', 'tests/Calc.Tests', 'tests/Calc.Tests/Deep',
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
