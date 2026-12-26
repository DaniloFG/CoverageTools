// The whole extension over a fake `vscode`: what its parts are given, which the tests of each part do not see.
import path from 'node:path';
import type { ExtensionContext } from 'vscode';
import { expect, test, vi } from 'vitest';
import { createFakeVscode, fakeContext } from '../../perf/fakeVscode';

test('the globs of a setting there is no room for are told in one line, whatever reads the settings and however often', async () => {
  const root = path.resolve('/w');
  const fake = createFakeVscode({
    folders: [root],
    files: new Map([[path.join(root, 'app', 'notes.txt'), '']]),
    settings: new Map<string, unknown>([
      ['coverageTools.exclude', ['x'.repeat(10_000), '**/gen/**']],
      ['coverageTools.commands', { app: 'exit 0' }],
    ]),
  });
  vi.doMock('vscode', () => fake.module);
  const { activate } = await import('../../../src/extension');
  const told = (): string[] => fake.output.filter(line => line.startsWith('Ignored'));
  const line = (glob: string): string => `Ignored "${glob}" in coverageTools.exclude: the globs of a setting can have 10,000 characters in all.`;
  const context = fakeContext(path.resolve('/extension'));
  try {
    const { ready, watching } = activate(context as unknown as ExtensionContext);
    await watching;
    await ready;
    expect(told()).toEqual([line('**/gen/**')]);

    // Read again: by those that follow the settings, when another one changes, and by a run.
    fake.changeSettings(new Map([['coverageTools.nestedProjects', 'outer']]));
    await fake.run('coverageTools.runAll');
    expect(fake.output.some(l => l.includes('app'))).toBe(true);
    expect(told()).toEqual([line('**/gen/**')]);

    fake.changeSettings(new Map([['coverageTools.exclude', ['x'.repeat(10_000), '**/out/**']]]));
    expect(told()).toEqual([line('**/gen/**'), line('**/out/**')]);
  } finally {
    context.dispose();
  }
});
