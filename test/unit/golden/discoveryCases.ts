import { DEFAULT_SETTINGS, type Settings } from '../../../src/settings';
import type { Files } from './fs';

export interface Folder { path: string; settings?: Partial<Settings> }

/** What changes in the files, and the path that is then given to `refreshFile`, as the watcher spells it. */
export interface Step { write?: Files; remove?: readonly string[]; path: string }

export interface Scenario {
  name: string;
  files: Files;
  /** The workspace folders; the root with the default settings when omitted. */
  folders?: readonly Folder[];
  /** The paths given to `resolveTarget`, directories with a final `/`; every file and directory there is when omitted. */
  ask?: readonly string[];
  refresh?: readonly Step[];
}

const node = (name: string | undefined, test: string): string => JSON.stringify({ name, scripts: { test } });
const JEST = (name?: string): string => node(name, 'jest');
const VITEST = (name?: string): string => node(name, 'vitest');
const MOCHA = (name?: string): string => node(name, 'mocha');
const VSTEST_CSPROJ = '<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /><PackageReference Include="xunit" /></ItemGroup></Project>';
const MTP_CSPROJ = '<Project Sdk="MSTest.Sdk/3.6.4" />';
const MTP_UNKNOWN_CSPROJ =
  '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><IsTestProject>true</IsTestProject><UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner></PropertyGroup></Project>';
const LIBRARY_CSPROJ = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>';
const TEST_CS = 'public class CalcTests { [Fact] public void Adds() { } }';
const HELPER_CS = 'public static class Helper { /* [Fact] */ public static string S = "[Fact]"; }';
const PY_TEST = 'def test_a():\n    assert True\n';
const sln = (...projects: string[]): string =>
  projects.map((p, i) => `Project("{9A19103F-16F7-4668-BE54-9A1E7A4F7556}") = "P${i}", "${p}", "{${i}}"\r\nEndProject\r\n`).join('');

const root = (settings: Partial<Settings>): Folder[] => [{ path: '.', settings }];
const excluding = (...globs: string[]): Partial<Settings> => ({ exclude: [...DEFAULT_SETTINGS.exclude, ...globs] });
/** One case for each value of `nestedProjects`. */
const nesting = (name: string, files: Files, settings: Partial<Settings> = {}): Scenario[] =>
  (['inner', 'outer'] as const).map(nestedProjects => ({ name: `${name}: ${nestedProjects}`, files, folders: root({ ...settings, nestedProjects }) }));

const EXCLUDED: Files = {
  'package.json': JSON.stringify({ name: 'root' }),
  'node_modules/dep/package.json': JEST('dep'),
  'node_modules/dep/a.test.js': '',
  'vendor/lib/package.json': JEST('vendored'),
  'vendor/lib/a.test.js': '',
  'src/bin/x/test_a.py': PY_TEST,
};
const PYTHON_UNDER_CUSTOM: Files = { 'package.json': JEST('web'), 'a.test.js': '', 'tools/test_x.py': PY_TEST };

/** Files of a Node project, most of which look like tests in some way. */
const NODE_FILES = [
  'src/a.test.js', 'src/a.spec.ts', 'src/a.test.jsx', 'src/a.test.tsx', 'src/a.test.mjs', 'src/a.spec.cjs', 'src/a.test.mts', 'src/a.test.cts', 'test.js', 'spec.ts', '.test.js', 'src/a.b.test.js',
  'src/__tests__/a.js', 'src/__tests__/a.test.ts', '__tests__/deep/b.ts', 'src/__tests__/types.d.ts', 'src/a.js', 'src/latest.js', 'src/a-test.js', 'src/a_test.js', 'src/a.tests.js', 'src/a.Test.js', 'src/a.test.json', 'src/a.test.d.ts',
  'src/a.test.js.snap', 'src/__tests__/data.json', 'src/__Tests__/c.js', 'src/tests/c.js', 'node_modules/lib/a.test.js', 'src/node_modules/lib/b.test.js', 'coverage/a.test.js', 'src/bin/a.test.js',
];
const nodeFiles = (pkg: string): Files => ({ 'package.json': pkg, ...Object.fromEntries(NODE_FILES.map(f => [f, ''])) });

export const SCENARIOS: readonly Scenario[] = [
  {
    name: 'one project of each kind',
    files: {
      'web/package.json': JEST('my-web'), 'web/src/a.test.js': '', 'web/src/a.js': '',
      'vite/package.json': VITEST('my-vite'), 'vite/a.spec.ts': '',
      'cli/package.json': MOCHA('my-cli'), 'cli/test/a.test.js': '',
      'py/pyproject.toml': '', 'py/tests/test_a.py': PY_TEST,
      'net/Vs.Tests/Vs.Tests.csproj': VSTEST_CSPROJ, 'net/Vs.Tests/CalcTests.cs': TEST_CS,
      'net/Mtp.Tests/Mtp.Tests.csproj': MTP_CSPROJ, 'net/Mtp.Tests/CalcTests.cs': TEST_CS.replace('Fact', 'TestMethod'),
      'net/Calc/Calc.csproj': LIBRARY_CSPROJ, 'net/Calc/Calc.cs': '',
      'net/All.sln': sln('Vs.Tests\\Vs.Tests.csproj', 'Mtp.Tests\\Mtp.Tests.csproj', 'Calc\\Calc.csproj'),
    },
  },
  { name: 'nothing to test', files: { 'README.md': '', 'src/a.test.js': '', 'pyproject.toml': '', 'Calc.sln': sln('Calc.csproj'), 'Calc.csproj': LIBRARY_CSPROJ } },
  { name: 'directories that are always left out', files: EXCLUDED },
  { name: 'a directory that the settings leave out', files: EXCLUDED, folders: root(excluding('**/vendor/**')) },
  {
    name: 'one directory that several tools could take',
    files: {
      'both/package.json': JEST('both'), 'both/vitest.config.ts': 'export default {}',
      'vite/package.json': MOCHA('vite'), 'vite/vitest.config.mjs': 'export default {}',
      'plain/package.json': MOCHA('plain'),
      'custom/package.json': JEST('custom'),
      'mixed/package.json': JEST('mixed'), 'mixed/setup.py': '', 'mixed/test_m.py': PY_TEST, 'mixed/M.csproj': VSTEST_CSPROJ, 'mixed/MTests.cs': TEST_CS, 'mixed/m.test.js': '',
    },
    folders: root({ commands: { custom: 'make cov' } }),
  },
  ...nesting('Node projects in a Node project', {
    'package.json': JSON.stringify({ name: 'mono', private: true, workspaces: ['packages/*'], scripts: { test: 'yarn workspaces run test' } }),
    'yarn.lock': '',
    'packages/a/package.json': JEST('a'), 'packages/a/src/a.test.js': '',
    'packages/b/package.json': JEST('b'), 'packages/b/__tests__/b.js': '',
  }),
  ...nesting('a Jest project in a Jest project', {
    'package.json': JEST('outer'), 'outer.test.js': '', 'packages/a/package.json': JEST('a'), 'packages/a/a.test.js': '', 'packages/a/deep/b/package.json': JEST('b'), 'packages/a/deep/b/b.test.js': '',
  }),
  ...nesting('a Python project in a Node project', { 'package.json': JEST('web'), 'src/a.test.ts': '', 'scripts/py/pyproject.toml': '', 'scripts/py/test_tool.py': PY_TEST }),
  ...nesting('a Python project in a Python project', { 'pyproject.toml': '', 'test_root.py': PY_TEST, 'sub/setup.cfg': '', 'sub/test_sub.py': PY_TEST }),
  ...nesting('a .NET project in a .NET project', {
    'Outer/Outer.csproj': VSTEST_CSPROJ, 'Outer/OuterTests.cs': TEST_CS, 'Outer/Inner/Inner.csproj': VSTEST_CSPROJ, 'Outer/Inner/InnerTests.cs': TEST_CS,
  }),
  {
    name: 'two .NET projects in one directory',
    files: { 'T/A.csproj': VSTEST_CSPROJ, 'T/B.csproj': MTP_CSPROJ, 'T/Tests.cs': TEST_CS, 'T/T.sln': sln('B.csproj', 'A.csproj', 'B.csproj') },
  },
  {
    name: 'Python: the nearest directory with a marker above the test files',
    files: { 'svc/pytest.ini': '[pytest]\n', 'svc/tests/unit/test_a.py': PY_TEST, 'svc/tests/b_test.py': PY_TEST, 'svc/tests/helpers.py': '', 'lib/setup.py': '', 'lib/lib.py': '' },
  },
  { name: 'Python without a marker: the workspace folder', files: { 'tests/test_a.py': PY_TEST, 'pkg/x/test_b.py': PY_TEST, 'pkg/mod.py': '' } },
  {
    name: 'Python: the first marker there is, in the engine\'s order, is the defining file',
    files: {
      'a/tox.ini': '', 'a/setup.cfg': '', 'a/test_a.py': PY_TEST, 'b/pytest.ini': '', 'b/tox.ini': '', 'b/test_b.py': PY_TEST, 'c/setup.py': '', 'c/setup.cfg': '', 'c/pyproject.toml': '', 'c/test_c.py': PY_TEST,
    },
  },
  {
    name: 'Python: which files are test files',
    files: Object.fromEntries([
      'setup.py', 'test_a.py', 'a_test.py', 'tests/test_b.py', 'tests/conftest.py', 'tests/testc.py', 'tests/c_tests.py', 'tests/test_c.pyi', 'tests/test_c.txt', 'tests/Test_d.py', 'tests/test_.py', '_test.py', 'tests/_e_test.py',
      '.venv/lib/test_x.py', 'venv/test_x.py', '.tox/test_x.py', '.nox/test_x.py', '.conda/lib/test_x.py', 'lib/site-packages/x/test_x.py', '.hidden/test_h.py', 'build/test_y.py',
    ].map(f => [f, ''])),
    ask: [],
  },
  { name: 'Jest: which files are test files', files: nodeFiles(JEST('jest')), ask: [] },
  { name: 'Vitest: which files are test files', files: nodeFiles(VITEST('vitest')), ask: [] },
  {
    name: 'the order is that of the code units of the paths',
    files: {
      ...Object.fromEntries(['b', 'A', '_c', 'a1', 'a b', 'a-b', 'Z', '\u00e9', 'e'].map(d => [`${d}/package.json`, JEST()])),
      ...Object.fromEntries(['Z', 'a', '_b', '\u00e9', 'e', 'B', 'a/b', 'a1/b', 'a b/b', 'aZ/b'].map(f => [`b/src/${f}.test.js`, ''])),
    },
    ask: ['./', 'b/src/a/'],
  },
  {
    name: 'a custom command replaces every project in its directory',
    files: {
      'legacy/package.json': JEST('legacy-web'), 'legacy/web/package.json': JEST('legacy-inner'), 'legacy/web/a.test.js': '',
      'legacy/py/pyproject.toml': '', 'legacy/py/test_a.py': PY_TEST, 'legacy/net/T.csproj': VSTEST_CSPROJ, 'legacy/net/Tests.cs': TEST_CS, 'legacy/net/T.sln': sln('T.csproj'),
      'legacy-2/package.json': JEST('not in legacy'), 'other/package.json': JEST('other'),
    },
    folders: root({ commands: { legacy: 'make coverage' } }),
  },
  {
    name: 'custom commands that count, and those that do not',
    files: {
      'ws/a/package.json': JEST('a'), 'ws/b/x.txt': '', 'ws/c/x.txt': '', 'ws/blank/package.json': JEST('blank'), 'ws/deep/er/x.txt': '', 'ws/deep/two/x.txt': '', 'outside/package.json': JEST('outside'),
    },
    folders: [{ path: 'ws', settings: { commands: { 'a/': 'one', './b': 'two "${coverageDir}"', 'c/../deep/er': 'three', missing: 'four', blank: '  ', '../outside': 'five', 'deep\\two': 'six' } } }],
  },
  {
    name: 'custom commands of two workspace folders',
    files: { 'one/tools/x.txt': '', 'one/app/package.json': JEST('one-app'), 'two/tools/y.txt': '', 'two/app/package.json': JEST('two-app') },
    folders: [{ path: 'one', settings: { commands: { tools: 'one-cmd' } } }, { path: 'two', settings: { commands: { app: 'two-cmd' } } }],
  },
  ...nesting('custom commands come after the nesting rule', { 'package.json': JEST('root'), 'root.test.js': '', 'packages/a/package.json': JEST('a'), 'packages/a/a.test.js': '' }, { commands: { 'packages/a': 'make a' } }),
  { name: 'a custom command in a custom command\'s directory', files: { 'packages/a/package.json': JEST('a'), 'packages/a/a.test.js': '' }, folders: root({ commands: { '.': 'make all', 'packages/a': 'make a' } }) },
  { name: 'Python tests in a custom command\'s directory make no project outside it', files: PYTHON_UNDER_CUSTOM, folders: root({ commands: { tools: 'make t' } }) },
  { name: 'Python tests in and out of a custom command\'s directory', files: { ...PYTHON_UNDER_CUSTOM, 'tests/test_y.py': PY_TEST }, folders: root({ commands: { tools: 'make t' } }) },
  {
    name: 'a directory that holds a custom command\'s directory',
    files: {
      'package.json': JEST('web'), 'scripts/foo.test.js': '', 'scripts/c/c.test.js': '', 'pyproject.toml': '', 'scripts/test_s.py': PY_TEST, 'scripts/c/test_c.py': PY_TEST, 'src/x/a.test.js': '', 'src/x/b.test.js': '',
    },
    folders: root({ commands: { 'scripts/c': 'make c' } }),
  },
  {
    name: 'a custom command on the root',
    files: { 'package.json': JSON.stringify({ name: 'mono', scripts: { test: 'yarn workspaces run test' } }), 'packages/a/package.json': JEST('a'), 'packages/b/package.json': JEST('b') },
    folders: root({ commands: { '.': 'yarn cov' } }),
  },
  {
    name: 'a custom command on a directory with two projects',
    files: {
      'package.json': JSON.stringify({ name: 'root' }), 'packages/a/package.json': JEST('a'), 'packages/b/setup.py': '', 'packages/b/test_b.py': PY_TEST, 'other/package.json': VITEST('other'),
    },
    folders: root({ commands: { packages: 'make cov' } }),
  },
  { name: 'a custom command on a directory that is no project', files: { 'package.json': JEST('web'), 'src/a.test.js': '', 'legacy/l.test.js': '' }, folders: root({ commands: { legacy: 'make legacy' } }) },
  {
    name: 'names with blanks and beyond ASCII',
    files: {
      'cliente web/package.json': JEST('caf\u00e9'), 'cliente web/src/a\u00e7\u00e3o.test.ts': '',
      'servi\u00e7o py/pyproject.toml': '', 'servi\u00e7o py/testes/test_a\u00e7\u00e3o.py': PY_TEST,
      'Testes \u00dcnit/Testes \u00dcnit.csproj': VSTEST_CSPROJ, 'Testes \u00dcnit/C\u00e1lculo Tests.cs': TEST_CS, 'Solu\u00e7\u00e3o.sln': sln('Testes \u00dcnit\\Testes \u00dcnit.csproj'),
    },
    folders: root({ commands: { 'ferramentas \u00e7': 'run "${coverageDir}"' } }),
  },
  {
    name: 'solutions with and without test projects, and one that is far from its projects',
    files: {
      'net/All.sln': sln('Tests\\Tests.csproj', 'Lib\\Lib.csproj', 'Gone\\Gone.csproj'), 'net/Libs.sln': sln('Lib\\Lib.csproj'), 'build/Far.slnx': '<Solution><Project Path="../net/Tests/Tests.csproj" /></Solution>',
      'net/Tests/Tests.csproj': VSTEST_CSPROJ, 'net/Tests/CalcTests.cs': TEST_CS, 'net/Lib/Lib.csproj': LIBRARY_CSPROJ, 'net/Lib/Calc.cs': '', 'net/Tests/Empty.sln': '',
    },
  },
  { name: 'C# files without test attributes, and build output', files: { 'T/T.csproj': VSTEST_CSPROJ, 'T/CalcTests.cs': TEST_CS, 'T/Helpers/Helper.cs': HELPER_CS, 'T/obj/Generated.cs': TEST_CS, 'T/bin/Debug/Old.cs': TEST_CS } },
  { name: 'Microsoft.Testing.Platform with an unknown framework runs only as a whole', files: { 'M/M.csproj': MTP_UNKNOWN_CSPROJ, 'M/MTests.cs': 'public class MTests { [Test] public void A() { } }' } },
  {
    name: 'files and directories of several projects',
    files: {
      'pair/a/package.json': JEST('a'), 'pair/a/src/x/one.test.js': '', 'pair/a/src/x/two.test.js': '', 'pair/a/src/plain.js': '',
      'pair/b/package.json': VITEST('b'), 'pair/b/b.spec.ts': '',
      'gen/package.json': MOCHA('gen'), 'gen/test/g.test.js': '',
      'net/S.slnx': '<Solution><Project Path="T1/T1.csproj" /><Project Path="T2/T2.csproj" /><Project Path="L/L.csproj" /></Solution>',
      'net/T1/T1.csproj': VSTEST_CSPROJ, 'net/T2/T2.csproj': VSTEST_CSPROJ, 'net/L/L.csproj': LIBRARY_CSPROJ,
      'both/package.json': JEST('both'), 'both/both.test.js': '', 'both/inner/pyproject.toml': '', 'both/inner/test_i.py': PY_TEST,
    },
    ask: [
      './', 'pair/', 'pair/a/', 'pair/a/package.json', 'pair/a/src/', 'pair/a/src/x/', 'pair/a/src/x/one.test.js', 'pair/a/src/plain.js', 'pair/b/b.spec.ts', 'gen/', 'gen/test/', 'gen/test/g.test.js', 'net/', 'net/S.slnx', 'net/L/', 'net/L/L.csproj',
      'both/', 'both/inner/', '../', 'nowhere/', 'pair/a', 'pair/b/b.spec.ts/', 'PAIR/', 'Pair/A/Package.json', 'net/s.SLNX', 'pair/a/src/x/ONE.test.js', 'pair/a/src/../src/x/', './pair/./a/package.json',
    ],
  },
  { name: 'the tests of the enclosing project next to a nested project', files: { 'package.json': JEST('web'), 'scripts/foo.test.js': '', 'scripts/bar.js': '', 'scripts/py/pyproject.toml': '', 'scripts/py/test_tool.py': PY_TEST } },
  {
    name: 'a workspace folder in a workspace folder, with settings of its own',
    files: {
      'package.json': JSON.stringify({ name: 'outer' }), 'web/package.json': JEST('web'),
      'inner/app/package.json': JEST('app'), 'inner/app/gen/x.test.js': '', 'inner/app/a.test.js': '', 'inner/tests/test_a.py': PY_TEST,
    },
    folders: [{ path: '.' }, { path: 'inner', settings: excluding('**/gen/**') }],
    refresh: [{ write: { 'inner/app/gen/y.test.js': '' }, path: 'inner/app/gen/y.test.js' }, { write: { 'inner/app/b.test.js': '' }, path: 'inner/app/b.test.js' }],
  },
  {
    name: 'a custom command of a workspace folder on another workspace folder in it',
    files: { 'inner/app/package.json': JEST('app'), 'web/package.json': JEST('web') },
    folders: [{ path: '.', settings: { commands: { inner: 'make inner' } } }, { path: 'inner' }],
  },
  {
    name: 'exclusions are relative to the workspace folder',
    files: { 'web/package.json': JEST('web'), 'web/a.test.js': '', 'web/build/gen.test.js': '' },
    folders: root(excluding('web/build/**', 'web/more/build/**')),
    refresh: [
      { write: { 'web/build/gen2.test.js': '' }, path: 'web/build/gen2.test.js' },
      { write: { 'web/more/m.test.js': '', 'web/more/build/x.test.js': '' }, path: 'web/more' },
      { write: { 'web/other/web/more/build/kept.test.js': '' }, path: 'web/other' },
    ],
  },
  {
    name: 'refresh: test files, helpers, directories and markers',
    files: { 'web/package.json': JEST('web'), 'web/a.test.js': '', 'T/T.csproj': VSTEST_CSPROJ, 'T/CalcTests.cs': TEST_CS, 'T/Helper.cs': HELPER_CS, 'py/setup.py': '', 'py/test_a.py': PY_TEST },
    ask: [],
    refresh: [
      { write: { 'web/b.test.js': '' }, path: 'web/b.test.js' },
      { path: 'web/b.test.js' },
      { write: { 'T/Helper.cs': TEST_CS }, path: 'T/Helper.cs' },
      { remove: ['T/CalcTests.cs'], path: 'T/CalcTests.cs' },
      { write: { 'T/obj/Gen.cs': TEST_CS }, path: 'T/obj/Gen.cs' },
      { write: { 'web/more/c.test.js': '', 'web/more/d.js': '' }, path: 'web/more' },
      { write: { 'web/util.js': '' }, path: 'web/util.js' },
      { remove: ['web/more'], path: 'web/more' },
      { write: { 'web/package.json': JEST('web') }, path: 'web/package.json' },
      { write: { 'web/test_new.py': PY_TEST }, path: 'web/test_new.py' },
      { remove: ['web/test_new.py'], path: 'web/test_new.py' },
      { write: { 'py/tests/test_b.py': PY_TEST }, path: 'py/tests/test_b.py' },
      { remove: ['py/test_a.py'], path: 'py/test_a.py' },
      { remove: ['py/tests/test_b.py'], path: 'py/tests/test_b.py' },
      { write: { 'a.test.js': '' }, path: 'a.test.js' },
      { remove: ['web'], path: 'web' },
      { path: '.' },
      { path: '../elsewhere/a.test.js' },
    ],
  },
  {
    name: 'refresh: directories with projects or solutions that come and go',
    files: { 'package.json': JEST('root'), 'root.test.js': '', 'net/T/T.csproj': VSTEST_CSPROJ, 'sols/All.sln': sln('..\\net\\T\\T.csproj') },
    ask: [],
    refresh: [
      { write: { 'packages/c/package.json': JEST('c'), 'packages/c/c.test.js': '' }, path: 'packages/c' },
      { write: { 'more/U/U.csproj': VSTEST_CSPROJ }, path: 'more' },
      { write: { 'docs/a.md': '' }, path: 'docs' },
      { write: { 'scripts/test_s.py': PY_TEST }, path: 'scripts' },
      { remove: ['sols'], path: 'sols' },
      { remove: ['net'], path: 'net' },
    ],
  },
  {
    name: 'refresh: files no project there can take',
    files: { 'web/package.json': JEST('web'), 'web/a.test.js': '', 'web/tools/gen.py': '', 'T/T.csproj': VSTEST_CSPROJ, 'T/wwwroot/site.js': '', 'cli/package.json': MOCHA('cli'), 'cli/a.test.js': '', 'legacy/x.txt': '' },
    folders: root({ commands: { legacy: 'make' } }),
    ask: [],
    refresh: [{ path: 'web/tools/gen.py' }, { path: 'T/wwwroot/site.js' }, { path: 'cli/a.test.js' }, { write: { 'legacy/a.test.js': '' }, path: 'legacy/a.test.js' }, { write: { 'legacy/package.json': JEST() }, path: 'legacy/package.json' }],
  },
  {
    name: 'refresh: the first test of a Python project inside another one',
    files: { 'pyproject.toml': '', 'tests/test_a.py': PY_TEST, 'api/pyproject.toml': '', 'api/app.py': '' },
    ask: [],
    refresh: [
      { write: { 'tests/unit/test_b.py': PY_TEST }, path: 'tests/unit/test_b.py' },
      { write: { 'api/tests/test_c.py': PY_TEST }, path: 'api/tests/test_c.py' },
      { path: 'api/tests' },
      { remove: ['api/tests'], path: 'api/tests' },
    ],
  },
  {
    name: 'refresh: the last test of a Python project that is not inside another one',
    files: { 'test_a.py': PY_TEST, 'test_b.py': PY_TEST, 'api/setup.cfg': '', 'api/tests/test_c.py': PY_TEST },
    folders: root({ nestedProjects: 'outer' }),
    ask: [],
    refresh: [{ path: 'api/tests/test_c.py' }, { path: 'api/tests' }, { remove: ['test_a.py'], path: 'test_a.py' }, { remove: ['test_b.py'], path: 'test_b.py' }],
  },
  {
    name: 'refresh: the directory of a command that was not there',
    files: { 'web/package.json': JEST('web'), 'web/a.test.js': '' },
    folders: root({ commands: { 'tools/legacy': 'make' } }),
    ask: [],
    refresh: [
      { write: { 'tools/readme.md': '' }, path: 'tools' },
      { write: { 'tools/legacy/readme.md': '' }, path: 'tools/legacy/readme.md' },
      { path: 'tools/legacy' },
      { path: 'tools' },
    ],
  },
  {
    name: 'refresh: the first Python test of a workspace folder in another one',
    files: { 'test_a.py': PY_TEST, 'inner/readme.md': '' },
    folders: [{ path: '.' }, { path: 'inner' }, { path: 'sub/deep' }],
    ask: [],
    refresh: [
      { write: { 'inner/test_b.py': PY_TEST }, path: 'inner/test_b.py' },
      { write: { 'inner/more/test_c.py': PY_TEST }, path: 'inner/more' },
      { write: { 'sub/deep/test_d.py': PY_TEST }, path: 'sub' },
    ],
  },
  {
    name: 'refresh: a path that is spelled in another way',
    files: { 'web/package.json': JEST('web'), 'web/a.test.js': '' },
    ask: [],
    refresh: [
      { path: 'web/./a.test.js' }, { write: { 'web/b.test.js': '' }, path: 'web/./b.test.js' },
      { remove: ['web/a.test.js'], path: 'web/src/../a.test.js' }, { remove: ['web/b.test.js'], path: 'WEB/B.test.js' },
    ],
  },
];

/** File names, and whether `refreshFile` asks for a new discovery because of the name alone. */
export const MARKER_NAMES: readonly string[] = [
  'package.json', 'T.csproj', 'x.sln', 'x.slnx', 'pyproject.toml', 'setup.py', 'setup.cfg', 'pytest.ini', 'tox.ini', 'global.json', 'Directory.Build.props', 'directory.packages.props', 'DIRECTORY.BUILD.TARGETS',
  'jest.config.js', 'jest.config.ts', 'vitest.config.mts', 'vite.config.js', 'jest.config.json', '.mocharc.json', '.mocharc.yml',
  'package-lock.json', 'package.json.bak', 'T.csproj.user', 'T.fsproj', 'my-package.json', 'jest.config', 'jest.config.base.js', 'webpack.config.js', '.mocharc', '.nycrc.json', 'yarn.lock', 'a.props', 'nuget.config', 'requirements.txt', 'conftest.py', 'util.js', 'Calc.cs',
];

/** The files of a directory `app`, whose package.json some Node adapter takes or none does. */
export interface ToolCase { name: string; files: Files }

const tool = (name: string, pkg: string | object, others: Files = {}): ToolCase =>
  ({ name, files: { 'package.json': typeof pkg === 'string' ? pkg : JSON.stringify(pkg), ...others } });
const vite = (name: string, text: string): ToolCase => tool(`vite.config.ts: ${name}`, {}, { 'vite.config.ts': text });

export const TOOLS: readonly ToolCase[] = [
  tool('a jest key', { name: 'the-name', jest: {} }),
  tool('a jest key and another test script', { jest: {}, scripts: { test: 'node t.js' } }),
  tool('a jest key and a Vitest configuration', { jest: {} }, { 'vitest.config.ts': '' }),
  ...['js', 'ts', 'mjs', 'cjs', 'mts', 'cts', 'json', 'yml'].map(ext => tool(`jest.config.${ext}`, {}, { [`jest.config.${ext}`]: '' })),
  ...['ts', 'mts', 'cts', 'js', 'mjs', 'cjs', 'json'].map(ext => tool(`vitest.config.${ext}`, {}, { [`vitest.config.${ext}`]: '' })),
  ...['ts', 'mts', 'cts', 'js', 'mjs', 'cjs', 'json'].map(ext => tool(`vite.config.${ext} with a test block`, {}, { [`vite.config.${ext}`]: 'export default { test: {} };' })),
  ...['js', 'cjs', 'mjs', 'json', 'jsonc', 'yaml', 'yml', 'toml'].map(ext => tool(`.mocharc.${ext}`, {}, { [`.mocharc.${ext}`]: '' })),
  tool('a Vitest configuration and another test script', { scripts: { test: 'eslint . && mocha' } }, { 'vitest.config.ts': '' }),
  tool('jest among the dependencies only', { dependencies: { jest: '1' }, devDependencies: { jest: '1' }, scripts: { test: 'node t.js' } }),
  tool('vitest among the dependencies only', { devDependencies: { vitest: '1' } }),
  tool('the script npm init writes', { scripts: { test: 'echo "Error: no test specified" && exit 1' } }),
  tool('the script npm init writes, with blanks around it', { scripts: { test: '  echo "Error: no test specified" && exit 1 ' } }),
  tool('the script npm init writes and a Mocha configuration', { scripts: { test: 'echo "Error: no test specified" && exit 1' } }, { '.mocharc.json': '{}' }),
  tool('an empty test script', { scripts: { test: '' } }),
  tool('a blank test script', { scripts: { test: ' \t' } }),
  tool('no test script', { scripts: { build: 'tsc', Test: 'jest' } }),
  tool('no scripts', { name: 'x' }),
  tool('a scoped name', { name: '@scope/pkg', jest: {} }),
  tool('an empty name', { name: '', jest: {} }),
  tool('a name that is a number', { name: 1, jest: {} }),
  tool('a test script that is a number', { scripts: { test: 1 } }),
  tool('a test script that is a list', { scripts: { test: ['jest'] } }),
  tool('scripts that are null', { scripts: null }),
  tool('scripts that are a text', { scripts: 'jest' }),
  tool('a redirection to a script that is no text', { scripts: { test: 'npm run unit', unit: 1 } }),
  tool('a program with the name of a script that is no text', { scripts: { test: 'yarn jest', jest: ['x'] } }),
  tool('scripts twice: the last one counts', '{"scripts":{"test":"mocha"},"scripts":{"test":"jest"}}'),
  tool('not JSON', '{ not json'),
  tool('an empty file', ''),
  tool('a list', '[]'),
  tool('null', 'null'),
  tool('a text', '"jest"'),
  tool('a comma too many', '{"jest":{},}'),
  tool('comments', '{"jest":{} /* c */}'),
  tool('single quotes', "{'jest':{}}"),
  tool('text after the end', '{"jest":{}} x'),
  { name: 'configurations without a package.json', files: { 'jest.config.js': '', 'vitest.config.ts': '', '.mocharc.json': '{}', 'a.test.js': '' } },
  vite('no test block', 'export default { plugins: [], build: { outDir: "dist" } };\n'),
  vite('a test block', 'import { defineConfig } from "vite";\nexport default defineConfig({\n  plugins: [],\n  test: { environment: "jsdom" },\n});\n'),
  vite('a test block after nested objects', 'export default { build: { a: { b: [1, { c: 2 }] } }, plugins: [foo({ x: 1 })], test: {} };'),
  vite('a test block in what a function returns', 'export default defineConfig(() => ({ plugins: [react()], test: { globals: true } }));'),
  vite('a key in quotes', "export default {\n  'test': {},\n};"),
  vite('a key in double quotes, blanks before the colon', 'export default { "test" \n : {} };'),
  vite('an escape before the key', "export default { a: 'it\\'s', test: {} };"),
  vite('test in the value of a key', 'export default { build: { rollupOptions: { input: { main: "a.html", test: "t.html" } } } };'),
  vite('test in a plugin\'s options', 'export default { plugins: [foo({ test: true })] };'),
  vite('test in a list', 'export default [{ test: {} }];'),
  vite('test in a line comment', 'export default {\n  // test: { environment: "jsdom" },\n  plugins: [],\n};'),
  vite('test in a comment', 'export default {\n  /* test: {} */ plugins: [],\n};'),
  vite('a comment that is not closed', 'export default { /* test: {} };'),
  vite('test in a text', 'export default { define: { "process.env.X": JSON.stringify("test: 1") } };'),
  vite('test in a text at the top', 'export default { a: "{ test: 1 }", b: `test: ${1}`, c: \'"\' };'),
  vite('a condition named test', 'export default { mode: test ? "a" : "b" };'),
  vite('the test shorthand', 'export default { test };'),
  vite('a longer name', 'export default { tests: {}, mytest: {}, $test: {} };'),
  vite('a typed constant outside the object', 'const test: Options = {};\nexport default {};'),
  vite('a parameter named test', 'export default defineConfig((test: ConfigEnv) => ({ plugins: [] }));'),
  vite('C++ colons', 'export default { test::x };'),
];
