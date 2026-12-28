import { beforeEach, expect, test, vi } from 'vitest';
import { loadReport } from '../../../src/parsers/load';

/** What is on the disk: the text of the one report, the files that exist, and the folders that really are somewhere else. */
const disk = vi.hoisted(() => ({ report: '', files: [] as string[], asked: [] as string[], real: {} as Record<string, string>, realAsked: [] as string[] }));

// The path rules of Windows on every machine, and no disk: a path of a report can name a server.
vi.mock('node:path', async importOriginal => {
  const { win32 } = await importOriginal<typeof import('node:path')>();
  return { ...win32, default: win32 };
});
vi.mock('node:fs', () => ({
  readFileSync: () => Buffer.from(disk.report),
  statSync: (p: string) => {
    disk.asked.push(p);
    return disk.files.includes(p) ? { isFile: () => true } : undefined;
  },
  realpathSync: {
    native: (p: string) => {
      disk.realAsked.push(p);
      if (!(p in disk.real)) throw new Error('ENOENT');
      return disk.real[p];
    },
  },
}));

beforeEach(() => {
  disk.asked.length = 0;
  disk.realAsked.length = 0;
  disk.real = {};
});

/** The files a report about `paths` is found to be about, when all of `disk.files` exist. */
function load(reportPath: string, roots: readonly string[], ...paths: string[]): string[] {
  disk.report = paths.map(p => `SF:${p}\nDA:1,1\nend_of_record\n`).join('');
  return loadReport(reportPath, roots).files.map(f => f.path);
}

const HERE = 'C:\\w\\src\\a.js';

test('a report has no server asked for a file, nor a device', () => {
  const elsewhere = ['\\\\elsewhere\\share\\a.js', '//elsewhere/share/b.js', '\\\\?\\UNC\\elsewhere\\share\\c.js', '\\\\.\\UNC\\elsewhere\\share\\d.js', '\\\\.\\pipe\\e.js'];
  disk.files = [HERE, ...elsewhere];
  load('C:\\w\\coverage\\lcov.info', ['C:\\w'], 'src/a.js', ...elsewhere);
  expect(disk.asked.length).toBeGreaterThan(0);
  expect(disk.asked.filter(p => p.startsWith('\\\\'))).toEqual([]);
});

test('files are looked for on the server that the report or a root is on', () => {
  disk.files = ['\\\\nas\\dev\\w\\src\\a.js', '\\\\NAS\\other\\b.js', '\\\\wsl.localhost\\Ubuntu\\w\\c.js', '\\\\nas2\\dev\\d.js'];
  const loaded = load('\\\\nas\\dev\\w\\coverage\\lcov.info', ['C:\\w', '\\\\wsl.localhost\\Ubuntu\\w'], 'src/a.js', ...disk.files.slice(1));
  expect(disk.asked.filter(p => p.startsWith('\\\\nas2'))).toEqual([]);
  expect(disk.files.slice(0, 3).every(p => disk.asked.includes(p))).toBe(true);
  expect(loaded).toHaveLength(4);
});

test('the long form of a path is the same place: a drive, and a server', () => {
  disk.files = ['\\\\?\\C:\\w\\src\\a.js', '\\\\?\\UNC\\nas\\dev\\w\\src\\b.js'];
  load('\\\\?\\C:\\w\\coverage\\lcov.info', ['\\\\?\\C:\\w'], 'src/a.js', '\\\\?\\UNC\\elsewhere\\share\\a.js');
  load('\\\\?\\UNC\\nas\\dev\\w\\coverage\\lcov.info', ['\\\\?\\UNC\\nas\\dev\\w'], 'src/b.js', '\\\\?\\UNC\\elsewhere\\dev\\b.js');
  expect(disk.asked.filter(p => p.includes('elsewhere'))).toEqual([]);
  expect(disk.files.every(p => disk.asked.includes(p))).toBe(true);
});

const MAPPED = 'Z:\\repo';
const SHARE = '\\\\server\\share\\repo';
const EMPTY = { statementMap: {}, s: {}, fnMap: {}, f: {}, branchMap: {}, b: {} };

test.each([
  ['Cobertura, by its source', 'coverage.xml', `<coverage><sources><source>${SHARE}\\mypkg</source></sources><packages><package name="."><classes><class filename="a.py"><lines><line number="1" hits="1"/></lines></class></classes></package></packages></coverage>`],
  ['Istanbul', 'coverage-final.json', JSON.stringify({ [`${SHARE}\\mypkg\\a.py`]: { path: `${SHARE}\\mypkg\\a.py`, ...EMPTY } })],
  ['LCOV, in another letter case and with slashes', 'lcov.info', 'SF://SERVER/Share/repo/mypkg/a.py\nDA:1,1\nend_of_record\n'],
])('a folder that was opened by the letter of a network drive has the files that the tool names by the share: %s', (_name, report, text) => {
  disk.report = text;
  disk.files = ['Z:\\repo\\mypkg\\a.py', `${SHARE}\\mypkg\\a.py`];
  disk.real = { [MAPPED]: SHARE };
  const { files, dropped } = loadReport(`C:\\Temp\\run\\${report}`, [MAPPED]);
  expect(files.map(f => f.path)).toEqual(['Z:\\repo\\mypkg\\a.py']);
  expect(dropped).toBe(0);
  expect(disk.asked).toEqual(['Z:\\repo\\mypkg\\a.py']);
});

test('besides the servers of the folders as they were opened, only those where they really are are asked for files', () => {
  disk.real = { [MAPPED]: SHARE };
  disk.files = ['\\\\server\\share\\lib\\b.js', '\\\\elsewhere\\share\\repo\\c.js'];
  expect(load('C:\\Temp\\run\\lcov.info', ['C:\\w', MAPPED], ...disk.files)).toHaveLength(2);
  expect(disk.asked).toEqual(['\\\\server\\share\\lib\\b.js']);
});

test('where the folders really are is asked once for a report, and only for a file that is in none of them', () => {
  disk.real = { [MAPPED]: SHARE };
  disk.files = ['Z:\\repo\\a.js', 'Z:\\repo\\b.js', 'Z:\\repo\\c.js'];
  load('Z:\\repo\\coverage\\lcov.info', [MAPPED], 'z:\\repo\\a.js', 'b.js', 'Z:/Repo/c.js');
  expect(disk.realAsked).toEqual([]);
  load('Z:\\repo\\coverage\\lcov.info', [MAPPED, 'C:\\gone'], ...['a.js', 'b.js', 'c.js', 'd.js'].map(name => `${SHARE}\\${name}`));
  expect(disk.realAsked).toEqual([MAPPED, 'C:\\gone']);
});

test('a folder that does not tell where it is does not keep the others from being found', () => {
  disk.real = { [MAPPED]: SHARE };
  disk.files = ['Z:\\repo\\a.js'];
  expect(load('C:\\Temp\\run\\lcov.info', ['\\\\gone\\share', MAPPED], `${SHARE}\\a.js`)).toEqual(disk.files);
});

test.each([
  ['\\\\?\\C:\\w\\src\\a.js', 'C:\\w', HERE], ['//?/c:/w/src/a.js', 'C:\\w', HERE],
  ['\\\\?\\UNC\\srv\\share\\r\\a.py', '\\\\srv\\share\\r', '\\\\srv\\share\\r\\a.py'], ['\\\\?\\unc\\SRV\\share\\r\\a.py', '\\\\srv\\share\\r', '\\\\SRV\\share\\r\\a.py'],
  [`\\\\?\\UNC${SHARE.slice(1)}\\a.py`, MAPPED, 'Z:\\repo\\a.py'],
])('the long form that a report has of a path is the path: %s', (raw, root, expected) => {
  disk.real = { [MAPPED]: SHARE };
  disk.files = [expected];
  expect(load(`${root}\\coverage\\lcov.info`, [root], raw)).toEqual([expected]);
  expect(disk.asked).toEqual([expected]);
});

test('no other path that begins like the long form has a file looked for', () => {
  const others = [
    '\\\\?\\UNC\\elsewhere\\share\\a.js', '\\\\?\\Volume{5b1b1c5e-0000-0000-0000-100000000000}\\w\\a.js', '\\\\?\\GLOBALROOT\\Device\\Mup\\elsewhere\\share\\a.js', '\\\\.\\C:\\w\\a.js', '\\\\.\\UNC\\srv\\share\\a.js',
    '\\\\?\\UNC\\.\\pipe\\a.js', '\\\\?\\UNC\\?\\UNC\\elsewhere\\share\\a.js', '\\\\?\\UNC\\srv\\..\\elsewhere\\share\\a.js', '\\\\?\\C:w\\a.js',
  ];
  load('C:\\w\\coverage\\lcov.info', ['C:\\w', '\\\\srv\\share\\r'], ...others);
  expect(disk.asked).toEqual([]);
});
