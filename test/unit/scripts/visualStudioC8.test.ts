import { spawnSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, test } from 'vitest';
import { c8Packages, copyC8, type Lock } from '../../../scripts/visualstudio-c8.mjs';

const ROOT = path.resolve(__dirname, '../../..');
const SCRIPT = path.join(ROOT, 'scripts/visualstudio-c8.mjs');
const LOCK = JSON.parse(readFileSync(path.join(ROOT, 'package-lock.json'), 'utf8')) as Lock;

const lock = (packages: Lock['packages']): Lock => ({ packages: { '': {}, ...packages } });

/** The files under a folder, relative to it and with "/", in order. */
function filesOf(folder: string): string[] {
  return readdirSync(folder, { recursive: true, withFileTypes: true })
    .filter((entry) => entry.isFile())
    .map((entry) => path.relative(folder, path.join(entry.parentPath, entry.name)).split(path.sep).join('/'))
    .sort();
}

let dir: string;

beforeEach(() => {
  dir = realpathSync(mkdtempSync(path.join(tmpdir(), 'visual studio c8 ')));
});

afterEach(() => rmSync(dir, { recursive: true, force: true }));

describe('what c8 needs, by the lock file', () => {
  test('what it depends on, and what those depend on', () => {
    const packages = lock({
      'node_modules/a': { dependencies: { b: '1' } },
      'node_modules/b': {},
      'node_modules/c8': { dependencies: { a: '1', '@scope/d': '1' } },
      'node_modules/@scope/d': {},
      'node_modules/typescript': {},
      'node_modules/other': { dependencies: { b: '1' } },
    });
    expect(c8Packages(packages)).toEqual(['node_modules/@scope/d', 'node_modules/a', 'node_modules/b', 'node_modules/c8']);
  });

  test('of two versions, the one that Node would load: the nearest', () => {
    const packages = lock({
      'node_modules/c8': { dependencies: { a: '1', b: '1' } },
      'node_modules/a': { dependencies: { b: '2', '@s/c': '1' } },
      'node_modules/a/node_modules/b': { dependencies: { e: '1' } },
      'node_modules/a/node_modules/@s/c': { dependencies: { b: '2', e: '1' } },
      'node_modules/b': {},
      'node_modules/e': {},
      'node_modules/f/node_modules/b': {},
    });
    expect(c8Packages(packages)).toEqual([
      'node_modules/a',
      'node_modules/a/node_modules/@s/c',
      'node_modules/a/node_modules/b',
      'node_modules/b',
      'node_modules/c8',
      'node_modules/e',
    ]);
  });

  test('packages that depend on each other', () => {
    const packages = lock({
      'node_modules/c8': { dependencies: { a: '1' } },
      'node_modules/a': { dependencies: { b: '1' } },
      'node_modules/b': { dependencies: { a: '1', c8: '1' } },
    });
    expect(c8Packages(packages)).toEqual(['node_modules/a', 'node_modules/b', 'node_modules/c8']);
  });

  test('peers that are needed, and not those that are only used when there', () => {
    const packages = lock({
      'node_modules/c8': { peerDependencies: { needed: '1', maybe: '1' }, peerDependenciesMeta: { maybe: { optional: true } } },
      'node_modules/needed': {},
      'node_modules/maybe': {},
    });
    expect(c8Packages(packages)).toEqual(['node_modules/c8', 'node_modules/needed']);
  });

  test('an optional dependency that npm left out is not needed', () => {
    const packages = lock({
      'node_modules/c8': { optionalDependencies: { there: '1', gone: '1' } },
      'node_modules/there': { optional: true },
    });
    expect(c8Packages(packages)).toEqual(['node_modules/c8', 'node_modules/there']);
  });

  test('a lock file without something it needs is an error, never a package without it', () => {
    expect(() => c8Packages(lock({ 'node_modules/a': {} }))).toThrow(/package-lock\.json has no c8/);
    expect(() => c8Packages(lock({ 'node_modules/c8': { dependencies: { a: '1' } } }))).toThrow(
      /node_modules\/c8 needs a, which package-lock\.json does not have/,
    );
  });
});

describe('the copy', () => {
  const at = (...names: string[]) => path.join(dir, 'repo', ...names);
  const out = () => path.join(dir, 'out');
  const write = (file: string, content = 'x') => {
    mkdirSync(path.dirname(at(file)), { recursive: true });
    writeFileSync(at(file), content);
  };

  /** A repository with these packages in its lock file, all of them installed. */
  function repository(packages: Lock['packages']) {
    write('package-lock.json', JSON.stringify(lock(packages)));
    for (const [folder, { version }] of Object.entries(packages)) write(`${folder}/package.json`, JSON.stringify({ version }));
  }

  beforeEach(() => {
    repository({
      'node_modules/c8': { version: '10.1.3', dependencies: { a: '1' }, optionalDependencies: { maybe: '1' } },
      'node_modules/a': { version: '1.0.0', dependencies: { b: '2' } },
      'node_modules/a/node_modules/b': { version: '2.0.0' },
      'node_modules/b': { version: '1.0.0' },
      'node_modules/maybe': { version: '3.0.0', optional: true },
    });
  });

  test('each package at the place it has in node_modules, and nothing of the others', () => {
    write('node_modules/c8/lib/report.js', 'the report');
    write('node_modules/a/node_modules/not-in-the-lock/index.js');
    expect(copyC8(at(), out())).toEqual({ version: '10.1.3', packages: 4, files: 5 });
    expect(filesOf(out())).toEqual([
      'node_modules/a/node_modules/b/package.json',
      'node_modules/a/package.json',
      'node_modules/c8/lib/report.js',
      'node_modules/c8/package.json',
      'node_modules/maybe/package.json',
    ]);
    expect(readFileSync(path.join(out(), 'node_modules/c8/lib/report.js'), 'utf8')).toBe('the report');
  });

  test('what was there from another time goes away', () => {
    mkdirSync(path.join(out(), 'node_modules/old'), { recursive: true });
    writeFileSync(path.join(out(), 'node_modules/old/index.js'), 'x');
    copyC8(at(), out());
    expect(filesOf(out()).filter((file) => file.includes('old'))).toEqual([]);
  });

  test('without npm ci: which package is not there, and what to do', () => {
    rmSync(at('node_modules'), { recursive: true });
    expect(() => copyC8(at(), out())).toThrow(/There is no node_modules\/a in .*: run "npm ci" there/);
    expect(existsSync(out())).toBe(false);
  });

  test('an install that is not the one of the lock file', () => {
    write('node_modules/a/package.json', '{"version":"0.9.0"}');
    expect(() => copyC8(at(), out())).toThrow(/node_modules\/a .*0\.9\.0.*1\.0\.0.*run "npm ci" in /);
  });

  test('an optional package that npm could not install does not stop it', () => {
    rmSync(at('node_modules/maybe'), { recursive: true });
    expect(copyC8(at(), out())).toMatchObject({ packages: 3 });
  });

  test('the node_modules of the repository is never the one that is emptied', () => {
    expect(() => copyC8(at(), at())).toThrow(/another folder/);
    expect(existsSync(at('node_modules/c8/package.json'))).toBe(true);
  });
});

describe('with the c8 of this repository', () => {
  let copy: string;
  let copied: ReturnType<typeof copyC8>;

  beforeAll(() => {
    copy = realpathSync(mkdtempSync(path.join(tmpdir(), 'visual studio c8 ')));
    copied = copyC8(ROOT, copy);
  });

  afterAll(() => rmSync(copy, { recursive: true, force: true }));

  test('the packages are the ones that "npm ci --omit=dev" installs: c8 is all that the repository depends on', () => {
    const shipped = Object.keys(LOCK.packages).filter((folder) => folder !== '' && !LOCK.packages[folder].dev);
    expect(shipped.length).toBeGreaterThan(50);
    expect(c8Packages(LOCK)).toEqual(shipped.sort());
    expect(copied).toEqual({ version: LOCK.packages['node_modules/c8'].version, packages: shipped.length, files: filesOf(copy).length });
  });

  test('the files are the ones that the VS Code extension ships', () => {
    const patterns = readFileSync(path.join(ROOT, '.vscodeignore'), 'utf8').split(/\r?\n/).filter((line) => line.startsWith('!node_modules/'));
    expect(patterns.length).toBeGreaterThan(8);
    const kept = patterns.map((pattern) => {
      const parts = pattern.slice(1).split(/(\*\*\/|\*)/);
      const source = parts.map((part) => ({ '**/': '(.*/)?', '*': '[^/]*' })[part] ?? part.replace(/[.@+]/g, '\\$&')).join('');
      return new RegExp(`^${source}$`);
    });
    const installed = c8Packages(LOCK).flatMap((folder) =>
      filesOf(path.join(ROOT, folder)).filter((file) => !file.startsWith('node_modules/')).map((file) => `${folder}/${file}`),
    );
    expect(filesOf(copy)).toEqual(installed.filter((file) => kept.some((pattern) => pattern.test(file))).sort());
  });

  test('the license of every package goes with it', () => {
    const license = /^licen[sc]e/i;
    const without = c8Packages(LOCK).filter((folder) => {
      const names = (root: string) => readdirSync(path.join(root, folder)).filter((name) => license.test(name)).sort();
      return names(copy).join() !== names(ROOT).join();
    });
    expect(without).toEqual([]);
  });

  test('it starts from there, away from the repository', () => {
    const result = spawnSync(process.execPath, [path.join(copy, 'node_modules/c8/bin/c8.js'), '--version'], { cwd: copy, encoding: 'utf8' });
    expect(result).toMatchObject({ status: 0, stdout: `${copied.version}\n` });
  });

  test('and covers a program as the extension asks: a JSON report', () => {
    const project = path.join(dir, 'project');
    mkdirSync(project);
    writeFileSync(path.join(project, 'sum.js'), 'exports.sum = (a, b) => a + b;\nexports.unused = () => {\n  return 1;\n};\n');
    writeFileSync(path.join(project, 'test.js'), "require('./sum').sum(1, 2);\n");
    const report = path.join(dir, 'report');
    const args = ['--reporter=json', `--reports-dir=${report}`, `--temp-directory=${path.join(report, 'v8')}`];
    const result = spawnSync(process.execPath, [path.join(copy, 'node_modules/c8/bin/c8.js'), ...args, 'node', 'test.js'], {
      cwd: project,
      encoding: 'utf8',
    });
    expect(result.status, result.stderr).toBe(0);
    const coverage = JSON.parse(readFileSync(path.join(report, 'coverage-final.json'), 'utf8')) as Record<string, { f: Record<string, number> }>;
    const [, sum] = Object.entries(coverage).find(([file]) => path.basename(file) === 'sum.js') ?? [];
    expect(Object.values(sum?.f ?? {}).sort()).toEqual([0, 1]);
  });
});

describe('the command, as the build runs it', () => {
  /** The script in a repository of its own, since it takes c8 from the one it is in. */
  const run = (...args: string[]) => {
    const script = path.join(dir, 'scripts/visualstudio-c8.mjs');
    if (!existsSync(script)) cpSync(path.dirname(SCRIPT), path.dirname(script), { recursive: true });
    return spawnSync(process.execPath, [script, ...args], { cwd: tmpdir(), encoding: 'utf8' });
  };

  test('one line with what went', () => {
    mkdirSync(path.join(dir, 'node_modules/c8'), { recursive: true });
    writeFileSync(path.join(dir, 'node_modules/c8/package.json'), '{"version":"10.1.3"}');
    writeFileSync(path.join(dir, 'package-lock.json'), JSON.stringify(lock({ 'node_modules/c8': { version: '10.1.3' } })));
    expect(run(path.join(dir, 'out'))).toMatchObject({ status: 0, stderr: '', stdout: 'c8 10.1.3: 1 packages, 1 files.\n' });
    expect(filesOf(path.join(dir, 'out'))).toEqual(['node_modules/c8/package.json']);
  });

  // MSBuild takes a line of this form for an error of the build, and shows its text.
  const ERROR = /^visualstudio-c8 : error : (.*)\n$/;

  test('without c8: an error of the build, with what to do', () => {
    writeFileSync(path.join(dir, 'package-lock.json'), JSON.stringify(lock({ 'node_modules/c8': { version: '10.1.3' } })));
    const result = run(path.join(dir, 'out'));
    expect(result).toMatchObject({ status: 1, stdout: '' });
    expect(ERROR.exec(result.stderr)?.[1]).toBe(
      `There is no node_modules/c8 in ${dir}: run "npm ci" there. The extension ships c8 with all it depends on.`,
    );
  });

  test.each([[[]], [['a', 'b']]])('bad arguments %j: the usage', (args) => {
    const result = run(...args);
    expect(result.status).toBe(1);
    expect(ERROR.exec(result.stderr)?.[1]).toMatch(/^Usage/);
  });
});
