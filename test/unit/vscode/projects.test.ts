import nodePath from 'node:path';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { dotnetVstestAdapter } from '../../../src/adapters/dotnetVstest';
import { jestAdapter } from '../../../src/adapters/jest';
import { pythonAdapter } from '../../../src/adapters/python';
import { matchesAny } from '../../../src/glob';
import { DEFAULT_SETTINGS } from '../../../src/settings';
import type { VSCodeFsReader } from '../../../src/vscode/fsReader';
import { nativePath as n } from '../helpers';

interface FakeUri { scheme: string; fsPath: string }
interface FakeWatcher { base: string; create?: (u: FakeUri) => void; change?: (u: FakeUri) => void; del?: (u: FakeUri) => void }

const h = vi.hoisted(() => ({
  watchers: [] as FakeWatcher[], files: new Map<string, string>(), io: [] as string[],
  /** While set, what is asked about a created path is answered after it (a slow disk). */
  slowDisk: undefined as Promise<void> | undefined,
}));

vi.mock('vscode', () => {
  const disposable = { dispose() {} };
  const folder = { uri: { scheme: 'file', fsPath: n('/w') }, name: 'w', index: 0 };
  return {
    Uri: { file: (p: string) => ({ scheme: 'file', fsPath: p }) },
    RelativePattern: class {
      constructor(public base: { uri: FakeUri }, public pattern: string) {}
    },
    FileType: { File: 1, Directory: 2 },
    workspace: {
      workspaceFolders: [folder],
      fs: {
        stat: async (u: FakeUri) => {
          h.io.push(`stat ${u.fsPath}`);
          if (h.slowDisk) await h.slowDisk;
          if (h.files.has(u.fsPath)) return { type: 1 };
          if ([...h.files.keys()].some(f => f.startsWith(`${u.fsPath}${nodePath.sep}`))) return { type: 2 };
          throw new Error('ENOENT');
        },
      },
      onDidChangeConfiguration: () => disposable,
      onDidChangeWorkspaceFolders: () => disposable,
      createFileSystemWatcher: (pattern: { base: { uri: FakeUri } }) => {
        const w: FakeWatcher = { base: pattern.base.uri.fsPath };
        h.watchers.push(w);
        return {
          onDidCreate: (fn: (u: FakeUri) => void) => { w.create = fn; return disposable; },
          onDidChange: (fn: (u: FakeUri) => void) => { w.change = fn; return disposable; },
          onDidDelete: (fn: (u: FakeUri) => void) => { w.del = fn; return disposable; },
          dispose() {},
        };
      },
    },
  };
});

const vscode = await import('vscode');
const { ProjectDiscovery } = await import('../../../src/vscode/projects');
const { WorkspaceFileEvents } = await import('../../../src/vscode/fileEvents');

const JEST = JSON.stringify({ name: 'web', scripts: { test: 'jest' } });
const VSTEST_CSPROJ =
  '<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.0.0" />' +
  '<PackageReference Include="xunit" Version="2.9.0" /></ItemGroup></Project>';

const files = h.files;
let readers: number;
/** While set, `find` waits for it (a slow search). */
let gate: Promise<void> | undefined;
/** Called with what a search has found, before the search gives it. */
let onFound: ((found: readonly string[]) => void) | undefined;
let logs: string[];
let events: InstanceType<typeof WorkspaceFileEvents>;
let discovery: InstanceType<typeof ProjectDiscovery>;

function memoryFs(): VSCodeFsReader {
  readers++;
  return {
    async readText(p) { h.io.push(`read ${p}`); return files.get(p); },
    async exists(p) { h.io.push(`exists ${p}`); return files.has(p) || [...files.keys()].some(f => f.startsWith(`${p}${nodePath.sep}`)); },
    async find(dir, include, exclude) {
      h.io.push(`find ${dir}`);
      if (gate) await gate;
      const found = [...files.keys()].filter(f => f.startsWith(`${dir}${nodePath.sep}`)).filter(f => {
        const rel = nodePath.relative(dir, f).split(nodePath.sep).join('/');
        return matchesAny(rel, include) && !matchesAny(rel, exclude);
      }).sort();
      onFound?.(found);
      return found;
    },
    async statMtime(p) { h.io.push(`stat ${p}`); return files.has(p) ? 1 : undefined; },
    async kindOf(p) {
      h.io.push(`stat ${p}`);
      return files.has(p) ? 'file' : [...files.keys()].some(f => f.startsWith(`${p}${nodePath.sep}`)) ? 'directory' : undefined;
    },
  };
}

const names = (of = discovery): string[] | undefined => of.projects().known?.map(p => p.name);
/** The known test files below /w/web, relative to it. */
const webTests = (of = discovery): string[] =>
  (of.current?.testFiles.get(`project:${n('/w/web/package.json')}`) ?? []).map(p => nodePath.relative(n('/w/web'), p).split(nodePath.sep).join('/'));
const discoveries = (): number => logs.filter(l => l.startsWith('Discovery finished')).length;

function fire(kind: 'create' | 'change' | 'delete', p: string): void {
  for (const w of h.watchers) (kind === 'create' ? w.create : kind === 'change' ? w.change : w.del)?.({ scheme: 'file', fsPath: p });
}

function createImages(from: number, count: number): void {
  for (let i = from; i < from + count; i++) {
    files.set(n(`/w/web/images/${i}.webp`), '');
    fire('create', n(`/w/web/images/${i}.webp`));
  }
}

/** Does something once a search has found a file, before the search gives it. */
function whenFound(p: string, act: () => void): void {
  onFound = found => {
    if (!found.includes(p)) return;
    onFound = undefined;
    act();
  };
}

const another = (): InstanceType<typeof ProjectDiscovery> => new ProjectDiscovery({
  makeFs: memoryFs, adapters: [jestAdapter, pythonAdapter, dotnetVstestAdapter], settingsOf: () => DEFAULT_SETTINGS,
  log: () => {}, events, onState: () => {},
});

beforeEach(async () => {
  vi.useFakeTimers();
  h.watchers.length = 0;
  files.clear();
  for (const [p, text] of Object.entries({
    [n('/w/web/package.json')]: JEST,
    [n('/w/web/a.test.js')]: '',
    [n('/w/web/src/util.js')]: '',
    [n('/w/T/T.csproj')]: VSTEST_CSPROJ,
    [n('/w/T/CalcTests.cs')]: 'public class CalcTests { [Fact] public void A() { } }',
  })) files.set(p, text);
  h.io.length = 0;
  h.slowDisk = undefined;
  readers = 0;
  gate = undefined;
  onFound = undefined;
  logs = [];
  events = new WorkspaceFileEvents({ settingsOf: () => DEFAULT_SETTINGS });
  discovery = new ProjectDiscovery({
    makeFs: memoryFs,
    adapters: [jestAdapter, pythonAdapter, dotnetVstestAdapter],
    settingsOf: () => DEFAULT_SETTINGS,
    log: msg => logs.push(msg),
    events,
    onState: () => {},
  });
  events.start();
  discovery.start();
  await vi.advanceTimersByTimeAsync(0);
  await discovery.ready;
  expect(names()).toEqual(['T', 'web']);
  h.io.length = 0;
  readers = 0;
});

afterEach(() => {
  discovery.dispose();
  events.dispose();
  vi.useRealTimers();
});

test('events in node_modules, .git or an excluded path cost nothing', async () => {
  for (const p of [n('/w/web/node_modules/x/a.test.js'), n('/w/.git/refs/heads/main'), n('/w/T/bin/Debug/a.cs'), n('/w/T/obj/x.cs'), n('/w/web/node_modules/package.json')]) {
    fire('create', p);
    fire('change', p);
  }
  await vi.advanceTimersByTimeAsync(5_000);
  expect(h.io).toEqual([]);
  expect(readers).toBe(0);
  expect(discoveries()).toBe(1);
});

test('a save outside every project, or of a file no project there could take as a test file, costs nothing', async () => {
  for (const p of [n('/w/scripts/build.js'), n('/w/web/src/util.js'), n('/w/web/tools/gen.py'), n('/w/T/wwwroot/site.js'), n('/w/README.md')]) fire('change', p);
  await vi.advanceTimersByTimeAsync(5_000);
  expect(h.io).toEqual([]);
  expect(readers).toBe(0);
});

test('a test file saved inside a project is re-evaluated without a search', async () => {
  files.set(n('/w/web/b.test.js'), '');
  fire('create', n('/w/web/b.test.js'));
  fire('change', n('/w/T/Helper.cs'));
  await vi.advanceTimersByTimeAsync(0);
  expect(readers).toBe(2);
  expect(h.io.filter(x => x.startsWith('find'))).toEqual([]);
  expect(discovery.current?.testFiles.get(`project:${n(n('/w/web/package.json'))}`)).toEqual([n('/w/web/a.test.js'), n('/w/web/b.test.js')]);
});

test('a folder that is created or deleted is seen whatever its name, one with a dot included', async () => {
  files.set(n('/w/tests/App.Tests/App.Tests.csproj'), VSTEST_CSPROJ);
  fire('create', n('/w/tests/App.Tests'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(names()).toEqual(['T', 'App.Tests', 'web']);

  // Renamed: two events, and none for what is in it.
  files.delete(n('/w/tests/App.Tests/App.Tests.csproj'));
  files.set(n('/w/tests/Api.Tests/Api.Tests.csproj'), VSTEST_CSPROJ);
  fire('delete', n('/w/tests/App.Tests'));
  fire('create', n('/w/tests/Api.Tests'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(names()).toEqual(['T', 'Api.Tests', 'web']);

  files.delete(n('/w/tests/Api.Tests/Api.Tests.csproj'));
  fire('delete', n('/w/tests/Api.Tests'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(names()).toEqual(['T', 'web']);
  expect(discoveries()).toBe(4);
});

test('a file that is created or deleted and can be no folder costs nothing', async () => {
  for (const name of ['README.md', 'Pages/Index.cshtml', 'Pages/Counter.razor', 'Texts.resx', 'logo.svg', 'App.user']) {
    fire('create', n(`/w/T/${name}`));
    fire('delete', n(`/w/T/${name}`));
  }
  await vi.advanceTimersByTimeAsync(5_000);
  expect(h.io).toEqual([]);
  expect(readers).toBe(0);
});

test('a deleted path that nothing is known of costs nothing, whatever its name and however many tests there are', async () => {
  for (let i = 0; i < 10_000; i++) files.set(n(`/w/web/src/m${i % 100}/t${i}.test.js`), '');
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(webTests()).toHaveLength(10_001);
  h.io.length = 0;
  readers = 0;

  for (let i = 0; i < 150; i++) fire('delete', n(`/w/web/src/m${i % 100}/__snapshots__/t${i}.test.js.snap`));
  const others = ['web/src/m1/Old.Parts', 'web/src/m1/old', 'web/src/m1/other.test.js', 'web/tools/test_x.py', 'T/Helper.cs', 'docs'];
  for (const p of others) fire('delete', n(`/w/${p}`));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(h.io).toEqual([]);
  expect(readers).toBe(0); // Each refresh and each discovery makes one.
  expect(discoveries()).toBe(2);
}, 60_000);

test('a test that is deleted, or a folder with tests in it, is no longer known, without a search', async () => {
  for (const p of ['src/x/b.test.js', 'src/x/c.test.js', 'src/d.test.js']) files.set(n(`/w/web/${p}`), '');
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(webTests()).toEqual(['a.test.js', 'src/d.test.js', 'src/x/b.test.js', 'src/x/c.test.js']);
  h.io.length = 0;

  files.delete(n('/w/web/a.test.js'));
  fire('delete', n('/w/web/a.test.js'));
  await vi.advanceTimersByTimeAsync(0);
  expect(webTests()).toEqual(['src/d.test.js', 'src/x/b.test.js', 'src/x/c.test.js']);
  files.delete(n('/w/web/src/x/b.test.js'));
  files.delete(n('/w/web/src/x/c.test.js'));
  fire('delete', n('/w/web/src/x'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(webTests()).toEqual(['src/d.test.js']);
  expect(h.io.filter(x => x.startsWith('find'))).toEqual([]);
  expect(discoveries()).toBe(2);
});

test.each([
  ['Acme.Json', 'Loja.Json'], ['Acme.Xml', 'Loja.Xml'], ['Acme.Db', 'Loja.Db'], ['Acme.Tests', 'Loja.Tests'], ['acme', 'loja'],
])('a folder %s with a project in it that becomes %s: the project is where it is now', async (before, after) => {
  const projectIn = (folder: string): string => n(`/w/${folder}/tests/Acme.csproj`);
  const known = (): Array<string | undefined> | undefined => discovery.projects().known?.filter(p => p.name === 'Acme').map(p => p.definingFile);
  files.set(projectIn(before), VSTEST_CSPROJ);
  fire('create', projectIn(before));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(known()).toEqual([projectIn(before)]);

  // Two events, and none for what is in it.
  files.delete(projectIn(before));
  files.set(projectIn(after), VSTEST_CSPROJ);
  fire('delete', n(`/w/${before}`));
  fire('create', n(`/w/${after}`));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(known()).toEqual([projectIn(after)]);
  expect(discoveries()).toBe(3);
});

test('a deleted folder with a solution, or with an open folder that has projects, makes a discovery', async () => {
  const opened = vscode.workspace.workspaceFolders as unknown[];
  opened.push({ uri: { scheme: 'file', fsPath: n('/w/more/Inner.Json') }, name: 'Inner.Json', index: 1 });
  try {
    files.set(n('/w/sols/All.sln'), 'Project("{9A19103F-16F7-4668-BE54-9A1E7A4F7556}") = "T", "..\\T\\T.csproj", "{1}"\r\nEndProject\r\n');
    files.set(n('/w/more/Inner.Json/api/package.json'), JSON.stringify({ name: 'api', scripts: { test: 'jest' } }));
    fire('create', n('/w/sols/All.sln'));
    await vi.advanceTimersByTimeAsync(1_000);
    expect([...discovery.current!.solutions.keys()]).toEqual([n('/w/sols/All.sln')]);
    expect(names()).toEqual(['T', 'web', 'api']);

    files.delete(n('/w/sols/All.sln'));
    fire('delete', n('/w/sols'));
    await vi.advanceTimersByTimeAsync(1_000);
    expect(discovery.current!.solutions.size).toBe(0);

    files.delete(n('/w/more/Inner.Json/api/package.json'));
    fire('delete', n('/w/more'));
    await vi.advanceTimersByTimeAsync(1_000);
    expect(names()).toEqual(['T', 'web']);
  } finally {
    opened.pop();
  }
});

test('a solution is gone once another folder has taken the place of its own', async () => {
  files.set(n('/w/sols/All.sln'), 'Project("{9A19103F-16F7-4668-BE54-9A1E7A4F7556}") = "T", "..\\T\\T.csproj", "{1}"\r\nEndProject\r\n');
  fire('create', n('/w/sols/All.sln'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect([...discovery.current!.solutions.keys()]).toEqual([n('/w/sols/All.sln')]);

  // Two events, and none for what is in them.
  files.delete(n('/w/sols/All.sln'));
  files.set(n('/w/sols/notes.txt'), '');
  fire('delete', n('/w/sols'));
  fire('create', n('/w/sols'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect([...discovery.current!.solutions.keys()]).toEqual([]);
  expect(names()).toEqual(['T', 'web']);
  expect(discoveries()).toBe(3);
});

test('what is deleted while a search that found it still runs does not stay', async () => {
  discovery.dispose();
  const fresh = another();
  const deleteWhenFound = (p: string, more?: () => void): void => whenFound(n(p), () => {
    files.delete(n(p));
    fire('delete', n(p));
    more?.();
  });
  // The first discovery: until it ends nothing is known. More changes than are looked at one by one are left to it.
  deleteWhenFound('/w/web/a.test.js', () => { for (let i = 0; i < 1_000; i++) fire('change', n(`/w/T/F${i}.cs`)); });
  fresh.start();
  await vi.advanceTimersByTimeAsync(5_000);
  expect(onFound).toBeUndefined();
  expect(names(fresh)).toEqual(['T', 'web']);
  expect(webTests(fresh)).toEqual([]);

  // A later one, which finds a test that was not known until then.
  files.set(n('/w/web/b.test.js'), '');
  deleteWhenFound('/w/web/b.test.js');
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(onFound).toBeUndefined();
  expect(webTests(fresh)).toEqual([]);

  // The search of a folder that was moved in.
  files.set(n('/w/web/more/c.test.js'), '');
  files.set(n('/w/web/more/d.test.js'), '');
  deleteWhenFound('/w/web/more/c.test.js');
  fire('create', n('/w/web/more'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(onFound).toBeUndefined();
  expect(webTests(fresh)).toEqual(['more/d.test.js']);
  fresh.dispose();
});

test('what was deleted while a search ran is looked at before what was created since', async () => {
  // On Windows both may be one file, renamed in letter case only: it is there under either name, and the new one has the last word.
  whenFound(n('/w/web/a.test.js'), () => {
    files.delete(n('/w/web/a.test.js'));
    fire('delete', n('/w/web/a.test.js'));
    files.set(n('/w/web/b.test.js'), '');
    fire('create', n('/w/web/b.test.js'));
    h.io.length = 0;
  });
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(onFound).toBeUndefined();
  expect(h.io.filter(l => l.startsWith('stat '))).toEqual([`stat ${n('/w/web/a.test.js')}`, `stat ${n('/w/web/b.test.js')}`]);
  expect(webTests()).toEqual(['b.test.js']);
});

test('a test that is created while a discovery finds its project for the first time is known', async () => {
  files.set(n('/w/api/package.json'), JSON.stringify({ name: 'api', scripts: { test: 'jest' } }));
  files.set(n('/w/api/a.test.js'), '');
  whenFound(n('/w/api/a.test.js'), () => {
    files.set(n('/w/api/b.test.js'), '');
    fire('create', n('/w/api/b.test.js'));
  });
  fire('create', n('/w/api/package.json'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(onFound).toBeUndefined();
  expect(names()).toEqual(['T', 'api', 'web']);
  expect(discovery.current!.testFiles.get(`project:${n('/w/api/package.json')}`)).toEqual([n('/w/api/a.test.js'), n('/w/api/b.test.js')]);
  expect(discoveries()).toBe(2);
});

test('a folder that is moved in while a discovery runs is found', async () => {
  discovery.dispose();
  const fresh = another();
  const moveInWhenFound = (found: string, folder: string, file: string, text: string): void => whenFound(n(found), () => {
    files.set(n(`${folder}/${file}`), text);
    fire('create', n(folder));
  });
  moveInWhenFound('/w/web/a.test.js', '/w/web/more', 'b.test.js', '');
  fresh.start();
  await vi.advanceTimersByTimeAsync(5_000);
  expect(webTests(fresh)).toEqual(['a.test.js', 'more/b.test.js']);

  moveInWhenFound('/w/web/a.test.js', '/w/tests/App.Tests', 'App.Tests.csproj', VSTEST_CSPROJ);
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(names(fresh)).toEqual(['T', 'App.Tests', 'web']);
  fresh.dispose();
});

test('the disk is asked once what a created path is when its name leaves it open, and only a folder is looked into', async () => {
  files.set(n('/w/web/photo.webp'), '');
  files.set(n('/w/web/LICENSE'), '');
  fire('create', n('/w/web/photo.webp'));
  fire('create', n('/w/web/LICENSE'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(h.io).toEqual([`stat ${n('/w/web/photo.webp')}`, `stat ${n('/w/web/LICENSE')}`]);
  expect(readers).toBe(0);

  h.io.length = 0;
  files.set(n('/w/web/New.Parts/b.test.js'), '');
  fire('create', n('/w/web/New.Parts'));
  await vi.advanceTimersByTimeAsync(5_000);
  expect(h.io.filter(x => x.startsWith('stat'))).toEqual([`stat ${n('/w/web/New.Parts')}`]);
  expect(webTests()).toEqual(['New.Parts/b.test.js', 'a.test.js']);
  expect(discoveries()).toBe(1);
});

test('25,000 images that are created, 500 at a time, are asked about once each and give neither a refresh nor a discovery', async () => {
  for (let i = 0; i < 25_000; i += 500) {
    createImages(i, 500);
    await vi.advanceTimersByTimeAsync(200);
  }
  await vi.advanceTimersByTimeAsync(5_000);
  expect(readers).toBe(0);
  expect(discoveries()).toBe(1);
  expect(h.io).toHaveLength(25_000);
  expect(new Set(h.io).size).toBe(25_000);
});

test.each([
  ['files', (i: number) => `/w/web/images/${i}.webp`, ''],
  ['folders', (i: number) => `/w/web/parts/p${i}`, '/index.html'],
])('a burst of %s that the disk does not keep up with: a limit to what is asked, and one discovery when it is over', async (_, path, file) => {
  const create = (from: number, count: number): void => {
    for (let i = from; i < from + count; i++) {
      files.set(n(path(i) + file), '');
      fire('create', n(path(i)));
    }
  };
  let answer!: () => void;
  h.slowDisk = new Promise(resolve => { answer = resolve; });
  for (let i = 0; i < 25_000; i += 500) {
    create(i, 500);
    await vi.advanceTimersByTimeAsync(200);
  }
  files.set(n('/w/tests/App.Tests/App.Tests.csproj'), VSTEST_CSPROJ);
  fire('create', n('/w/tests/App.Tests'));
  await vi.advanceTimersByTimeAsync(700);
  expect(h.io).toHaveLength(1_000);
  expect(readers).toBe(0);
  expect(discoveries()).toBe(1);
  await vi.advanceTimersByTimeAsync(100);
  expect(discoveries()).toBe(2);
  expect(names()).toEqual(['T', 'App.Tests', 'web']);

  // That discovery saw what the disk tells only now.
  answer();
  h.slowDisk = undefined;
  await vi.advanceTimersByTimeAsync(5_000);
  expect(readers).toBe(1);
  // The burst is over: the next path is asked about again.
  h.io.length = 0;
  create(25_000, 1);
  await vi.advanceTimersByTimeAsync(5_000);
  expect(h.io[0]).toBe(`stat ${n(path(25_000))}`);
  expect(discoveries()).toBe(2);
});

test('thousands of folders that are created give one discovery when the burst is over', async () => {
  for (let i = 0; i < 5_000; i += 500) {
    for (let k = i; k < i + 500; k++) {
      files.set(n(`/w/web/parts/p${k}/index.html`), '');
      fire('create', n(`/w/web/parts/p${k}`));
    }
    await vi.advanceTimersByTimeAsync(200);
  }
  await vi.advanceTimersByTimeAsync(5_000);
  expect(discoveries()).toBe(2);
});

test('during such a burst a test is looked at as ever, and a project file is not kept waiting', async () => {
  h.slowDisk = new Promise(() => {});
  createImages(0, 1_001);
  h.slowDisk = undefined;
  files.set(n('/w/web/b.test.js'), '');
  fire('create', n('/w/web/b.test.js'));
  files.delete(n('/w/web/a.test.js'));
  fire('delete', n('/w/web/a.test.js'));
  await vi.advanceTimersByTimeAsync(0);
  expect(webTests()).toEqual(['b.test.js']);
  expect(discoveries()).toBe(1);

  files.set(n('/w/new/package.json'), JSON.stringify({ name: 'new', scripts: { test: 'jest' } }));
  fire('create', n('/w/new/package.json'));
  for (let i = 0; i < 4; i++) {
    createImages(2_000 + i, 1);
    await vi.advanceTimersByTimeAsync(200);
  }
  expect(names()).toEqual(['T', 'new', 'web']);
  expect(discoveries()).toBe(2);
});

test.each(['js', 'jsx', 'ts', 'tsx', 'mjs', 'cjs', 'mts', 'cts'])('a created b.test.%s is a test file at once', async extension => {
  files.set(n(`/w/web/b.test.${extension}`), '');
  fire('create', n(`/w/web/b.test.${extension}`));
  await vi.advanceTimersByTimeAsync(0);
  expect(webTests()).toEqual(['a.test.js', `b.test.${extension}`]);
});

test('marker events make exactly one discovery, 750 ms after the last one', async () => {
  fire('change', n('/w/web/package.json'));
  fire('change', n('/w/T/T.csproj'));
  await vi.advanceTimersByTimeAsync(700);
  fire('create', n('/w/Directory.Build.props'));
  await vi.advanceTimersByTimeAsync(700);
  expect(discoveries()).toBe(1);
  await vi.advanceTimersByTimeAsync(100);
  expect(discoveries()).toBe(2);
  await vi.advanceTimersByTimeAsync(5_000);
  expect(discoveries()).toBe(2);
});

test('a discovery requested while one runs makes exactly one more', async () => {
  let open!: () => void;
  gate = new Promise(resolve => { open = resolve; });
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(750);
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(750);
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(750);
  gate = undefined;
  open();
  await vi.advanceTimersByTimeAsync(5_000);
  expect(discoveries()).toBe(3);
});

test('a burst of more paths than the limit becomes one discovery instead of one refresh each', async () => {
  let open!: () => void;
  const slow = new Promise<void>(resolve => { open = resolve; });
  const make = memoryFs;
  // Each refresh waits, as one through VS Code's file system would, so the burst piles up.
  (discovery as unknown as { deps: { makeFs(): VSCodeFsReader } }).deps.makeFs = () => {
    const fs = make();
    return { ...fs, async readText(p) { await slow; return fs.readText(p); } };
  };
  for (let i = 0; i < 1_000; i++) fire('change', n(`/w/T/F${i}.cs`));
  open();
  await vi.advanceTimersByTimeAsync(5_000);
  expect(discoveries()).toBe(2);
  expect(readers).toBeLessThanOrEqual(3);
});

test('dispose clears the pending discovery', async () => {
  fire('change', n('/w/web/package.json'));
  expect(vi.getTimerCount()).toBe(1);
  discovery.dispose();
  expect(vi.getTimerCount()).toBe(0);
});

test('a burst of events before the first discovery finishes does not trigger a second discovery', async () => {
  const log: string[] = [];
  let open!: () => void;
  gate = new Promise<void>(resolve => { open = resolve; });
  const fresh = new ProjectDiscovery({
    makeFs: memoryFs, adapters: [jestAdapter, pythonAdapter, dotnetVstestAdapter], settingsOf: () => DEFAULT_SETTINGS,
    log: msg => log.push(msg), events, onState: () => {},
  });
  fresh.start();
  await vi.advanceTimersByTimeAsync(0);
  for (let i = 0; i < 1_000; i++) fire('change', n(`/w/T/F${i}.cs`));
  gate = undefined;
  open();
  await vi.advanceTimersByTimeAsync(5_000);
  expect(log.filter(l => l.startsWith('Discovery finished'))).toHaveLength(1);
  fresh.dispose();
});

test('the projects are unknown until the first discovery has ended, and who listens hears of each change', async () => {
  let open!: () => void;
  gate = new Promise<void>(resolve => { open = resolve; });
  const fresh = new ProjectDiscovery({
    makeFs: memoryFs, adapters: [jestAdapter, pythonAdapter, dotnetVstestAdapter], settingsOf: () => DEFAULT_SETTINGS, log: () => {}, events, onState: () => {},
  });
  const heard: Array<string[] | undefined> = [];
  const listening = fresh.projects().onDidChange(() => heard.push(names(fresh)));
  fresh.start();
  await vi.advanceTimersByTimeAsync(5_000);
  expect(names(fresh)).toBeUndefined();
  expect(heard).toEqual([]);
  gate = undefined;
  open();
  await vi.advanceTimersByTimeAsync(0);
  expect(heard).toEqual([['T', 'web']]);

  files.set(n('/w/web/b.test.js'), '');
  fire('create', n('/w/web/b.test.js'));
  await vi.advanceTimersByTimeAsync(0);
  expect(heard).toHaveLength(2);
  files.delete(n('/w/T/T.csproj'));
  fire('delete', n('/w/T/T.csproj'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(heard.slice(2)).toEqual([['web']]);
  listening.dispose();
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(heard).toHaveLength(3);
  fresh.dispose();
});

test('a first discovery that fails ends with no projects, and a later one may find them', async () => {
  let fails = true;
  const heard: Array<string[] | undefined> = [];
  const fresh = new ProjectDiscovery({
    makeFs: () => {
      if (fails) throw new Error('no luck');
      return memoryFs();
    },
    adapters: [jestAdapter, pythonAdapter, dotnetVstestAdapter], settingsOf: () => DEFAULT_SETTINGS, log: () => {}, events, onState: () => {},
  });
  fresh.projects().onDidChange(() => heard.push(names(fresh)));
  fresh.start();
  await fresh.ready;
  expect(heard).toEqual([[]]);
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(heard).toEqual([[]]);
  fails = false;
  fire('change', n('/w/web/package.json'));
  await vi.advanceTimersByTimeAsync(1_000);
  expect(heard).toEqual([[], ['T', 'web']]);
  fresh.dispose();
});

test('a discovery that is disposed during its first search tells nobody', async () => {
  let open!: () => void;
  gate = new Promise<void>(resolve => { open = resolve; });
  const fresh = new ProjectDiscovery({
    makeFs: memoryFs, adapters: [jestAdapter, pythonAdapter, dotnetVstestAdapter], settingsOf: () => DEFAULT_SETTINGS, log: () => {}, events, onState: () => {},
  });
  const heard = vi.fn();
  fresh.projects().onDidChange(heard);
  fresh.start();
  await vi.advanceTimersByTimeAsync(0);
  fresh.dispose();
  open();
  await fresh.ready;
  await vi.advanceTimersByTimeAsync(5_000);
  expect(heard).not.toHaveBeenCalled();
});
