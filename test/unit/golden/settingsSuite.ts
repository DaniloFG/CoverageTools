import type { Engines } from './engine';

const RUN: ReadonlyArray<{ mode?: unknown; maxParallel?: unknown }> = [
  {}, { mode: 'parallel', maxParallel: 3 }, { mode: 'sequential', maxParallel: 5 }, { mode: 'fast', maxParallel: '4' }, { mode: 'Parallel', maxParallel: 2 }, { mode: 'parallel' },
  { mode: 'parallel', maxParallel: 0 }, { mode: 'parallel', maxParallel: -2 }, { mode: 'parallel', maxParallel: 0.5 }, { mode: 'parallel', maxParallel: 1 },
  { mode: 'parallel', maxParallel: 2.9 }, { mode: 'parallel', maxParallel: 1e9 }, { mode: null, maxParallel: null }, { mode: true, maxParallel: true }, { mode: ['parallel'], maxParallel: [2] },
  { mode: 'parallel', maxParallel: NaN }, { mode: 'parallel', maxParallel: Infinity }, { mode: 'parallel', maxParallel: -Infinity }, { mode: '', maxParallel: '' },
];

const show = (value: unknown): string => (typeof value === 'number' ? String(value) : JSON.stringify(value) ?? 'unset');

export function settingsSuite({ posix: engine }: Engines): object {
  const { DEFAULT_RUN_SETTINGS, DEFAULT_SETTINGS, runSettingsFrom } = engine.settings;
  return {
    about: 'The defaults, and the run settings made from raw values: a member that is absent is not set, { "number": "NaN" } is a number JSON cannot hold.',
    defaults: { settings: DEFAULT_SETTINGS, run: DEFAULT_RUN_SETTINGS },
    runSettings: RUN.map(({ mode, maxParallel }) => ({
      name: `${show(mode)}, ${show(maxParallel)}`,
      mode,
      maxParallel: typeof maxParallel === 'number' && !Number.isFinite(maxParallel) ? { number: String(maxParallel) } : maxParallel,
      expected: runSettingsFrom(mode, maxParallel),
    })),
  };
}
