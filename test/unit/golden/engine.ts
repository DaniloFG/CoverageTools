import nodePath from 'node:path';
import { isDeepStrictEqual } from 'node:util';
import { vi } from 'vitest';
import { runWorld, type RunWorld } from './runWorld';
import { vscodeStub, type VscodeStub } from './vscodeStub';

export type PathRules = typeof nodePath.posix;

const MODULES = {
  adapters: () => import('../../../src/adapters/index'),
  apply: () => import('../../../src/watcher/apply'),
  attribution: () => import('../../../src/watcher/attribution'),
  batch: () => import('../../../src/runner/batch'),
  batcher: () => import('../../../src/watcher/batcher'),
  capacity: () => import('../../../src/runner/capacity'),
  cobertura: () => import('../../../src/parsers/cobertura'),
  custom: () => import('../../../src/adapters/custom'),
  discovery: () => import('../../../src/discovery'),
  dotnetMtp: () => import('../../../src/adapters/dotnetMtp'),
  dotnetShared: () => import('../../../src/adapters/dotnetShared'),
  exec: () => import('../../../src/runner/exec'),
  fileEvents: () => import('../../../src/vscode/fileEvents'),
  format: () => import('../../../src/format'),
  glob: () => import('../../../src/glob'),
  istanbul: () => import('../../../src/parsers/istanbul'),
  lcov: () => import('../../../src/parsers/lcov'),
  load: () => import('../../../src/parsers/load'),
  merge: () => import('../../../src/merge'),
  model: () => import('../../../src/model'),
  nodeShared: () => import('../../../src/adapters/nodeShared'),
  parserTypes: () => import('../../../src/parsers/types'),
  paths: () => import('../../../src/parsers/paths'),
  picker: () => import('../../../src/picker'),
  python: () => import('../../../src/adapters/python'),
  reportWatcher: () => import('../../../src/vscode/reportWatcher'),
  settings: () => import('../../../src/settings'),
  store: () => import('../../../src/store'),
  suppression: () => import('../../../src/runner/suppression'),
  vitest: () => import('../../../src/adapters/vitest'),
};

type Modules = { [K in keyof typeof MODULES]: Awaited<ReturnType<(typeof MODULES)[K]>> } & { runProject: typeof import('../../../src/runner/runProject') };

/** The places the cases are about: the same names, hence the same lengths and quoting, on every machine. */
export interface Places { root: string; tmp: string; c8: string }

/** What `process.env.PATH` holds while the engine runs. */
const PATH_VARIABLE = '${PATH}';

/** The engine's modules, loaded as they are on one platform. */
export interface Engine extends Modules {
  readonly windows: boolean;
  readonly path: PathRules;
  readonly places: Places;
  readonly vscode: VscodeStub;
  /** The processes and the disk of the runs of `runProject`. */
  readonly world: RunWorld;
  /** Runs `fn` with `process.platform` and `PATH` as on that platform; the engine reads both when it is called, too. */
  run<T>(fn: () => T | Promise<T>): Promise<T>;
}

export interface Engines { posix: Engine; windows: Engine }

async function onPlatform<T>(platform: NodeJS.Platform, fn: () => T | Promise<T>): Promise<T> {
  const original = Object.getOwnPropertyDescriptor(process, 'platform')!;
  const { PATH } = process.env;
  Object.defineProperty(process, 'platform', { ...original, value: platform });
  process.env.PATH = PATH_VARIABLE;
  try {
    return await fn();
  } finally {
    Object.defineProperty(process, 'platform', original);
    process.env.PATH = PATH;
  }
}

async function load(windows: boolean): Promise<Engine> {
  const platform = windows ? 'win32' : 'linux';
  const path = windows ? nodePath.win32 : nodePath.posix;
  const places = windows
    ? { root: 'C:\\golden-root', tmp: 'C:\\golden-tmp', c8: 'C:\\golden-c8\\c8.js' }
    : { root: '/golden-root', tmp: '/golden-tmp', c8: '/golden-c8/c8.js' };
  const vscode = vscodeStub(path);
  const world = runWorld(path, places.tmp);
  vi.resetModules();
  vi.doMock('vscode', () => vscode.module);
  if (windows) vi.doMock('node:path', () => ({ ...path, default: path }));
  else vi.doUnmock('node:path');
  const loaded: Record<string, unknown> = {};
  await onPlatform(platform, async () => {
    for (const [name, importModule] of Object.entries(MODULES)) loaded[name] = await importModule();
    // Last, so that only this module gets them: its other imports are loaded already.
    vi.doMock('node:os', () => ({ default: world.os }));
    vi.doMock('node:fs/promises', () => world.fs);
    vi.doMock('../../../src/runner/exec', () => ({ exec: world.exec }));
    loaded.runProject = await import('../../../src/runner/runProject');
    vi.doUnmock('../../../src/runner/exec');
    vi.doUnmock('node:fs/promises');
    vi.doUnmock('node:os');
  });
  return {
    ...(loaded as Modules),
    windows,
    path,
    vscode,
    world,
    places,
    run: fn => onPlatform(platform, fn),
  };
}

/** The engine twice: as it is on Linux and as it is on Windows, whose path, quoting and command name rules differ. */
export async function loadEngines(): Promise<Engines> {
  const posix = await load(false);
  const windows = await load(true);
  return { posix, windows };
}

/** What a case gives on both platforms; `windows` is left out when it gives the same there. */
export async function onBoth<T>(engines: Engines, make: (engine: Engine) => T | Promise<T>): Promise<{ expected: T; windows?: T }> {
  const expected = await engines.posix.run(() => make(engines.posix));
  const windows = await engines.windows.run(() => make(engines.windows));
  return isDeepStrictEqual(expected, windows) ? { expected } : { expected, windows };
}

/** `value` with the places of the engine's platform replaced by their names in every string; a project named after the root keeps that name. */
export function named<T>(value: T, { places, path }: Engine): T {
  const rootName = path.basename(places.root);
  return mapStrings(value, text => {
    const out = text.split(places.root).join('${root}').split(places.tmp).join('${tmp}').split(places.c8).join('${c8}');
    if (out !== rootName && /golden-(root|tmp|c8)/.test(out)) throw new Error(`A place is left in ${JSON.stringify(out)}`);
    return out;
  });
}

/** Like `named`, for values made of paths only: also with `/` between the segments. */
export function portable<T>(value: T, engine: Engine): T {
  return mapStrings(named(value, engine), text => (engine.windows ? text.split('\\').join('/') : text));
}

function mapStrings<T>(value: T, map: (text: string) => string): T {
  if (typeof value === 'string') return map(value) as T;
  if (Array.isArray(value)) return value.map(v => mapStrings(v, map)) as T;
  if (typeof value !== 'object' || value === null) return value;
  return Object.fromEntries(Object.entries(value).map(([k, v]) => [map(k), mapStrings(v, map)])) as T;
}
