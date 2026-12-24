import { expect, test, vi } from 'vitest';
import type { Project } from '../../../src/adapters/types';
import { mergeRunItems, type RunItem } from '../../../src/runner/batch';

// The path rules of Windows on every machine: there, spellings that differ in letter case are one path.
vi.mock('node:path', async importOriginal => {
  const { win32 } = await importOriginal<typeof import('node:path')>();
  return { ...win32, default: win32 };
});

const project: Project = { key: 'project:C:\\w', adapter: 'python', ecosystem: 'python', dir: 'C:\\w', name: 'w', supportsPartial: true, meta: {} };
const partial = (...paths: string[]): RunItem => ({ project, target: { kind: 'partial', paths } });

test.each([
  [['C:\\w\\t\\A.Test.js', 'c:\\w\\T\\a.test.js'], ['C:\\w\\t\\A.Test.js']],
  [['C:\\w\\t', 'C:\\w\\t\\'], ['C:\\w\\t']],
  [['c:\\w\\t\\a.test.js', 'C:\\w\\T'], ['C:\\w\\T']],
  [['C:\\w\\T\\', 'c:\\w\\t\\sub\\a.test.js', 'C:\\w\\tt\\a.test.js'], ['C:\\w\\T\\', 'C:\\w\\tt\\a.test.js']],
  [['\\\\nas\\dev\\w\\t', '\\\\NAS\\dev\\w\\T\\a.test.js'], ['\\\\nas\\dev\\w\\t']],
  [['C:\\', 'C:\\w\\a.test.js', 'D:\\a.test.js'], ['C:\\', 'D:\\a.test.js']],
])('mergeRunItems: %j is one run of %j', (paths, expected) => {
  expect(mergeRunItems(paths.map(p => partial(p)))).toEqual([partial(...expected)]);
  expect(mergeRunItems([partial(...paths)])).toEqual([partial(...expected)]);
});
