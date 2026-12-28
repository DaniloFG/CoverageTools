import nodePath from 'node:path';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import type { Project } from '../../../src/adapters/types';
import { FileBuilder } from '../../../src/model';
import { NotCoverageReportError, ReportParseError, type ParsedReport } from '../../../src/parsers/types';
import { DEFAULT_SETTINGS, type Settings } from '../../../src/settings';
import { CoverageStore } from '../../../src/store';
import { nativePath as n } from '../helpers';

interface FakeUri { scheme: string; fsPath: string }
interface FakeWatcher { pattern: { base: { uri: FakeUri }; pattern: string }; create?: (u: FakeUri) => void; change?: (u: FakeUri) => void }

const h = vi.hoisted(() => ({
  watchers: [] as FakeWatcher[],
  /** Directory → the files `findFiles` returns under it. */
  dirs: new Map<string, string[]>(),
  /** File → its modification time. */
  mtimes: new Map<string, number>(),
  finds: [] as Array<{ base: string; pattern: string; maxResults: number | undefined }>,
  stats: [] as string[],
  foldersChanged: new Set<() => void>(),
}));

vi.mock('vscode', () => {
  const disposable = { dispose() {} };
  return {
    Uri: { file: (p: string) => ({ scheme: 'file', fsPath: p }) },
    FileType: { File: 1, Directory: 2 },
    RelativePattern: class {
      constructor(public base: unknown, public pattern: string) {}
    },
    workspace: {
      workspaceFolders: undefined,
      fs: {
        stat: async (u: FakeUri) => {
          h.stats.push(u.fsPath);
          if (h.dirs.has(u.fsPath)) return { type: 2, mtime: 0 };
          const mtime = h.mtimes.get(u.fsPath);
          if (mtime !== undefined) return { type: 1, mtime };
          throw new Error('ENOENT');
        },
      },
      findFiles: async (pattern: { base: FakeUri; pattern: string }, _exclude: unknown, maxResults?: number) => {
        h.finds.push({ base: pattern.base.fsPath, pattern: pattern.pattern, maxResults });
        return (h.dirs.get(pattern.base.fsPath) ?? []).slice(0, maxResults).map(p => ({ scheme: 'file', fsPath: p }));
      },
      onDidChangeConfiguration: () => disposable,
      onDidChangeWorkspaceFolders: (fn: () => void) => {
        h.foldersChanged.add(fn);
        return { dispose: () => { h.foldersChanged.delete(fn); } };
      },
      createFileSystemWatcher: (pattern: FakeWatcher['pattern']) => {
        const w: FakeWatcher = { pattern };
        h.watchers.push(w);
        return {
          onDidCreate: (fn: (u: FakeUri) => void) => { w.create = fn; return disposable; },
          onDidChange: (fn: (u: FakeUri) => void) => { w.change = fn; return disposable; },
          onDidDelete: () => disposable,
          dispose() {},
        };
      },
    },
  };
});

/** What converts a coverage.py data file ends well at once. */
vi.mock('../../../src/runner/exec', async original => ({ ...(await original<object>()), exec: async () => ({ code: 0 }) }));

const { ReportWatcher } = await import('../../../src/vscode/reportWatcher');
const { WorkspaceFileEvents } = await import('../../../src/vscode/fileEvents');

const folder = (p: string, index: number) => ({ uri: { scheme: 'file', fsPath: p }, name: nodePath.basename(p), index });
const FOLDERS = [folder(n('/w/one'), 0), folder(n('/w/two'), 1)];

function report(path: string): ParsedReport {
  const b = new FileBuilder(path);
  b.addLine(1, 1);
  return { files: [b.build()], signature: '', dropped: 0 };
}

let store: CoverageStore;
let logs: string[];
let parse: ReturnType<typeof vi.fn<(reportPath: string, roots: readonly string[]) => Promise<ParsedReport>>>;
/** The projects that are known; undefined while the first search is under way. */
let projects: Project[] | undefined;
let projectsChanged: Set<() => void>;
let folders: typeof FOLDERS;
let settings: Settings;
let isTrusted: boolean;
let suppressed: Set<string>;
let watcher: InstanceType<typeof ReportWatcher>;
let events: InstanceType<typeof WorkspaceFileEvents>;

beforeEach(() => {
  vi.useFakeTimers();
  h.watchers.length = 0;
  h.dirs.clear();
  h.mtimes.clear();
  h.finds.length = 0;
  h.stats.length = 0;
  h.foldersChanged.clear();
  folders = FOLDERS;
  settings = DEFAULT_SETTINGS;
  events = new WorkspaceFileEvents({ settingsOf: () => settings, folders: () => folders as never });
  store = new CoverageStore();
  logs = [];
  projects = [];
  projectsChanged = new Set();
  isTrusted = false;
  suppressed = new Set();
  parse = vi.fn(async () => report(n('/w/one/a.js')));
  watcher = new ReportWatcher({
    store,
    parser: { parse },
    settingsOf: () => settings,
    projects: () => ({
      known: projects,
      onDidChange: listener => {
        projectsChanged.add(listener);
        return { dispose: () => { projectsChanged.delete(listener); } };
      },
    }),
    isSuppressed: key => suppressed.has(key),
    isTrusted: () => isTrusted,
    pythonSelection: () => undefined,
    fs: { readText: async () => undefined, exists: async () => false, find: async () => [] },
    log: msg => logs.push(msg),
    events,
    folders: () => folders as never,
  });
  events.start();
});

afterEach(() => {
  watcher.dispose();
  events.dispose();
  vi.useRealTimers();
});

/** A file event from the watcher of the folder that holds `path` (or of the first folder). */
function fire(path: string): void {
  fireCreate(path);
}

function fireCreate(path: string): void {
  const w = h.watchers.find(x => path.startsWith(`${x.pattern.base.uri.fsPath}${nodePath.sep}`)) ?? h.watchers[0];
  w.create?.({ scheme: 'file', fsPath: path });
}

/** A search ends with these projects. */
function found(...now: Project[]): void {
  projects = now;
  for (const tell of projectsChanged) tell();
}

/** A file written now (its modification time). */
function written(path: string, ageMs = 0): string {
  h.mtimes.set(path, Date.now() - ageMs);
  return path;
}

test('one watcher per folder is created, and nothing is read', () => {
  expect(h.watchers.map(w => [w.pattern.base.uri.fsPath, w.pattern.pattern])).toEqual([[n('/w/one'), '**/*'], [n('/w/two'), '**/*']]);
  expect(parse).not.toHaveBeenCalled();
  expect(vi.getTimerCount()).toBe(0);
});

test('a file that is not a coverage report is dropped silently', async () => {
  parse.mockRejectedValue(new NotCoverageReportError('not a report'));
  fire(n('/w/one/coverage.xml'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse).toHaveBeenCalledTimes(1);
  expect(logs).toEqual([]);
  expect(store.keys()).toEqual([]);
});

test('an unreadable report is logged and tried once more after 1 s', async () => {
  parse.mockRejectedValue(new ReportParseError('unexpected end'));
  fire(n('/w/one/coverage/lcov.info'));
  await vi.advanceTimersByTimeAsync(750);
  expect(parse).toHaveBeenCalledTimes(1);
  await vi.advanceTimersByTimeAsync(1_000);
  expect(parse).toHaveBeenCalledTimes(2);
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse).toHaveBeenCalledTimes(2);
  expect(logs).toEqual([
    `Could not read the coverage report ${n('/w/one/coverage/lcov.info')} yet: unexpected end`,
    `Could not read the coverage report ${n('/w/one/coverage/lcov.info')} yet: unexpected end`,
  ]);
});

test('any other error is logged once and the report dropped', async () => {
  parse.mockRejectedValue(new Error('worker crashed'));
  fire(n('/w/one/coverage/lcov.info'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse).toHaveBeenCalledTimes(1);
  expect(logs).toEqual([`Could not load the coverage report ${n('/w/one/coverage/lcov.info')}: worker crashed`]);
});

test('a .coverage file in an untrusted workspace is skipped with a log line and nothing is run', async () => {
  fire(n('/w/one/.coverage'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse).not.toHaveBeenCalled();
  expect(logs).toHaveLength(1);
  expect(logs[0].startsWith(`Skipped ${n('/w/one/.coverage')}: the workspace is not trusted`)).toBe(true);
});

test('a path outside every workspace folder, or excluded, is ignored', async () => {
  fire(n('/elsewhere/coverage/lcov.info'));
  fire(n('/w/one/node_modules/pkg/coverage/lcov.info'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse).not.toHaveBeenCalled();
  expect(vi.getTimerCount()).toBe(0);
});

test('reports of two result folders under one TestResults with one signature share one store key', async () => {
  parse.mockResolvedValue({ ...report(n('/w/one/api/A.cs')), signature: 'Api' });
  fire(n('/w/one/api/TestResults/1111/coverage.cobertura.xml'));
  fire(n('/w/one/api/TestResults/2222/coverage.cobertura.xml'));
  await vi.advanceTimersByTimeAsync(750);
  expect(parse.mock.calls.map(c => c[0])).toEqual([
    n('/w/one/api/TestResults/1111/coverage.cobertura.xml'), n('/w/one/api/TestResults/2222/coverage.cobertura.xml')]);
  expect(store.keys()).toEqual([`unowned:${n(n('/w/one/api/TestResults'))}#Api`]);
});

test('two unowned projects writing into one TestResults within one window are both ingested', async () => {
  parse.mockImplementation(async p => ({ ...report(n(p.includes('1111') ? '/w/one/api/A.cs' : '/w/one/web/B.cs')), signature: p.includes('1111') ? 'Api' : 'Web' }));
  fire(n('/w/one/TestResults/1111/coverage.cobertura.xml'));
  fire(n('/w/one/TestResults/2222/coverage.cobertura.xml'));
  await vi.advanceTimersByTimeAsync(750);
  expect(store.keys().sort()).toEqual([`unowned:${n('/w/one/TestResults')}#Api`, `unowned:${n('/w/one/TestResults')}#Web`]);
});

test('a report whose paths are all unresolvable keeps the earlier coverage and says why', async () => {
  fire(n('/w/one/coverage/lcov.info'));
  await vi.advanceTimersByTimeAsync(750);
  expect(store.merged()).toHaveLength(1);
  parse.mockResolvedValue({ files: [], signature: '', dropped: 4 });
  fire(n('/w/one/coverage/lcov.info'));
  await vi.advanceTimersByTimeAsync(750);
  expect(store.merged()).toHaveLength(1);
  expect(logs.filter(l => l.includes('4 file(s)'))).toHaveLength(1);
});

/** Projects that share the folder `/w/one`. */
const sharing = (file: string, ecosystem: Project['ecosystem']): Project => ({
  key: `project:${n('/w/one/' + file)}`, adapter: 'custom', ecosystem, dir: n('/w/one'), definingFile: n('/w/one/' + file), name: file, supportsPartial: false, meta: {},
});
const NET = sharing('Api.csproj', 'dotnet');
const NODE = sharing('package.json', 'node');
const PYTHON = sharing('pyproject.toml', 'python');

test.each([
  ['TestResults/1/coverage.cobertura.xml', NET], ['coverage/coverage-final.json', NODE], ['coverage/lcov.info', NODE], ['coverage/cobertura-coverage.xml', NODE], ['coverage.xml', PYTHON], ['coverage.lcov', PYTHON],
])('with projects of three ecosystems at one root, %s is left alone only while its own project is run, and then takes the place of what that run gave', async (file, owner) => {
  projects = [NET, NODE, PYTHON];
  store.replace(owner.key, report(n('/w/one/a.js')).files);
  suppressed.add(owner.key);
  fire(n(`/w/one/${file}`));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse).not.toHaveBeenCalled();
  suppressed = new Set(projects.map(p => p.key).filter(key => key !== owner.key));
  fire(n(`/w/one/${file}`));
  await vi.advanceTimersByTimeAsync(750);
  expect(parse).toHaveBeenCalledTimes(1);
  expect(store.keys()).toEqual([owner.key]);
});

test.each([
  ['Jest with three reporters', ['coverage/coverage-final.json', 'coverage/lcov.info', 'coverage/cobertura-coverage.xml'], ['coverage/coverage-final.json']],
  ['pytest with an XML report', ['.coverage', 'coverage.xml'], ['coverage.xml']],
  ['Jest and pytest, both with a Cobertura report', ['coverage/cobertura-coverage.xml', 'coverage.xml'], ['coverage/cobertura-coverage.xml', 'coverage.xml']],
])('Node and Python projects at one root, %s: one report of each project is read', async (_what, writtenNow, read) => {
  projects = [NODE, PYTHON];
  for (const file of writtenNow) fire(n(`/w/one/${file}`));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(logs).toEqual(read.map(file => `Loaded ${n(`/w/one/${file}`)} (1 file(s)).`));
});

test('a report takes the place of the earlier one of its project when other projects come to the root or leave it', async () => {
  for (const found of [[PYTHON], [NODE, PYTHON], [PYTHON, NODE], [NET, NODE, PYTHON], [PYTHON]]) {
    projects = found;
    fire(n('/w/one/coverage.xml'));
    await vi.advanceTimersByTimeAsync(750);
    expect(store.keys(), found.map(p => p.name).join()).toEqual([PYTHON.key]);
  }
});

test('a report inside a discovered project is stored under its key, and ignored while the project is suppressed', async () => {
  projects = [{
    key: `project:${n(n('/w/one/web/package.json'))}`, adapter: 'jest', ecosystem: 'node', dir: n('/w/one/web'),
    definingFile: n('/w/one/web/package.json'), name: 'web', supportsPartial: true, meta: {},
  }];
  suppressed.add(`project:${n(n('/w/one/web/package.json'))}`);
  fire(n('/w/one/web/coverage/lcov.info'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse).not.toHaveBeenCalled();
  suppressed.clear();
  fire(n('/w/one/web/coverage/lcov.info'));
  await vi.advanceTimersByTimeAsync(750);
  expect(parse).toHaveBeenCalledTimes(1);
  expect(store.keys()).toEqual([`project:${n(n('/w/one/web/package.json'))}`]);
  expect(logs).toEqual([`Loaded ${n('/w/one/web/coverage/lcov.info')} (1 file(s)).`]);
});

test.each([
  ['a name that no tool of theirs gives', 'coverage.xml', [NODE, NET]],
  ['two .NET projects', 'TestResults/1/coverage.cobertura.xml', [NET, sharing('Web.csproj', 'dotnet')]],
])('a report that may be of either of two projects at one root (%s) is ignored while the extension runs one of them', async (_why, file, either) => {
  projects = [...either];
  for (const project of projects) {
    suppressed.add(project.key);
    fire(n(`/w/one/${file}`));
    await vi.advanceTimersByTimeAsync(5_000);
    expect(parse, project.name).not.toHaveBeenCalled();
    suppressed.clear();
  }
  fire(n(`/w/one/${file}`));
  await vi.advanceTimersByTimeAsync(750);
  expect(parse).toHaveBeenCalledTimes(1);
  expect(store.keys()).toEqual([`${either[0].key}#cobertura`]);
});

test('a file that matches no report glob is not read; a created extension-less path costs one stat and no search', async () => {
  fire(n('/w/one/src/a.js'));
  fire(n('/w/one/README'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse).not.toHaveBeenCalled();
  expect(h.stats).toEqual([n('/w/one/README')]);
  expect(h.finds).toEqual([]);
});

test('a folder created with reports already inside is searched for report names only, and its reports are loaded', async () => {
  h.dirs.set(n('/w/one/coverage'), [written(n('/w/one/coverage/lcov.info')), written(n('/w/one/coverage/lcov-report/index.html'))]);
  fire(n('/w/one/coverage'));
  await vi.advanceTimersByTimeAsync(1_500);
  expect(parse.mock.calls.map(c => c[0])).toEqual([n('/w/one/coverage/lcov.info')]);
  expect(logs).toEqual([`Loaded ${n('/w/one/coverage/lcov.info')} (1 file(s)).`]);
  expect(h.finds).toHaveLength(1);
  expect(h.finds[0].base).toBe(n('/w/one/coverage'));
  expect(h.finds[0].maxResults).toBe(200);
  expect(h.finds[0].pattern).not.toContain('**/*}');
  expect(h.finds[0].pattern).toContain('lcov.info');
});

test('folders created in one burst are searched once, from the outermost', async () => {
  h.dirs.set(n('/w/one/out'), [written(n('/w/one/out/coverage/lcov.info'))]);
  h.dirs.set(n('/w/one/out/coverage'), [written(n('/w/one/out/coverage/lcov.info'))]);
  fire(n('/w/one/out'));
  fire(n('/w/one/out/coverage'));
  await vi.advanceTimersByTimeAsync(1_500);
  expect(h.finds.map(f => f.base)).toEqual([n('/w/one/out')]);
  expect(h.stats.filter(p => !p.endsWith('.info'))).toEqual([n('/w/one/out')]);
  expect(parse).toHaveBeenCalledTimes(1);
});

test('a folder moved in with old reports does not load them', async () => {
  h.dirs.set(n('/w/one/moved'), [written(n('/w/one/moved/coverage/lcov.info'), 5 * 60_000)]);
  fire(n('/w/one/moved'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(h.finds).toHaveLength(1);
  expect(parse).not.toHaveBeenCalled();
});

test('a folder created in an excluded path or under .git is neither stat\'ed nor searched', async () => {
  for (const p of [n('/w/one/node_modules/pkg/coverage'), n('/w/one/.git/refs/heads/x'), n('/w/one/.git/FETCH_HEAD'), n('/w/one/sub/.git/objects/ab')]) {
    h.dirs.set(p, [written(nodePath.join(p, 'lcov.info'))]);
    fire(p);
  }
  await vi.advanceTimersByTimeAsync(5_000);
  expect(h.stats).toEqual([]);
  expect(h.finds).toEqual([]);
  expect(parse).not.toHaveBeenCalled();
  expect(vi.getTimerCount()).toBe(0);
});

test('a fresh report is found among many old ones: the recency filter comes before the cap', async () => {
  const old = Array.from({ length: 60 }, (_, i) => written(n(`/w/one/cov/old${i}/coverage/lcov.info`), 5 * 60_000));
  h.dirs.set(n('/w/one/cov'), [...old, written(n('/w/one/cov/fresh/coverage/lcov.info'))]);
  fire(n('/w/one/cov'));
  await vi.advanceTimersByTimeAsync(1_500);
  expect(parse.mock.calls.map(c => c[0])).toEqual([n('/w/one/cov/fresh/coverage/lcov.info')]);
});

test('a created folder whose name has a dot is searched like any other', async () => {
  h.dirs.set(n('/w/one/my.results'), [written(n('/w/one/my.results/coverage/lcov.info'))]);
  fire(n('/w/one/my.results'));
  fire(n('/w/one/src/a.ts'));
  await vi.advanceTimersByTimeAsync(1_500);
  expect(h.finds.map(f => f.base)).toEqual([n('/w/one/my.results')]);
  expect(parse).toHaveBeenCalledTimes(1);
});

test('a long stream of created paths is bounded: at most 200 are looked at', async () => {
  for (let i = 0; i < 3_000; i++) fire(n(`/w/one/gen/d${i}`));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(h.stats.length).toBeLessThanOrEqual(200);
});

const WEB: Project = {
  key: 'project:web', adapter: 'jest', ecosystem: 'node', dir: n('/w/one/web'), definingFile: n('/w/one/web/package.json'), name: 'web', supportsPartial: true, meta: {},
};
const WEB_LCOV = n('/w/one/web/coverage/lcov.info');

test('a report written during the first search waits for it, without a timer, and is of its project', async () => {
  projects = undefined;
  fire(WEB_LCOV);
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse).not.toHaveBeenCalled();
  expect(vi.getTimerCount()).toBe(0);
  found(WEB);
  await vi.advanceTimersByTimeAsync(749);
  expect(parse).not.toHaveBeenCalled();
  await vi.advanceTimersByTimeAsync(1);
  expect(store.keys()).toEqual([WEB.key]);
});

test('of what a project wrote during the first search, the last report counts, as if the project had been known', async () => {
  const covering = (...hits: number[]): ParsedReport => {
    const b = new FileBuilder(n('/w/one/web/a.js'));
    hits.forEach((h, i) => b.addLine(i + 1, h));
    return { files: [b.build()], signature: '', dropped: 0 };
  };
  parse.mockImplementation(async path => (path === WEB_LCOV ? covering(1, 0, 0, 0) : covering(1, 1, 1, 1)));
  projects = undefined;
  fire(n('/w/one/web/coverage/coverage-final.json'));
  await vi.advanceTimersByTimeAsync(3_000);
  fire(WEB_LCOV);
  found(WEB);
  await vi.advanceTimersByTimeAsync(5_000);
  expect(store.totalsOf(WEB.key)).toEqual({ covered: 1, total: 4 });
});

test('a report read before its project was found is that of the project from then on', async () => {
  fire(WEB_LCOV);
  await vi.advanceTimersByTimeAsync(750);
  expect(store.keys()).toEqual([`unowned:${n('/w/one/web/coverage')}#`]);
  found(WEB);
  expect(store.keys()).toEqual([WEB.key]);
  fire(WEB_LCOV);
  await vi.advanceTimersByTimeAsync(750);
  expect(store.keys()).toEqual([WEB.key]);
});

test('and also when it is found while the coverage of the report is being stored', async () => {
  store.onDidChange(() => {
    if (projects?.length === 0) found(WEB);
  });
  fire(WEB_LCOV);
  await vi.advanceTimersByTimeAsync(750);
  expect(store.keys()).toEqual([WEB.key]);
});

test('so is what a .coverage file gave', async () => {
  isTrusted = true;
  fire(n('/w/one/api/.coverage'));
  await vi.advanceTimersByTimeAsync(750);
  await vi.waitFor(() => expect(logs).toEqual([`Loaded ${n('/w/one/api/.coverage')} (converted with coverage.py).`]));
  expect(store.keys()).toEqual([`unowned:${n('/w/one/api')}#`]);
  const api: Project = { ...WEB, key: 'project:api', adapter: 'python', ecosystem: 'python', dir: n('/w/one/api') };
  found(api);
  expect(store.keys()).toEqual([api.key]);
});

test('what waits for the first search is read only if the folders and settings of then ask for it', async () => {
  projects = undefined;
  const kept = n('/w/two/coverage/lcov.info');
  for (const path of [n('/w/one/coverage/lcov.info'), n('/w/two/out/coverage/lcov.info'), kept]) fire(path);
  folders = [FOLDERS[1]];
  settings = { ...DEFAULT_SETTINGS, exclude: ['out/**'] };
  for (const tell of h.foldersChanged) tell();
  found();
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse.mock.calls.map(c => c[0])).toEqual([kept]);
});

test('nothing that waits for the first search outlives the watcher', async () => {
  projects = undefined;
  fire(WEB_LCOV);
  watcher.dispose();
  expect(projectsChanged.size).toBe(0);
  found(WEB);
  await vi.advanceTimersByTimeAsync(5_000);
  expect(parse).not.toHaveBeenCalled();
});
