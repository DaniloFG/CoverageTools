import { beforeEach, expect, test, vi } from 'vitest';
import { loadReport } from '../../../src/parsers/load';

/** What is on the disk: the text of the one report, and the files that exist. */
const disk = vi.hoisted(() => ({ report: '', files: [] as string[], asked: [] as string[] }));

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
}));

beforeEach(() => {
  disk.asked.length = 0;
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
