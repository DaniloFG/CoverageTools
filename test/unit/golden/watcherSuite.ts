import { vi } from 'vitest';
import type { Adapter, FsReader, Project } from '../../../src/adapters/types';
import type { FileCoverageData } from '../../../src/model';
import type { ParsedReport } from '../../../src/parsers/types';
import type { Settings } from '../../../src/settings';
import type { FileEvent } from '../../../src/vscode/fileEvents';
import { build } from './coverage';
import type { Folder } from './discoveryCases';
import { onBoth, portable, type Engine, type Engines } from './engine';
import { MemoryFs } from './fs';
import { APPLIED, OWNERS, PATHS, RESULTS, SEQUENCES, WITHIN, type Lines, type Owner, type Reading, type Report, type Rules, type Sequence } from './watcherCases';

const DEFAULT_FOLDERS: readonly Folder[] = [{ path: 'one' }, { path: 'two' }];
const NO_FILES: FsReader = { readText: async () => undefined, exists: async () => false, find: async () => [] };
/** Longer than anything that waits. */
const THE_END = 30_000;

const projectOf = ({ key, dir, ecosystem }: Owner): Project => ({ key, adapter: 'custom', ecosystem, dir, name: key, supportsPartial: true, meta: {} });

const filesOf = (engine: Engine, files: Lines): FileCoverageData[] =>
  Object.entries(files).map(([path, hits]) => build(engine, { path: engine.path.join(engine.places.root, ...path.split('/')), calls: hits.map(([line, h]) => ['line', line, h] as const) }));

const parsed = (engine: Engine, { files, signature = '', dropped = 0 }: Report): ParsedReport => ({ files: filesOf(engine, files), signature, dropped });

const errorOf = (engine: Engine, { type, message }: { type: string; message: string }): Error =>
  type === 'ReportParseError' ? new engine.parserTypes.ReportParseError(message) : type === 'NotCoverageReportError' ? new engine.parserTypes.NotCoverageReportError(message) : new Error(message);

/** What the store holds: the lines each project covers out of all it has, by its key, and the hits by line of every file. */
function coverageJson(engine: Engine, store: InstanceType<Engine['store']['CoverageStore']>): object {
  const hits = ({ statements }: FileCoverageData): number[][] =>
    Array.from({ length: statements.length / engine.model.STATEMENT_STRIDE }, (_, i) => [statements[i * engine.model.STATEMENT_STRIDE], statements[(i + 1) * engine.model.STATEMENT_STRIDE - 1]]);
  return {
    projects: Object.fromEntries([...store.keys()].sort().map(key => [key, [store.totalsOf(key)!.covered, store.totalsOf(key)!.total]])),
    files: Object.fromEntries(store.merged().map(({ path, parts }) => [path, hits(engine.merge.unionFiles(parts))])),
  };
}

/** Runs a sequence on a clock that stands still between its events. */
async function play(engine: Engine, { folders = DEFAULT_FOLDERS, projects = [], events }: Sequence): Promise<object> {
  const disk = new MemoryFs(engine, {});
  const at = (rel: string): string => disk.at(rel);
  const opened = folders.map(({ path, settings }, i) => ({ folder: engine.vscode.folder(at(path), i) as never, path: at(path), settings: { ...engine.settings.DEFAULT_SETTINGS, ...settings } as Settings }));
  const settingsOf = ({ fsPath }: { fsPath: string }): Settings => opened.find(o => o.path === fsPath)!.settings;
  const all = projects.map(p => projectOf({ ...p, dir: at(p.dir) }));
  let known = events.some(event => 'found' in event) ? undefined : all;
  const projectsChanged = new Set<() => void>();

  const log: object[] = [];
  const reads: object[] = [];
  const coverage: Array<{ at: number }> = [];
  const readings = new Map<string, Reading[]>();
  const writtenAt = new Map<string, number>();
  const write = (rel: string, time: number, given: readonly Reading[] = []): void => {
    disk.write(rel, '');
    writtenAt.set(at(rel), time);
    readings.set(at(rel), [...given]);
  };
  engine.vscode.disk = { kindOf: disk.kindOf, find: disk.find, writtenAt: path => writtenAt.get(path) };
  const wait = (ms: number): Promise<void> => new Promise(resolve => { setTimeout(resolve, ms); });

  vi.useFakeTimers({ now: 0, toFake: ['setTimeout', 'clearTimeout', 'Date'] });
  const timers = { set: (fn: () => void, ms: number) => setTimeout(fn, ms), clear: (handle: unknown) => clearTimeout(handle as NodeJS.Timeout) };
  const suppressions = new engine.suppression.RunSuppressions(timers);
  const store = new engine.store.CoverageStore();
  store.onDidChange(() => {
    if (coverage.at(-1)?.at === Date.now()) coverage.pop();
    coverage.push({ at: Date.now(), ...coverageJson(engine, store) });
  });
  const fileEvents = new engine.fileEvents.WorkspaceFileEvents({ settingsOf, folders: () => opened.map(o => o.folder) });
  const watcher = new engine.reportWatcher.ReportWatcher({
    store, settingsOf, folders: () => opened.map(o => o.folder), events: fileEvents, fs: NO_FILES,
    projects: () => ({
      known,
      onDidChange: listener => {
        projectsChanged.add(listener);
        return { dispose: () => { projectsChanged.delete(listener); } };
      },
    }),
    isSuppressed: key => suppressions.isSuppressed(key), isTrusted: () => false, pythonSelection: () => undefined,
    log: text => log.push({ at: Date.now(), text }),
    parser: {
      parse: async path => {
        reads.push({ at: Date.now(), path });
        const waiting = readings.get(path) ?? [];
        if (waiting.length === 0) throw new Error('Nothing is said about reading it');
        const { takes, ...reading } = waiting.length > 1 ? waiting.shift()! : waiting[0];
        if (takes !== undefined) await wait(takes);
        if ('error' in reading) throw errorOf(engine, reading.error);
        return parsed(engine, reading);
      },
    },
  });
  fileEvents.start();

  /** The run as the engine makes it, of a project whose tool takes this long and writes this report. */
  const run = (project: Project, kind: 'full' | 'partial', given: Report, ms: number): Promise<unknown> => {
    const adapter = { plan: async (_project, _target, { tmpDir }) => ({ steps: [{ command: 'test', args: [], cwd: project.dir }], reportSearchDir: tmpDir, hint: '' }) } as Pick<Adapter, 'plan'> as Adapter;
    engine.world.start = async () => {
      await wait(ms);
      engine.world.files.set(engine.path.join(engine.places.tmp, 'lcov.info'), { mtimeMs: 0, size: 1 });
      return { code: 0 };
    };
    return engine.runProject.runProject(project, kind === 'full' ? { kind } : { kind, paths: [project.dir] }, {
      adapters: new Map([[project.adapter, adapter]]), store, fs: NO_FILES, settings: engine.settings.DEFAULT_SETTINGS, roots: [], c8Bin: engine.places.c8, output: () => undefined,
      parser: { parse: async () => parsed(engine, given) } as never, suppress: key => suppressions.suppress(key),
    }, new AbortController().signal);
  };

  const ended: Array<Promise<unknown>> = [];
  try {
    for (const event of events) {
      await vi.advanceTimersByTimeAsync(event.at - Date.now());
      if ('written' in event) {
        write(event.written, event.at, event.reads);
        engine.vscode.fire('create', at(event.written));
      } else if ('folder' in event) {
        for (const [path, { written, reads: given }] of Object.entries(event.holding)) write(path, written, given);
        engine.vscode.fire('create', at(event.folder));
      } else if ('deleted' in event) {
        disk.remove(event.deleted);
        engine.vscode.fire('delete', at(event.deleted));
      } else if ('run' in event) {
        ended.push(run(all.find(p => p.key === event.run)!, event.target, event.report, event.until - event.at));
        await vi.advanceTimersByTimeAsync(0);
      } else if ('found' in event) {
        known = all.filter(p => event.found.includes(p.key));
        for (const tell of projectsChanged) tell();
      } else if ('cleared' in event) {
        store.clear();
      } else {
        watcher.dispose();
      }
    }
    await vi.advanceTimersByTimeAsync(THE_END);
    for (const outcome of await Promise.all(ended)) if ((outcome as { status: string }).status !== 'ok') throw new Error(`A run ended in ${JSON.stringify(outcome)}`);
    if (vi.getTimerCount() > 0) throw new Error('A timer is left');
  } finally {
    watcher.dispose();
    fileEvents.dispose();
    suppressions.dispose();
    vi.useRealTimers();
  }
  return portable({ reads, log, coverage }, engine);
}

function eventOf(engine: Engine, folders: readonly Folder[], path: string): object | null {
  const seen: FileEvent[] = [];
  const events = new engine.fileEvents.WorkspaceFileEvents({
    settingsOf: ({ fsPath }) => ({ ...engine.settings.DEFAULT_SETTINGS, ...folders.find(f => f.path === fsPath)!.settings }),
    folders: () => folders.map((f, i) => engine.vscode.folder(f.path, i) as never),
  });
  events.onDidFileEvent(e => seen.push(e));
  events.start();
  engine.vscode.fire('create', path);
  events.dispose();
  if (seen.length > 1) throw new Error('One event came more than once');
  return seen.length === 0 ? null : { folder: seen[0].folder, relativePath: seen[0].rel, name: seen[0].name };
}

export async function watcherSuite(engines: Engines): Promise<object> {
  const by = (rules: Rules): Engine => (rules === 'windows' ? engines.windows : engines.posix);
  const paths = [];
  for (const { rules, folders, paths: asked } of PATHS) {
    for (const path of asked) paths.push({ name: path, rules, folders, expected: await by(rules).run(() => eventOf(by(rules), folders, path)) });
  }
  const applied = [];
  for (const { name, ...report } of APPLIED) {
    applied.push({
      name, ...report,
      ...(await onBoth(engines, async engine => {
        const log: string[] = [];
        const reportPath = engine.path.join(engine.places.root, 'coverage', 'lcov.info');
        const replaced: string[] = [];
        const given = parsed(engine, report);
        const result = await engine.apply.applyReport({ replace: key => { replaced.push(key); } }, 'key', given, reportPath, text => log.push(text));
        if (result !== (replaced.length === 1)) throw new Error('Said to be applied but not stored, or the other way round');
        return portable({ applied: result, log }, engine);
      })),
    });
  }
  const sequences = [];
  for (const sequence of SEQUENCES) {
    const { name, folders = DEFAULT_FOLDERS, projects = [], events } = sequence;
    sequences.push({ name, folders, projects, events, ...(await onBoth(engines, engine => play(engine, sequence))) });
  }
  return {
    about: 'Whose the reports that others write are, and what becomes of them. sequences: `at` and `until` are milliseconds on a clock that starts at 0; what is read, logged and stored, and when.',
    within: WITHIN.map(([rules, directory, path]) => ({ name: `${path} in ${directory}`, rules, directory, path, expected: by(rules).attribution.isWithin(directory, path) })),
    owners: OWNERS.map(({ name, rules, report, format, projects }) => ({
      name, rules, report, format, projects, expected: by(rules).attribution.ownersOf(report, projects.map(projectOf), by(rules).path, format).map(p => p.key),
    })),
    resultsRoots: RESULTS.map(([rules, report]) => ({ name: report, rules, expected: by(rules).attribution.resultsRootOf(report) })),
    unownedKeys: ([['posix', '/w/TestResults/g/coverage.cobertura.xml', 'A|B'], ['posix', '/w/coverage/lcov.info', ''], ['windows', 'C:\\w\\TestResults\\g\\coverage.cobertura.xml', 'A']] as const)
      .map(([rules, report, signature]) => ({ name: report, rules, signature, expected: by(rules).attribution.unownedKey(report, signature) })),
    paths,
    applied,
    sequences,
  };
}
