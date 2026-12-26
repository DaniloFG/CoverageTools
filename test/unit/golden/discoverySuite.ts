import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import nodePath from 'node:path';
import type { DiscoveryState } from '../../../src/discovery';
import type { Settings } from '../../../src/settings';
import { MARKER_NAMES, SCENARIOS, TOOLS, type Folder, type Scenario, type Step } from './discoveryCases';
import { onBoth, portable, type Engine, type Engines } from './engine';
import { MemoryFs, type Files } from './fs';
import { filesJson } from './text';

const REPOSITORY = nodePath.join(__dirname, '../../..');
const DEFAULT_FOLDERS: readonly Folder[] = [{ path: '.' }];

/** The files git tracks below a directory of the repository, relative to it: what every checkout has, whatever the tools left there. */
export function trackedFiles(directory: string): Files {
  const paths = execFileSync('git', ['ls-files', '-z', '--', directory], { cwd: REPOSITORY, encoding: 'utf8' }).split('\0').filter(p => p !== '').sort();
  return Object.fromEntries(paths.map(p => [p.slice(directory.length + 1), readFileSync(nodePath.join(REPOSITORY, p), 'utf8')]));
}

export function discoverIn(engine: Engine, fs: MemoryFs, folders: readonly Folder[] = DEFAULT_FOLDERS): Promise<DiscoveryState> {
  const settings = new Map<string, Settings>(folders.map(f => [fs.at(f.path), { ...engine.settings.DEFAULT_SETTINGS, ...f.settings }]));
  return engine.discovery.discover([...settings.keys()], fs, folder => settings.get(folder)!, engine.adapters.ADAPTERS);
}

const sorted = (paths: Iterable<string>, engine: Engine): string[] => portable([...paths], engine).sort();

function stateJson(state: DiscoveryState, engine: Engine): object {
  return {
    projects: portable(state.projects.map(({ meta, ...p }) => ({
      key: p.key, adapter: p.adapter, ecosystem: p.ecosystem, name: p.name, dir: p.dir, definingFile: p.definingFile, supportsPartial: p.supportsPartial,
      workspaceFolder: meta.workspaceFolder, command: meta.command,
    })), engine),
    testFiles: portable(Object.fromEntries(state.testFiles), engine),
    solutions: portable(Object.fromEntries(state.solutions), engine),
    runnablePaths: sorted(state.runnablePaths, engine),
  };
}

/** Every file, and every directory with a final `/`. */
function everyPath(files: Files): string[] {
  const directories = new Set(['./']);
  for (const file of Object.keys(files)) {
    for (let at = file.indexOf('/'); at >= 0; at = file.indexOf('/', at + 1)) directories.add(file.slice(0, at + 1));
  }
  return [...directories, ...Object.keys(files)].sort();
}

/** The native path of what a case writes, spelled as it is there. */
const spelled = (engine: Engine, rel: string): string =>
  (rel === '.' ? engine.places.root : [engine.places.root, ...rel.split('/')].join(engine.path.sep));

function resolved(engine: Engine, state: DiscoveryState, asked: string): object[] {
  const directory = asked.endsWith('/');
  return portable(
    engine.discovery.resolveTarget(spelled(engine, directory ? asked.slice(0, -1) : asked), directory, state)
      .map(({ project, target }) => ({ project: project.key, target: target.kind === 'full' ? 'full' : target.paths })),
    engine);
}

async function refreshed(engine: Engine, files: Files, folders: readonly Folder[] | undefined, steps: readonly Step[]): Promise<object[]> {
  const fs = new MemoryFs(engine, files);
  let state = await discoverIn(engine, fs, folders);
  const out: object[] = [];
  for (const { write = {}, remove = [], path } of steps) {
    for (const [rel, text] of Object.entries(write)) fs.write(rel, text);
    for (const rel of remove) fs.remove(rel);
    const before = state;
    const { state: after, rediscover } = await engine.discovery.refreshFile(state, spelled(engine, path), fs);
    state = after;
    const changed = after !== before && {
      testFiles: portable(Object.fromEntries(after.testFiles), engine), runnablePaths: sorted(after.runnablePaths, engine),
    };
    if (after !== before && (after.projects !== before.projects || after.solutions !== before.solutions)) throw new Error('A refresh changed more than the golden files hold');
    out.push({ known: engine.discovery.isKnown(before, spelled(engine, path)), rediscover, changed: after !== before, ...changed });
  }
  return out;
}

/** What discovery gives for the files of a case, and what each path it asks for runs. */
async function discovered(engines: Engines, { files, folders, ask, refresh }: Omit<Scenario, 'name'>): Promise<object> {
  const on = async (engine: Engine): Promise<DiscoveryState> => engine.run(() => discoverIn(engine, new MemoryFs(engine, files), folders));
  const states = new Map([[engines.posix, await on(engines.posix)], [engines.windows, await on(engines.windows)]]);
  const resolve: object[] = [];
  const resolveNothing: string[] = [];
  for (const path of ask ?? everyPath(files)) {
    const both = await onBoth(engines, engine => resolved(engine, states.get(engine)!, path));
    if (both.expected.length === 0 && both.windows === undefined) resolveNothing.push(path);
    else resolve.push({ path, ...both });
  }
  const steps = refresh === undefined ? undefined : await onBoth(engines, engine => refreshed(engine, files, folders, refresh));
  return {
    ...(await onBoth(engines, engine => stateJson(states.get(engine)!, engine))),
    ...(resolve.length > 0 ? { resolve } : {}),
    ...(resolveNothing.length > 0 ? { resolveNothing } : {}),
    ...(steps !== undefined ? {
      refresh: refresh!.map((step, i) => ({
        ...(step.write !== undefined ? { write: filesJson(step.write) } : {}),
        ...(step.remove !== undefined ? { remove: step.remove } : {}),
        path: step.path,
        expected: steps.expected[i],
        ...(steps.windows !== undefined ? { windows: steps.windows[i] } : {}),
      })),
    } : {}),
  };
}

export async function discoverySuite(engines: Engines): Promise<object> {
  const everySample = trackedFiles('samples');
  const names = [...new Set(Object.keys(everySample).filter(f => f.includes('/')).map(f => f.slice(0, f.indexOf('/'))))];
  const workspace = (JSON.parse(everySample['samples.code-workspace']) as { folders: Folder[] }).folders;

  const samples = [];
  for (const { name, directory, ...given } of [
    ...names.map(name => ({ name, directory: `samples/${name}` })),
    { name: 'every sample in one workspace folder', directory: 'samples', ask: ['./', ...names.map(n => `${n}/`)] },
    { name: 'the workspace of samples.code-workspace', directory: 'samples', folders: workspace, ask: ['./', ...workspace.map(f => `${f.path}/`)] },
  ] as Array<{ name: string; directory: string; folders?: readonly Folder[]; ask?: readonly string[] }>) {
    const files = trackedFiles(directory);
    samples.push({ name, directory, folders: given.folders ?? DEFAULT_FOLDERS, files: Object.keys(files), ...(await discovered(engines, { files, ...given })) });
  }

  const scenarios = [];
  for (const { name, ...given } of SCENARIOS) {
    scenarios.push({ name, folders: given.folders ?? DEFAULT_FOLDERS, files: filesJson(given.files), ...(await discovered(engines, given)) });
  }

  const nodeTools = [];
  for (const { name, files } of TOOLS) {
    const below = Object.fromEntries(Object.entries(files).map(([rel, text]) => [`app/${rel}`, text]));
    nodeTools.push({
      name, files: filesJson(below),
      ...(await onBoth(engines, async engine => {
        const [project] = (await discoverIn(engine, new MemoryFs(engine, below))).projects;
        return project === undefined ? null : { adapter: project.adapter, name: project.name };
      })),
    });
  }

  const markers = [];
  const plain: Files = { 'app/package.json': '{"jest":{}}' };
  for (const name of MARKER_NAMES) {
    markers.push({
      name,
      ...(await onBoth(engines, async engine => {
        const fs = new MemoryFs(engine, plain);
        const state = await discoverIn(engine, fs);
        fs.write(`app/src/${name}`, '');
        return (await engine.discovery.refreshFile(state, fs.at(`app/src/${name}`), fs)).rediscover;
      })),
    });
  }

  return {
    about: 'The projects, test files, runnable paths and solutions of workspace folders, what a path given to resolveTarget runs, and what refreshFile answers for one changed path. samples: the files are those of the repository.',
    samples, scenarios, nodeTools, markers,
  };
}
