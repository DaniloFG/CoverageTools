import { beforeEach, expect, test, vi } from 'vitest';
import { DEFAULT_SETTINGS } from '../../../src/settings';

const h = vi.hoisted(() => ({ values: {} as Record<string, unknown> }));

vi.mock('vscode', () => ({
  workspace: { getConfiguration: (section: string) => ({ get: (key: string) => h.values[`${section}.${key}`] }) },
}));

const { readSettings, settingsReader } = await import('../../../src/vscode/config');

beforeEach(() => { h.values = {}; });

test('what is not set, or not valid, is as by default', () => {
  expect(readSettings()).toEqual(DEFAULT_SETTINGS);
  h.values = { 'coverageTools.exclude': '**/dist/**', 'coverageTools.watch.globs': ['**/a.xml', 1], 'coverageTools.watch.enabled': 'no' };
  expect(readSettings()).toEqual(DEFAULT_SETTINGS);
});

test('the globs of a setting there is no room for are not used, and are told once however often it is read', () => {
  const log: string[] = [];
  const settingsOf = settingsReader(msg => log.push(msg));
  h.values = { 'coverageTools.exclude': ['**/dist/**', `**/{${'a,'.repeat(5_000)}}`, '**/out/**'], 'coverageTools.watch.globs': ['**/a.xml', 'b'.repeat(9_990), 'c'.repeat(9_990)] };
  for (let i = 0; i < 3; i++) expect(settingsOf()).toEqual({ ...DEFAULT_SETTINGS, exclude: ['**/dist/**', '**/out/**'], watchGlobs: ['**/a.xml', 'b'.repeat(9_990)] });
  expect(log.sort()).toEqual([
    'Ignored "**/{a,a,a,a,a,a,a,a,a,a,a,a,a,a,a,a,a,a,…" in coverageTools.exclude: the globs of a setting can have 10,000 characters in all.',
    `Ignored "${'c'.repeat(40)}…" in coverageTools.watch.globs: the globs of a setting can have 10,000 characters in all.`,
  ]);
  h.values['coverageTools.exclude'] = [...h.values['coverageTools.exclude'] as string[], 'd'.repeat(10_001)];
  settingsOf();
  expect(log).toHaveLength(3);
});
