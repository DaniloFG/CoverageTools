import { expect, test, vi } from 'vitest';
import { jestAdapter } from '../../../src/adapters/jest';
import { nodeGenericAdapter } from '../../../src/adapters/nodeGeneric';
import { packageManagerOf, selectedTestFiles } from '../../../src/adapters/nodeShared';
import { createPythonAdapter, pythonAdapter } from '../../../src/adapters/python';
import type { PlanContext, Project } from '../../../src/adapters/types';
import { vitestAdapter } from '../../../src/adapters/vitest';
import { DEFAULT_SETTINGS } from '../../../src/settings';
import { memoryFs } from './memoryFs';

// The path rules of Windows on every machine: there, spellings that differ in letter case are one path.
vi.mock('node:path', async importOriginal => {
  const { win32 } = await importOriginal<typeof import('node:path')>();
  return { ...win32, default: win32 };
});

const DIR = 'C:\\w\\app';

function context(files: Record<string, string>, stdout = ''): PlanContext {
  return { tmpDir: 'C:\\t', fs: memoryFs(files), settings: DEFAULT_SETTINGS, c8Bin: 'C:\\c8.js', probe: async () => ({ code: 0, stdout }) };
}

test('the lockfile search stops at the workspace folder, however it is spelled', async () => {
  const fs = memoryFs({ 'C:\\w\\yarn.lock': '' });
  expect(await packageManagerOf(DIR, fs)).toBe('yarn');
  expect(await packageManagerOf(DIR, fs, 'c:\\W\\App')).toBe('npm');
});

test('a test file selected in two spellings counts once, as the disk spells it when its folder is selected too', async () => {
  const onDisk = `${DIR}\\src\\a.test.js`;
  const other = 'c:\\w\\app\\SRC\\A.test.js';
  const fs = memoryFs({ [onDisk]: '' });
  const select = (...paths: string[]): Promise<string[]> => selectedTestFiles(DIR, paths, fs, [], rel => rel.endsWith('.test.js'));
  expect(await select(onDisk, other)).toEqual([onDisk]);
  expect(await select(other, onDisk)).toEqual([other]);
  expect(await select(other, `${DIR}\\src`)).toEqual([onDisk]);
});

test('Vitest: a file spelled otherwise than on the disk is not excluded from its own run', async () => {
  const files = { [`${DIR}\\package.json`]: '{"scripts":{"test":"vitest"}}', [`${DIR}\\src\\a.test.ts`]: '', [`${DIR}\\src\\a.test.tsx`]: '' };
  const project = (await vitestAdapter.detect(DIR, memoryFs(files)))!;
  const { steps } = await vitestAdapter.plan(project, { kind: 'partial', paths: [`${DIR}\\SRC\\A.test.ts`] }, context(files));
  expect(steps.map(s => s.args.slice(s.args.indexOf('--coverage.reportOnFailure') + 1))).toEqual([['--exclude=src/a.test.tsx', 'SRC/A.test.ts']]);
});

test('unittest: a path selected in two spellings runs once', async () => {
  const project: Project = { key: `project:${DIR}`, adapter: 'python', ecosystem: 'python', dir: DIR, name: 'app', supportsPartial: true, meta: {} };
  const runs = async (...paths: string[]): Promise<string[][]> => {
    const ctx = context({}, '{"pytest":false,"pytest_cov":false,"coverage":true}');
    const { steps } = await createPythonAdapter().plan(project, { kind: 'partial', paths }, ctx);
    return steps.filter(s => s.args.includes('unittest')).map(s => s.args.slice(s.args.indexOf('unittest') + 1));
  };
  expect(await runs(`${DIR}\\tests`, 'c:\\w\\app\\Tests')).toEqual([['discover', '-s', 'tests']]);
  expect(await runs(`${DIR}\\tests\\unit`, 'c:\\w\\app\\Tests', `${DIR}\\TESTS\\test_a.py`)).toEqual([['discover', '-s', 'Tests']]);
  expect(await runs(`${DIR}\\a\\test_a.py`, `${DIR}\\A\\TEST_A.PY`)).toEqual([['a\\test_a.py']]);
});

test('a project in the root of a drive is named after the drive', async () => {
  const at = (files: Record<string, string>) => ({ ...memoryFs(files), find: async () => Object.keys(files) });
  const packageOf = (test: string) => at({ 'X:\\package.json': JSON.stringify({ scripts: { test } }) });
  expect((await jestAdapter.detect('X:\\', packageOf('jest')))?.name).toBe('X:\\');
  expect((await vitestAdapter.detect('X:\\', packageOf('vitest')))?.name).toBe('X:\\');
  expect((await nodeGenericAdapter.detect('X:\\', packageOf('mocha')))?.name).toBe('X:\\');
  expect((await pythonAdapter.detect('X:\\', at({ 'X:\\test_a.py': '' })))?.name).toBe('X:\\');
});
