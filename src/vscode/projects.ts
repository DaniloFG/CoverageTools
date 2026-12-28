import * as vscode from 'vscode';
import type { Adapter, FsReader, Project } from '../adapters/types';
import { discover, isKnown, MARKER_FILE, refreshFile, type DiscoveryState, type TestFileCache } from '../discovery';
import type { Settings } from '../settings';
import { isWithin } from '../watcher/attribution';
import { mayBeFolder, type FileEvent, type FileEventSource } from './fileEvents';
import type { VSCodeFsReader } from './fsReader';

/** Quiet time after the last change that can add or remove a project before discovery runs again. */
const REDISCOVER_DEBOUNCE_MS = 750;
/** Files that may be test files (Node, .NET, Python), re-evaluated one by one with `refreshFile`. */
const CANDIDATE = /\.(?:cs|py|jsx?|tsx?|[cm][jt]s)$/i;
const CSHARP = /\.cs$/i;
const NODE_SOURCE = /\.(?:jsx?|tsx?|[cm][jt]s)$/i;
const PYTHON_TEST = /^(?:test_.*|.*_test)\.py$/;
/** More paths than this waiting for `refreshFile`: one new discovery instead. */
const MAX_PENDING = 200;
/**
 * More created paths than this waiting for the disk to tell what they are: one new discovery instead, once the burst is
 * over. A question is one `stat`, far less than a search, so there may be many; with this many open the disk does not keep up.
 */
const MAX_ASKED = 1_000;
/** Node and Python adapters decide by name alone; this reader makes sure that asking them reads nothing. */
const NO_FS: FsReader = { readText: async () => undefined, exists: async () => false, find: async () => [] };
const DISCOVERY_SETTINGS = ['coverageTools.exclude', 'coverageTools.nestedProjects', 'coverageTools.commands'];

export interface ProjectDiscoveryDeps {
  /**
   * A new reader for each discovery pass and each refresh: adapters cache imported files per reader
   * object, so a reader kept for the whole session would serve files the user has edited since.
   */
  makeFs(): VSCodeFsReader;
  adapters: readonly Adapter[];
  settingsOf(scope: vscode.Uri): Settings;
  log(msg: string): void;
  /**
   * Every file event seen, for the trace log level (tests use it to know the watcher is live). The
   * message is built only when the callee asks for it.
   */
  trace?(msg: () => string): void;
  /** The workspace's file events (one watcher per folder, shared with the report watcher). */
  events: FileEventSource;
  /** A new state: after each discovery and after a refresh that changed something. */
  onState(state: DiscoveryState): void;
}

export interface KnownProjects {
  /** Undefined until the first discovery has ended; none when it failed. */
  readonly known: readonly Project[] | undefined;
  /** Called when `known` may be another one. */
  onDidChange(listener: () => void): vscode.Disposable;
}

/**
 * Keeps the discovered projects up to date, in the background: a first discovery when `start` is
 * called (after activation), a new one (debounced) when a marker file, the workspace folders or a
 * discovery setting change, and a `refreshFile` for a test file created, changed or deleted inside a
 * project. Events are sorted out with no file access. What was created or changed is re-evaluated by
 * its name: a path that a containing project could take as a test file (any `.cs` file of a .NET test
 * project, a name a Node or Python adapter accepts) or a Python test name anywhere; while a discovery
 * runs, any source file, as it may find a project there. What was deleted, whatever its name, only
 * when it is known (see `isKnown`), and before what was created. A created path that may be a folder
 * (moved in) is the one thing the disk is asked about, and only a folder is re-evaluated. A burst of
 * more than MAX_PENDING such paths, or of more than MAX_ASKED questions, becomes one discovery. The
 * only timer is the debounce.
 */
export class ProjectDiscovery {
  private state: DiscoveryState | undefined;
  readonly ready: Promise<void>;
  private resolveReady!: () => void;
  private readonly subscriptions: vscode.Disposable[] = [];
  private timer: ReturnType<typeof setTimeout> | undefined;
  private running = false;
  private rerun = false;
  private refreshing = false;
  /** Whether the discovery that is due waits for the end of a burst: each created path that may be a folder puts it off. */
  private burst = false;
  /** How many times a discovery was asked for, for a late answer about a created path to be told from one that still counts. */
  private scheduled = 0;
  /** How many created paths wait for the disk to tell what they are. */
  private asking = 0;
  /** Paths to re-evaluate, with the event that brought each (its one stat is shared with the report watcher). */
  private readonly pending = new Map<string, FileEvent | undefined>();
  /** Deleted paths, to be looked up in what is known once nothing is being evaluated. */
  private readonly deleted = new Set<string>();
  private readonly cache: TestFileCache = new Map();
  private readonly listeners = new Set<() => void>();
  private started = false;
  /** Whether a discovery has ended, however it ended. */
  private ended = false;
  private disposed = false;

  constructor(private readonly deps: ProjectDiscoveryDeps) {
    this.ready = new Promise(resolve => { this.resolveReady = resolve; });
  }

  get current(): DiscoveryState | undefined {
    return this.state;
  }

  projects(): KnownProjects {
    return {
      known: this.state?.projects ?? (this.ended ? [] : undefined),
      onDidChange: listener => {
        this.listeners.add(listener);
        return { dispose: () => { this.listeners.delete(listener); } };
      },
    };
  }

  /** Starts listening and runs the first discovery. */
  start(): void {
    if (this.started || this.disposed) return;
    this.started = true;
    this.subscriptions.push(
      vscode.workspace.onDidChangeConfiguration(e => {
        if (DISCOVERY_SETTINGS.some(s => e.affectsConfiguration(s))) this.schedule();
      }),
      vscode.workspace.onDidChangeWorkspaceFolders(() => this.schedule()),
      this.deps.events.onDidFileEvent(e => this.onEvent(e)),
    );
    void this.discoverNow();
  }

  dispose(): void {
    this.disposed = true;
    if (this.timer !== undefined) clearTimeout(this.timer);
    this.timer = undefined;
    for (const d of this.subscriptions) d.dispose();
    this.pending.clear();
    this.deleted.clear();
    this.listeners.clear();
    this.resolveReady();
  }

  private know(state: DiscoveryState): void {
    this.state = state;
    this.tell();
    this.deps.onState(state);
  }

  private tell(): void {
    for (const listener of [...this.listeners]) listener();
  }

  private schedule(burst = false): void {
    if (this.disposed) return;
    this.burst = burst;
    this.scheduled++;
    if (this.timer !== undefined) clearTimeout(this.timer);
    this.timer = setTimeout(() => {
      this.timer = undefined;
      this.burst = false;
      void this.discoverNow();
    }, REDISCOVER_DEBOUNCE_MS);
  }

  /** Whether a discovery is due that will see what changes now, too. One that waits for the end of a burst may be far off. */
  private get isDue(): boolean {
    return this.timer !== undefined && !this.burst;
  }

  private async discoverNow(): Promise<void> {
    if (this.running) {
      this.rerun = true;
      return;
    }
    this.running = true;
    try {
      do {
        this.rerun = false;
        const folders = (vscode.workspace.workspaceFolders ?? []).filter(f => f.uri.scheme === 'file').map(f => f.uri.fsPath);
        const settings = new Map(folders.map(f => [f, this.deps.settingsOf(vscode.Uri.file(f))]));
        const settingsOf = (f: string): Settings => settings.get(f) ?? this.deps.settingsOf(vscode.Uri.file(f));
        let state: DiscoveryState | undefined;
        try {
          // A fresh reader per pass (see `makeFs`).
          const fs = this.deps.makeFs();
          state = await discover(folders, fs, settingsOf, this.deps.adapters, { statMtime: p => fs.statMtime(p), testFileCache: this.cache });
        } catch (e) {
          this.deps.log(`Project discovery failed: ${e instanceof Error ? e.message : String(e)}`);
        }
        if (this.disposed) return;
        if (state !== undefined) {
          this.know(state);
          this.deps.log(`Discovery finished: ${state.projects.length} project(s).`);
        }
      } while (this.rerun && !this.disposed);
    } finally {
      this.running = false;
      if (!this.ended) {
        this.ended = true;
        if (this.state === undefined) this.tell();
      }
      this.resolveReady();
    }
    void this.drainRefreshes();
  }

  /** Excluded paths and `.git` never get here (see `WorkspaceFileEvents`). */
  private onEvent(e: FileEvent): void {
    if (this.disposed) return;
    this.deps.trace?.(() => `File event (${e.kind}): ${e.path}`);
    const { name, path: p } = e;
    if (MARKER_FILE.test(name)) {
      this.schedule();
      return;
    }
    if (this.isDue) return;
    if (e.kind === 'delete') {
      if (e.rel === '') return;
      this.deleted.add(p);
      void this.drainRefreshes();
      return;
    }
    if (PYTHON_TEST.test(name)) {
      this.enqueue(p, e);
      return;
    }
    // What may be a directory was perhaps moved in; directories do not "change".
    if (e.kind === 'create' && e.rel !== '' && mayBeFolder(name)) {
      void this.ask(e);
      return;
    }
    if (!CANDIDATE.test(name)) return;
    const state = this.state;
    if (state === undefined || this.running) {
      this.enqueue(p, e); // Sorted out once the discovery has finished, which may find its project for the first time.
      return;
    }
    for (const project of state.projects) {
      if (!project.supportsPartial || !isWithin(project.dir, p)) continue;
      if (project.ecosystem === 'dotnet') {
        // Content decides for .NET (test attributes): any C# file of a test project.
        if (CSHARP.test(name)) return this.enqueue(p, e);
      } else if (project.ecosystem === 'node' && NODE_SOURCE.test(name)) {
        const adapter = this.deps.adapters.find(a => a.id === project.adapter);
        void adapter?.isTestFile(project, p, NO_FS).then(isTest => { if (isTest) this.enqueue(p, e); }, () => undefined);
      }
    }
  }

  /** Re-evaluates a created path when the disk says that it is a folder; a file with such a name changes nothing here. */
  private async ask(e: FileEvent): Promise<void> {
    if (this.burst || this.asking >= MAX_ASKED) {
      if (this.state !== undefined) this.schedule(true);
      return;
    }
    const { scheduled } = this;
    this.asking++;
    const kind = await e.kindOnDisk();
    this.asking--;
    // A discovery that was asked for in the meantime sees it itself.
    if (kind === 'directory' && scheduled === this.scheduled) this.enqueue(e.path, e);
  }

  private enqueue(p: string, e?: FileEvent): void {
    if (this.disposed || this.isDue) return;
    this.pending.set(p, e);
    if (this.pending.size > MAX_PENDING) {
      // A build or a checkout: one discovery is cheaper than this many refreshes. While the first
      // discovery is still running it sees these changes itself: no second one.
      this.pending.clear();
      if (this.state !== undefined) this.schedule(e?.kind === 'create' && mayBeFolder(e.name));
      return;
    }
    void this.drainRefreshes();
  }

  /** Re-evaluates pending paths one at a time, between discoveries (a discovery covers them all). */
  private async drainRefreshes(): Promise<void> {
    if (this.refreshing) return;
    this.refreshing = true;
    try {
      while (!this.disposed && !this.running && this.state !== undefined) {
        const base = this.state;
        // Only now: what was being evaluated when they were deleted may have found them.
        const gone = [...this.deleted].filter(p => isKnown(base, p));
        this.deleted.clear();
        if (gone.length > 0) {
          // Before what was created since: on Windows both may be one file, renamed in letter case only, and there under either name.
          const since = [...this.pending];
          this.pending.clear();
          for (const p of gone) this.enqueue(p);
          for (const [p, e] of since) if (!this.pending.has(p)) this.enqueue(p, e);
        }
        const next = this.pending.entries().next();
        if (next.done) break;
        const [p, event] = next.value;
        this.pending.delete(p);
        let result;
        try {
          const fs = this.deps.makeFs();
          // The event's stat answers for the path itself, so that it is stat'ed once for both consumers.
          const kindOf = event === undefined ? fs.kindOf : (q: string) => (q === p ? event.kindOnDisk() : fs.kindOf(q));
          result = await refreshFile(base, p, { ...fs, kindOf });
        } catch (e) {
          this.deps.log(`Could not re-evaluate ${p}: ${e instanceof Error ? e.message : String(e)}`);
          continue;
        }
        if (this.disposed) return;
        if (this.state !== base) {
          this.pending.set(p, undefined); // A discovery replaced the state meanwhile: evaluate against the new one.
          continue;
        }
        if (result.rediscover) this.schedule();
        else if (result.state !== base) this.know(result.state);
      }
    } finally {
      this.refreshing = false;
      if (!this.running) this.deleted.clear(); // The first discovery failed: nothing is known.
    }
  }
}
