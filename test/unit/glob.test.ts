import { expect, test } from 'vitest';
import { processorSeconds } from './adapters/processorTime';
import { compileGlob, compileGlobs, expandBraces, globCacheSize, GlobSet, matchesAny, oneGlob, unusedGlobs, usedGlobs } from '../../src/glob';

const m = (glob: string, path: string): boolean => compileGlob(glob).test(path);

test('** matches any number of directories, including none', () => {
  expect(m('**/coverage/lcov.info', 'coverage/lcov.info')).toBe(true);
  expect(m('**/coverage/lcov.info', 'a/b/coverage/lcov.info')).toBe(true);
  expect(m('**/coverage/lcov.info', '/w/a/coverage/lcov.info')).toBe(true);
  expect(m('**/coverage/lcov.info', 'a/mycoverage/lcov.info')).toBe(false);
  expect(m('**/TestResults/**/*.cobertura.xml', 'api/TestResults/3f2a/coverage.cobertura.xml')).toBe(true);
  expect(m('**/TestResults/**/*.cobertura.xml', 'TestResults/coverage.cobertura.xml')).toBe(true);
});

test('a trailing /** matches everything below the directory', () => {
  expect(m('**/node_modules/**', 'node_modules/pkg/coverage/lcov.info')).toBe(true);
  expect(m('**/node_modules/**', 'web/node_modules/x')).toBe(true);
  expect(m('**/node_modules/**', 'web/node_modules')).toBe(true);
  expect(m('**/node_modules/**', 'web/node_modules2/x')).toBe(false);
  expect(m('**', 'any/thing')).toBe(true);
});

test('a line break is a character of a name like any other', () => {
  for (const c of ['\n', '\r', '\u2028', '\u2029']) {
    expect(m('**/node_modules/**', `node_modules/a${c}b/c`)).toBe(true);
    expect(m('**', `a${c}b/c`)).toBe(true);
    expect(m('*/?.ts', `a${c}b/${c}.ts`)).toBe(true);
    expect(m('*.ts', `a.ts${c}`)).toBe(false);
  }
});

test('* and ? stay within one path segment', () => {
  expect(m('src/*.ts', 'src/a.ts')).toBe(true);
  expect(m('src/*.ts', 'src/sub/a.ts')).toBe(false);
  expect(m('a?.js', 'ab.js')).toBe(true);
  expect(m('a?.js', 'a/.js')).toBe(false);
  expect(m('a?.js', 'abc.js')).toBe(false);
});

test('{a,b} matches either alternative, which may contain wildcards', () => {
  expect(m('**/coverage.{xml,lcov}', 'x/coverage.xml')).toBe(true);
  expect(m('**/coverage.{xml,lcov}', 'x/coverage.lcov')).toBe(true);
  expect(m('**/coverage.{xml,lcov}', 'x/coverage.json')).toBe(false);
  expect(m('{bin,obj/*}/x', 'obj/Debug/x')).toBe(true);
  expect(m('{bin,obj/*}/x', 'bin/x')).toBe(true);
});

test('regular expression characters are literal', () => {
  expect(m('a.b+(c)', 'a.b+(c)')).toBe(true);
  expect(m('a.b', 'axb')).toBe(false);
  expect(m('{a', '{a')).toBe(true);
});

test.each([
  // `**` at the end, and what is not a segment of its own.
  ['**/**', 'any/thing', true], ['/**', '', true], ['/**', '/any', true], ['/**', 'any', false], ['**/', 'a/b/', true], ['**/', 'a/b', false],
  ['a**b', 'axxb', true], ['a**b', 'a/b', false], ['***/a', 'x/y/a', true], ['a/**/**/b', 'a/b', true], ['a/**/**/b', 'a/x/y/z/b', true],
  // An alternative is read as a glob of its own.
  ['a{,b}c', 'ac', true], ['a{b}c', 'abc', true], ['a{}c', 'ac', true], ['{a,{b,c}d}e', 'cde', true], ['{a,{b,c}d}e', 'ade', false],
  ['{src/**,test/**}', 'src/a/b', true], ['{src/**,test/**}', 'test', true], ['{src/**,test/**}', 'srcs/a', false], ['{**/a,b}/c', 'x/y/a/c', true],
  ['{**/a,b}/c', 'x/b/c', false], ['x{**,y}', 'x/any/thing', true], ['a/{b,**}', 'a/x/y', true], ['a/{b,**}', 'a', false], ['{a,b}/**', 'b', true],
  ['{a,b}/**', 'b/c/d', true], ['{a,b}**', 'ab/c', false], ['{a/,b/}**', 'a/b/c', false], ['{{a,b}/**,c}d', 'a/x/yd', true],
  // Every other character is itself.
  ['[ab]^$|c', '[ab]^$|c', true], ['a}', 'a}', true], ['a,b}/**', 'a,b}/c', true], ['**,b', 'axx,b', true], ['**,b', 'a/x,b', false],
  ['{a,{b,c}', '{a,c', true], ['{a,{b,c}', 'a', false], ['{a,b}}', 'b}', true], ['caf\u00e9?', 'caf\u00e9\u00e8', true], ['caf\u00e9?', 'caf\u00e8\u00e9', false],
  ['*\u0000', 'a\u0000', true], ['*\u0000', 'a\u00e9', false], ['*\u007f\u0080', '\u0080\u007f\u0080', true], ['', '', true], ['', 'a', false],
])('the glob %j and the path %j: %s', (glob, path, expected) => {
  expect(m(glob, path)).toBe(expected);
});

// The globs come from settings that a repository brings with it.
test.each([
  ['a', '*a*a*a*a*a*a*a*a*a*b', false],
  ['a/', '**/'.repeat(20) + 'b', false],
  ['a/', '**/a/**/a/**/a/**/a/**/b', false],
  ['a/', '**/a/**/a/**/a/**/a/**/', true],
  ['ab/', '**/*b*/**/*b*/**/*b*/**/*b*/c', false],
  ['\u00e9', '{*,**}\u00e9{*,**}\u00e9{*,**}b', false],
  ['a', '{,a}'.repeat(100) + 'b', false],
])('a long path of %j costs next to nothing, whatever the glob: %s', async (part, glob, expected) => {
  const path = part.repeat(100_000);
  expect(await processorSeconds(() => expect(m(glob, path)).toBe(expected))).toBeLessThan(5);
}, 60_000);

test.each([
  ['{', '', '', 'a', false], ['}', '', '', 'a', false], ['{', 'a', '}', 'a', true], ['{b,', 'a', '}', 'a', true], ['{*b,', 'a', '}', 'b', true],
  ['{b,', 'a', ',c}', 'a', true], ['{b,', 'a', ',c}', 'bc', false], ['*', '', '', 'a/b', true], ['**/', 'a', '', 'a/b/a', true], ['**/', 'a', '', 'a/b/ab', false],
  ['*b', '', '', 'bbb', false], ['?', '', '', 'a', false], ['{b,a}', '', '', 'ab', false], ['b,', '', '', 'b,', false],
])('a glob with 50,000 times %j costs next to nothing', async (before, middle, after, path, expected) => {
  const glob = before.repeat(50_000) + middle + after.repeat(50_000);
  expect(await processorSeconds(() => expect(m(glob, path)).toBe(expected))).toBeLessThan(5);
  expect(await processorSeconds(() => oneGlob([glob]))).toBeLessThan(5);
}, 60_000);

/** Numbers below `max` that are the same in each run. */
function numbers(): (max: number) => number {
  let state = 1;
  return max => (state = (state * 48_271) % 2_147_483_647) % max;
}

test('hundreds of globs match what one of them does, and cost each path next to nothing', async () => {
  const number = numbers();
  const name = (): string => Array.from({ length: 4 + number(9) }, () => String.fromCharCode(97 + number(26))).join('');
  const names = Array.from({ length: 3_000 }, name);
  const some = (): string => names[number(names.length)];
  const globs = Array.from({ length: 400 }, (_, i) => [`**/${some()}/**`, `packages/${some()}/${name()}/**`, `**/*.${name()}.ts`][i % 3]);
  const paths = Array.from({ length: 3_000 }, (_, i) => {
    const folders = Array.from({ length: 2 + number(6) }, some).join('/');
    // One in ten is made of a glob.
    return i % 10 > 0 ? `packages/${folders}/${name()}-${i}.test.ts` : globs[number(globs.length)].replace('**/', `${folders}/`).replace('*', name()).replace('/**', `/${i}`);
  });
  const set = new GlobSet(globs);
  let matched: boolean[] = [];
  expect(await processorSeconds(() => (matched = paths.map(p => set.test(p))))).toBeLessThan(2);
  const alone = globs.map(compileGlob);
  expect(matched).toEqual(paths.map(p => alone.some(g => g.test(p))));
  expect(matched.filter(Boolean).length).toBeGreaterThanOrEqual(300);
}, 60_000);

test.each<[string, readonly string[]]>([
  ['{,,,}', [`*{${','.repeat(9_970)}}a${'?'.repeat(18)}`]],
  ['{,a}{,a}', [`*${'{,a}'.repeat(2_490)}a${'?'.repeat(18)}`]],
  ['*a???', Array.from({ length: 48 }, (_, i) => `*a${'?'.repeat(200)}${i}`)],
  ['*a*b*a*b', Array.from({ length: 48 }, (_, i) => `${'*a*b'.repeat(50)}${i}`)],
])('10,000 characters of globs made to hurt, as in %s, cost a path some milliseconds', async (_, globs) => {
  const number = numbers();
  const paths = Array.from({ length: 50 }, () => Array.from({ length: 200 }, () => 'ab'[number(2)]).join(''));
  const set = new GlobSet(globs);
  expect(await processorSeconds(() => paths.forEach(p => set.test(p)))).toBeLessThan(5);
}, 60_000);

test('hundreds of globs have room in a setting, and thousands of characters more than that have none', async () => {
  const common = Array.from({ length: 400 }, (_, i) => `packages/package-${i}/**`);
  expect(usedGlobs(common)).toEqual(common);
  expect(unusedGlobs(common, 'x')).toBeUndefined();

  const many = Array.from({ length: 50_000 }, (_, i) => `${i}`);
  expect(await processorSeconds(() => {
    expect(usedGlobs(many)).toEqual(many.slice(0, 2_777));
    expect(unusedGlobs(many, 'x')).toBe('Ignored "2777" and 47,222 more in x: the globs of a setting can have 10,000 characters in all.');
  })).toBeLessThan(5);
});

test('what is kept of a glob is limited, and it is right beyond the limit', () => {
  const glob = compileGlob(`*a${'?'.repeat(19)}`);
  // As many positions as there are ways to have an "a" in the last twenty characters.
  let state = 1;
  const next = (): string => ((state = (state * 48_271) % 2_147_483_647) % 2 === 0 ? 'a' : 'b');
  for (let i = 0; i < 2_000; i++) {
    const path = Array.from({ length: 50 }, next).join('');
    expect(glob.test(path)).toBe(path.at(-20) === 'a');
  }
  expect(glob.size).toBeGreaterThan(500);
  expect(glob.size).toBeLessThan(20_000);
});

test('matchesAny compares with forward slashes', () => {
  const excludes = ['**/bin/**', '**/obj/**'];
  expect(matchesAny('api\\bin\\Debug\\coverage.cobertura.xml', excludes)).toBe(true);
  expect(matchesAny('api/obj/x', excludes)).toBe(true);
  expect(matchesAny('api/TestResults/g/coverage.cobertura.xml', excludes)).toBe(false);
  expect(matchesAny('api/bin/x', [])).toBe(false);
});

test('expandBraces flattens nested brace groups into plain alternatives', () => {
  expect(expandBraces('**/*.csproj')).toEqual(['**/*.csproj']);
  expect(expandBraces('**/*.{js,ts}')).toEqual(['**/*.js', '**/*.ts']);
  expect(expandBraces('{a,b/*.{x,y}}/c')).toEqual(['a/c', 'b/*.x/c', 'b/*.y/c']);
  expect(expandBraces('{a,b}{1,2}')).toEqual(['a1', 'a2', 'b1', 'b2']);
  expect(expandBraces('unclosed{a,b')).toEqual(['unclosed{a,b']);
  expect(expandBraces('{a{b,c}')).toEqual(['{ab', '{ac']);
});

test('oneGlob joins globs into one brace group without nesting, for VS Code', () => {
  expect(oneGlob(['**/*.csproj'])).toBe('**/*.csproj');
  expect(oneGlob(['**/*.csproj', '**/*.{js,ts}', '**/*.csproj'])).toBe('{**/*.csproj,**/*.js,**/*.ts}');
  expect(oneGlob([])).toBeUndefined();
});

test('oneGlob leaves out what stands for more globs than anybody lists: they double with each group', async () => {
  const many = '{a,b}'.repeat(40);
  expect(await processorSeconds(() => {
    expect(expandBraces(many)).toBeUndefined();
    expect(oneGlob(['x/{c,d}', many, 'y'])).toBe('{x/c,x/d,y}');
    expect(oneGlob([many])).toBeUndefined();
  })).toBeLessThan(5);
  expect(m(many, 'ab'.repeat(20))).toBe(true);
  // Several globs share the room there is.
  expect(oneGlob(Array.from({ length: 10_000 }, (_, i) => `{${i},x${i}}`))!.split(',').length).toBeLessThanOrEqual(1_000);
}, 60_000);

test('a glob is compiled once: later calls get the same one', () => {
  expect(compileGlob('**/node_modules/**')).toBe(compileGlob('**/node_modules/**'));
  expect(compileGlob('**/a\\b')).toBe(compileGlob('**/a/b'));
  expect(compileGlobs(['**/a\\b', 'c'])).toBe(compileGlobs(['**/a/b', 'c']));
  expect(compileGlobs(['a', 'b']).test('a')).toBe(true);
  expect(compileGlobs(['a,b']).test('a')).toBe(false);
});

test('a set of globs matches what one of them does', () => {
  const globs = ['src/*.{ts,tsx}', 'web\\build\\**', 'a?.js', '**/obj/**', '\u00e9.cs', '\u00fc.ts'];
  const set = new GlobSet(globs);
  // Twice: the second time it is known where each character leads.
  for (let round = 0; round < 2; round++) {
    expect(['src/a.tsx', 'web/build/x', 'web/build', 'ab.js', 'x/obj/y', '\u00e9.cs', '\u00fc.ts'].map(p => set.test(p))).toEqual(Array(7).fill(true));
    expect(['src/a.js', 'web/builds', 'a/.js', 'x/objs', '\u00fc.cs', '\u00e8.cs', '\u00e9.ts', '\u00e8.ts', ''].map(p => set.test(p))).toEqual(Array(9).fill(false));
  }
  expect(['', 'a'].map(p => new GlobSet([]).test(p))).toEqual([false, false]);
});

test('matchesAny compiles a list of globs once, however many globs and paths there are', async () => {
  const before = globCacheSize();
  const globs = Array.from({ length: 1_000 }, (_, i) => `**/memo-probe-${i}/**`);
  expect(await processorSeconds(() => {
    for (let i = 0; i < 1_000; i++) expect(matchesAny(`memo-probe-${i * 2}/f.ts`, globs)).toBe(i < 500);
  })).toBeLessThan(5);
  expect(globCacheSize() - before).toBe(1);
}, 60_000);
