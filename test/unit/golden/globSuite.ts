import type { Engines } from './engine';

const PATHS = [
  'coverage/lcov.info', 'a/b/coverage/lcov.info', '/w/a/coverage/lcov.info', 'a/mycoverage/lcov.info', 'coverage/lcov.info.bak', 'coverage/lcovXinfo',
  'api/TestResults/3f2a/coverage.cobertura.xml', 'TestResults/coverage.cobertura.xml', 'api/testresults/x/coverage.cobertura.xml', 'TestResults/a/b/c/x.cobertura.xml',
  'node_modules/pkg/coverage/lcov.info', 'web/node_modules/x', 'web/node_modules', 'node_modules', 'web/node_modules2/x', 'web/node_modules/', 'my_node_modules/x',
  'any/thing', 'thing', '', 'src/a.ts', 'src/sub/a.ts', 'src/.ts', 'src/a.tsx', 'SRC/a.ts', 'src/a.ts/b', 'ab.js', 'a/.js', 'abc.js', 'a.js',
  'x/coverage.xml', 'x/coverage.lcov', 'x/coverage.json', 'coverage.xml', 'x/coverage/coverage-final.json', 'coverage/cobertura-coverage.xml',
  'obj/Debug/x', 'bin/x', 'obj/x', 'obj/a/b/x', 'api/obj/x', 'api/bin/Debug/net8.0/x.dll', 'cabin/x', 'a.b+(c)', 'a.b', 'axb', 'a.bb+(c)', '{a', '{a,b', 'a,b',
  '.coverage', 'py/.coverage', 'py/.coverage.host.1', 'py/x.coverage', 'a/b', 'x/a/b', 'a/x/b', 'a/x/y/b', 'ab', 'axxb', 'a\\b', 'x\\a\\b',
  'test/x.ts', 'tests/x/y.ts', 'testing/x.ts', 'test', 'src/calc.test.ts', 'src/calc-test.js', 'src/calctest.js', 'calc.test.tsx', 'tests/test_a.py', 'test_.py', 'tests/a_test.py', 'atest.py',
  'web/build/index.js', 'web/builds/index.js', 'x/web/build/index.js', 'build/lib/x.py', 'py/build/lib/pkg/x.py', 'build/libs/x.py',
  '.yarn/releases/yarn.cjs', '.pnp.cjs', '.pnp.loader.mjs', 'x/.pnp.cjs', 'venv/x.py', '.venv/lib/x.py', 'a/site-packages/x.py', 'a/__pycache__/x.pyc',
  'src/[slug]/a.ts', 'src/s/a.ts', 'a^b$c|d', 'a^b', 'caf\u00e9/x.ts', 'a b/c d.ts', 'a/b/c.csproj', 'A.CSPROJ', 'x?y', 'x*y',
  'node_modules/a\nb', 'src/a\r\u2028b/c.ts',
];

const GLOBS = [
  '**/coverage/lcov.info', '**/TestResults/**/*.cobertura.xml', '**/node_modules/**', '**', '**/*', '*', '*/*', '', 'src/*.ts', 'src/**/*.ts', 'src/**', 'a?.js', '?',
  '**/coverage.{xml,lcov}', '{bin,obj/*}/x', '{bin,obj}/**', 'a.b+(c)', 'a.b', '{a', '{a,b', '**/bin/**', '**/obj/**', '**/*.cs', '**/*.csproj',
  '**/*.{js,jsx,ts,tsx,mjs,cjs,mts,cts}', '**/test_*.py', '**/*_test.py', 'web/build/**', '**/a\\b', 'a/**/b', 'a**b', 'a/**b', '**b', 'test{,s}/**', '{,x/}a/b',
  '**/*{.,-}test.{js,ts}', '.yarn/**', '.pnp.*', '**/.coverage', '**/.coverage.*', 'src/[slug]/*', 'a^b$c|d', 'caf\u00e9/*', '**/x?y', '***/lcov.info', '**/**/lcov.info', '/w/**', '{a,{b,c}}/{b,x}',
];

const ANY: ReadonlyArray<{ path: string; globs: readonly string[] }> = [
  { path: 'api\\bin\\Debug\\coverage.cobertura.xml', globs: ['**/bin/**', '**/obj/**'] },
  { path: 'api/obj/x', globs: ['**/bin/**', '**/obj/**'] },
  { path: 'api/TestResults/g/coverage.cobertura.xml', globs: ['**/bin/**', '**/obj/**'] },
  { path: 'api/bin/x', globs: [] },
  { path: 'C:\\w\\api\\TestResults\\g\\coverage.cobertura.xml', globs: ['**\\TestResults\\**\\*.cobertura.xml'] },
];

const BRACES = [
  '**/*.csproj', '**/*.{js,ts}', '{a,b/*.{x,y}}/c', '{a,b}{1,2}', 'unclosed{a,b', '{a}', '{}', 'x{,y}', '{a,b},c', 'a}b', '{{a,b},c}', '{a,b{1,2}{x,y},c}', 'p{a,b}q{', '{a{b,c}', '',
];

const ONE: ReadonlyArray<readonly string[]> = [
  ['**/*.csproj'], ['**/*.csproj', '**/*.{js,ts}', '**/*.csproj'], [], ['{a,b}'], ['{a,b}', '{b,a}'], ['a', '{a}'], ['**/x{', 'y'],
];

/** What a setting holds: each glob is a text so many times over. */
const SETTINGS: ReadonlyArray<{ name: string; globs: ReadonlyArray<readonly [text: string, times: number]> }> = [
  { name: 'nothing', globs: [] },
  { name: 'all there is room for', globs: [['a', 9_990], ['b', 10], ['', 1]] },
  { name: 'one character more', globs: [['a', 9_990], ['b', 11]] },
  { name: 'a glob there would be no room for alone', globs: [['**/{a,b}/', 1_112], ['**/bin/**', 1]] },
  { name: 'shorter ones after those there is no room for', globs: [['a', 9_000], ['**/b/', 400], ['c', 900], ['**/b/', 400], ['d', 101], ['e', 100], ['f', 1]] },
  { name: 'the same one again', globs: [['a', 6_000], ['a', 6_000], ['b', 4_000]] },
  { name: 'one with line breaks', globs: [['"a"\r\n', 2_001], ['b', 1]] },
];

export function globSuite({ posix: engine }: Engines): object {
  const { matchesAny, expandBraces, oneGlob, unusedGlobs, usedGlobs } = engine.glob;
  const { watchGlobs, exclude } = engine.settings.DEFAULT_SETTINGS;
  return {
    about: 'matches: for each glob, the paths of `paths` it matches; it matches none of the others.',
    paths: PATHS,
    matches: [...new Set([...GLOBS, ...watchGlobs, ...exclude])].map(glob => ({ name: glob, expected: PATHS.filter(p => matchesAny(p, [glob])) })),
    matchesAny: ANY.map(({ path, globs }) => ({ name: `${path} in [${globs.join(', ')}]`, path, globs, expected: matchesAny(path, globs) })),
    expandBraces: BRACES.map(glob => ({ name: glob, expected: expandBraces(glob) })),
    oneGlob: ONE.map(globs => ({ name: globs.join(' '), globs, expected: oneGlob(globs) ?? null })),
    settings: SETTINGS.map(({ name, globs }) => {
      const texts = globs.map(([text, times]) => text.repeat(times));
      return { name, globs, used: usedGlobs(texts).map(g => texts.indexOf(g)), told: unusedGlobs(texts, 'coverageTools.exclude') ?? null };
    }),
  };
}
