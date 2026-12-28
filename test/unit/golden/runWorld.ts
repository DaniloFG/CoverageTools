import type { CommandSpec } from '../../../src/adapters/types';
import type { PathRules } from './engine';

/** A report file: when it was written, and how large it is. */
export interface Written { mtimeMs: number; size: number }

type Io = Parameters<typeof import('../../../src/runner/exec').exec>[1];

/** The parts of the machine `runProject` uses, driven by the cases: what is on the disk, and what the processes it starts do. */
export interface RunWorld {
  /** The files there are, by path. */
  readonly files: Map<string, Written>;
  /** What the next processes do. */
  start: (spec: CommandSpec, io: Io) => Promise<{ code: number | null }>;
  readonly exec: (spec: CommandSpec, io: Io) => Promise<{ code: number | null }>;
  readonly os: object;
  readonly fs: object;
}

export function runWorld(path: PathRules, tmp: string): RunWorld {
  const files = new Map<string, Written>();
  const isDirectory = (p: string): boolean => [...files.keys()].some(f => f.startsWith(p + path.sep));
  const world: RunWorld = {
    files,
    start: async () => ({ code: 0 }),
    exec: (spec, io) => world.start(spec, io),
    os: { tmpdir: () => path.dirname(tmp) },
    fs: {
      realpath: async (p: string) => p,
      mkdtemp: async () => tmp,
      rm: async (p: string) => {
        for (const f of [...files.keys()]) if (f.startsWith(p + path.sep)) files.delete(f);
      },
      stat: async (p: string) => ({ ...files.get(p), ino: 1 }),
      readdir: async (dir: string) => {
        const names = new Set([...files.keys()].filter(f => f.startsWith(dir + path.sep)).map(f => f.slice(dir.length + 1).split(path.sep)[0]));
        return [...names].sort().map(name => ({ name, isDirectory: () => isDirectory(path.join(dir, name)), isFile: () => files.has(path.join(dir, name)) }));
      },
    },
  };
  return world;
}
