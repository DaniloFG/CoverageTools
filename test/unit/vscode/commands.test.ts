import { expect, test, vi } from 'vitest';
import type { Project } from '../../../src/adapters/types';
import { RunQueue } from '../../../src/runner/queue';
import type { CommandDeps } from '../../../src/vscode/commands';

const h = vi.hoisted(() => ({
  commands: new Map<string, () => Promise<void>>(),
  report: undefined as ((value: { message: string }) => void) | undefined,
  shown: [] as string[],
}));

vi.mock('vscode', () => {
  const disposable = { dispose() {} };
  return {
    Disposable: { from: () => disposable },
    ProgressLocation: { Notification: 15 },
    commands: {
      registerCommand: (id: string, run: () => Promise<void>) => {
        h.commands.set(id, run);
        return disposable;
      },
    },
    window: {
      withProgress: (_options: unknown, task: (progress: object, token: object) => Promise<unknown>) =>
        task({ report: (value: { message: string }) => h.report?.(value) }, { onCancellationRequested: () => disposable }),
      showWarningMessage: async (text: string) => void h.shown.push(text),
    },
  };
});

const { registerCommands } = await import('../../../src/vscode/commands');

const project = (name: string): Project =>
  ({ key: `project:/w/${name}`, adapter: 'jest', ecosystem: 'node', dir: `/w/${name}`, name, supportsPartial: true, meta: {} });

test('a progress that can no longer be shown is told in the output, and the user still learns how the runs went', async () => {
  const log: string[] = [];
  const settled = new Map<string, () => void>();
  h.report = ({ message }) => {
    if (message === 'Running coverage: b (2/2)') throw new Error('it is gone');
  };
  registerCommands({
    discovery: { ready: Promise.resolve(), current: { projects: [project('a'), project('b')] } as never },
    queue: new RunQueue({ more: () => true }),
    runProject: ({ name }) => new Promise(resolve => settled.set(name, () => resolve({ status: 'tests-failed', message: 'A step exited with code 1' }))),
    log: line => log.push(line),
    showOutput: () => undefined,
    isTrusted: () => true,
    picked: { get: () => [], set: async () => undefined },
    runMode: { get: () => 'parallel', set: async () => undefined },
  } satisfies CommandDeps);

  const done = h.commands.get('coverageTools.runAll')!();
  await vi.waitFor(() => expect([...settled.keys()]).toEqual(['a', 'b']));
  settled.get('a')!();
  await vi.waitFor(() => expect(log).toEqual(['The progress of the runs could not be shown: it is gone']));
  settled.get('b')!();
  await done;
  expect(log.slice(1)).toEqual([
    'Tests failed in a (tests-failed): A step exited with code 1',
    'Tests failed in b (tests-failed): A step exited with code 1',
  ]);
  expect(h.shown).toEqual(['Tests failed in a, b; coverage was still loaded.']);
});
