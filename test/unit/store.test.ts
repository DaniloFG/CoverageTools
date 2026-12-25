import { expect, test } from 'vitest';
import { CoverageStore } from '../../src/store';
import { file, lines } from './helpers';

test('replace swaps one project and leaves the others untouched', () => {
  const s = new CoverageStore();
  s.replace('p1', [file('/w/a.ts', [[1, 1]])]);
  s.replace('p2', [file('/w/b.ts', [[1, 0]])]);
  s.replace('p1', [file('/w/c.ts', [[1, 1]])]);
  expect(s.merged().map(e => e.path)).toEqual(['/w/b.ts', '/w/c.ts']);
});

test('union adds to a project without dropping what was covered', () => {
  const s = new CoverageStore();
  s.replace('p1', [file('/w/a.ts', [[1, 1], [2, 0]])]);
  s.union('p1', [file('/w/a.ts', [[2, 1]])]);
  expect(s.merged()[0].summary.statements).toEqual({ covered: 2, total: 2 });
});

test('a file covered by two projects shows the union and lists both parts', () => {
  const s = new CoverageStore();
  s.replace('p1', [file('/w/a.ts', [[1, 1], [2, 0]])]);
  s.replace('p2', [file('/w/a.ts', [[2, 3], [3, 0]])]);
  const merged = s.merged();
  expect(merged).toHaveLength(1);
  expect(merged[0].path).toBe('/w/a.ts');
  expect(merged[0].parts.length).toBe(2);
  expect(merged[0].parts.map(lines)).toEqual([[[1, 1], [2, 0]], [[2, 3], [3, 0]]]);
  expect(merged[0].summary.statements).toEqual({ covered: 2, total: 3 });
});

test('replace with an empty list empties the project', () => {
  const s = new CoverageStore();
  s.replace('p1', [file('/w/a.ts', [[1, 1]])]);
  s.replace('p1', []);
  expect(s.merged()).toEqual([]);
  expect(s.keys()).toContain('p1');
});

test('totals sums statements across merged files', () => {
  const s = new CoverageStore();
  s.replace('p1', [file('/w/a.ts', [[1, 1], [2, 0]])]);
  s.replace('p2', [file('/w/b.ts', [[1, 1], [2, 1], [3, 0]])]);
  expect(s.totals()).toEqual({ covered: 3, total: 5 });
});

test('clear(key) removes one project; clear() removes all', () => {
  const s = new CoverageStore();
  s.replace('p1', [file('/w/a.ts', [[1, 1]])]);
  s.replace('p2', [file('/w/b.ts', [[1, 0]])]);
  s.clear('p1');
  expect(s.keys()).toEqual(['p2']);
  expect(s.merged().map(e => e.path)).toEqual(['/w/b.ts']);
  s.clear();
  expect(s.keys()).toEqual([]);
  expect(s.merged()).toEqual([]);
  expect(s.totals()).toEqual({ covered: 0, total: 0 });
});

test('onDidChange fires once per mutation and not when nothing changed', () => {
  const s = new CoverageStore();
  let fired = 0;
  const sub = s.onDidChange(() => fired++);
  s.clear();
  s.clear('missing');
  expect(fired).toBe(0);
  s.replace('p1', [file('/w/a.ts', [[1, 1]])]);
  expect(fired).toBe(1);
  s.union('p1', [file('/w/a.ts', [[2, 1]])]);
  expect(fired).toBe(2);
  s.union('p1', []);
  expect(fired).toBe(2);
  s.clear('p1');
  expect(fired).toBe(3);
  s.replace('p2', [file('/w/b.ts', [[1, 1]])]);
  s.clear();
  expect(fired).toBe(5);
  s.clear();
  expect(fired).toBe(5);
  sub.dispose();
  s.replace('p3', [file('/w/c.ts', [[1, 1]])]);
  expect(fired).toBe(5);
});

test('merged() returns the same array until the next mutation', () => {
  const s = new CoverageStore();
  s.replace('p1', [file('/w/a.ts', [[1, 1]])]);
  const first = s.merged();
  expect(s.merged()).toBe(first);
  s.clear('missing');
  expect(s.merged()).toBe(first);
  s.union('p1', [file('/w/b.ts', [[1, 0]])]);
  const second = s.merged();
  expect(second).not.toBe(first);
  expect(second.map(e => e.path)).toEqual(['/w/a.ts', '/w/b.ts']);
});

test('a throwing listener neither stops the others nor escapes the mutation', () => {
  const s = new CoverageStore();
  let fired = 0;
  s.onDidChange(() => { throw new Error('listener failure'); });
  s.onDidChange(() => fired++);
  expect(() => s.replace('p1', [file('/w/a.ts', [[1, 1]])])).not.toThrow();
  expect(() => s.union('p1', [file('/w/a.ts', [[2, 1]])])).not.toThrow();
  expect(() => s.clear()).not.toThrow();
  expect(fired).toBe(3);
});

test('totalsOf gives the statement totals of one project, or undefined for an unknown key', () => {
  const s = new CoverageStore();
  s.replace('p1', [file('/w/a.ts', [[1, 1], [2, 0]]), file('/w/b.ts', [[1, 1]])]);
  s.replace('p2', [file('/w/a.ts', [[2, 1]])]);
  expect(s.totalsOf('p1')).toEqual({ covered: 2, total: 3 });
  expect(s.totalsOf('p2')).toEqual({ covered: 1, total: 1 });
  expect(s.totalsOf('nope')).toBeUndefined();
  s.union('p2', [file('/w/c.ts', [[1, 0]])]);
  expect(s.totalsOf('p2')).toEqual({ covered: 1, total: 2 });
});

test('unionInSlices gives what union gives, yields between slices, and changes the store once', async () => {
  const many = (n: number, hits: number) => Array.from({ length: n }, (_, i) => file(`/w/f${String(i).padStart(4, '0')}.ts`, [[1, hits], [2, 0]]));
  const sync = new CoverageStore();
  sync.replace('p', many(600, 1));
  sync.union('p', many(600, 2));

  const store = new CoverageStore();
  store.replace('p', many(600, 1));
  let changes = 0;
  store.onDidChange(() => changes++);
  let yields = 0;
  const done = store.unionInSlices('p', many(600, 2), { sliceMs: 0, yieldToLoop: async () => { yields++; } });
  expect(changes).toBe(0);
  await done;
  expect(changes).toBe(1);
  expect(yields).toBeGreaterThan(1);
  expect(store.merged().map(e => [e.path, lines(e.parts[0])])).toEqual(sync.merged().map(e => [e.path, lines(e.parts[0])]));
});

test('unionInSlices starts again from what the project holds when it changed meanwhile', async () => {
  const store = new CoverageStore();
  const others = Array.from({ length: 31 }, (_, i) => file(`/w/z${i}.ts`, [[1, 1]]));
  store.replace('p', [file('/w/a.ts', [[1, 1]])]);
  let first = true;
  await store.unionInSlices('p', [file('/w/a.ts', [[1, 2]]), ...others], {
    sliceMs: 0,
    yieldToLoop: async () => {
      if (first) store.replace('p', [file('/w/a.ts', [[1, 10]])]);
      first = false;
    },
  });
  expect(lines(store.merged()[0].parts[0])).toEqual([[1, 12]]);
});

test('a throwing listener is reported once, and the others still run', () => {
  const messages: string[] = [];
  const store = new CoverageStore(m => messages.push(m));
  let ran = 0;
  store.onDidChange(() => { throw new Error('boom'); });
  store.onDidChange(() => { ran++; });
  store.replace('a', [file('/a.ts', [[1, 1]])]);
  store.replace('b', [file('/b.ts', [[1, 1]])]);
  expect(ran).toBe(2);
  expect(messages).toHaveLength(1);
  expect(messages[0]).toContain('boom');
});

test('replaceInSlices gives the event loop control back, then replaces like replace; the latest call wins', async () => {
  const store = new CoverageStore();
  store.replace('a', [file('/old.ts', [[1, 1]])]);
  const many = Array.from({ length: 2000 }, (_, i) => file(`/w/f${i}.ts`, [[1, 1]]));
  let yields = 0;
  const options = { sliceMs: 0, yieldToLoop: async () => { yields++; await new Promise(r => setImmediate(r)); } };
  const first = store.replaceInSlices('a', many, options);
  const second = store.replaceInSlices('a', [file('/new.ts', [[1, 1]])], options);
  await Promise.all([first, second]);
  expect(yields).toBeGreaterThan(0);
  expect(store.merged().map(e => e.path)).toEqual(['/new.ts']);
  await store.replaceInSlices('a', many, options);
  expect(store.merged()).toHaveLength(2000);
});

test('of the replacements of a project that overlap, the last one to start wins, whichever ends first', async () => {
  const store = new CoverageStore();
  const goOn: Array<() => void> = [];
  // Each waits once: after its sixteenth file.
  const start = (name: string): Promise<void> => store.replaceInSlices(
    'a', Array.from({ length: 16 }, (_, i) => file(`/${name}/f${i}.ts`, [[1, 1]])),
    { sliceMs: 0, yieldToLoop: () => new Promise(resolve => goOn.push(resolve)) });
  const held = (): string[] => [...new Set(store.merged().map(e => e.path.split('/')[1]))];

  const first = start('first');
  const second = start('second');
  goOn[1]();
  await second;
  const third = start('third');
  goOn[0]();
  await first;
  expect(held()).toEqual(['second']);
  goOn[2]();
  await third;
  expect(held()).toEqual(['third']);

  const fourth = start('fourth');
  store.replace('a', [file('/run/f.ts', [[1, 1]])]);
  goOn[3]();
  await fourth;
  expect(held()).toEqual(['run']);

  // Cleared is not older than it, either.
  const fifth = start('fifth');
  store.replace('a', [file('/run/f.ts', [[1, 1]])]);
  store.clear();
  goOn[4]();
  await fifth;
  expect(store.keys()).toEqual([]);
});

test('move gives what one project holds to another, unless a later replacement took the place of what that one has', () => {
  const store = new CoverageStore();
  let changes = 0;
  store.onDidChange(() => changes++);
  const held = (): object => Object.fromEntries(store.keys().map(key => [key, store.totalsOf(key)]));

  store.replace('early', [file('/w/a.ts', [[1, 1], [2, 1]])]);
  store.replace('other', [file('/w/b.ts', [[1, 1]])]);
  changes = 0;
  store.move('early', 'p');
  expect([changes, held()]).toEqual([1, { other: { covered: 1, total: 1 }, p: { covered: 2, total: 2 } }]);

  store.replace('early', [file('/w/a.ts', [[1, 1], [2, 1]])]);
  store.replace('p', [file('/w/a.ts', [[1, 1], [2, 0]])]);
  changes = 0;
  store.move('early', 'p');
  expect([changes, held()]).toEqual([1, { other: { covered: 1, total: 1 }, p: { covered: 1, total: 2 } }]);

  store.replace('late', [file('/w/a.ts', [[1, 0], [2, 0]])]);
  store.move('late', 'other');
  expect(store.keys()).toEqual(['other', 'p']);
  expect(store.totalsOf('other')).toEqual({ covered: 0, total: 2 });

  changes = 0;
  store.move('late', 'other');
  store.move('missing', 'p');
  expect(changes).toBe(0);
});

test('of what is moved to a project and a replacement of it in slices, the one that started last stays, whichever ends first', async () => {
  const store = new CoverageStore();
  const goOn: Array<() => void> = [];
  const start = (name: string): Promise<void> => store.replaceInSlices(
    'p', Array.from({ length: 16 }, (_, i) => file(`/${name}/f${i}.ts`, [[1, 1]])),
    { sliceMs: 0, yieldToLoop: () => new Promise(resolve => goOn.push(resolve)) });
  const held = (): string[] => [...new Set(store.merged().map(e => e.path.split('/')[1]))];

  const older = start('older');
  store.replace('early', [file('/moved/f.ts', [[1, 1]])]);
  store.move('early', 'p');
  goOn[0]();
  await older;
  expect(held()).toEqual(['moved']);

  store.replace('early', [file('/moved/f.ts', [[1, 1]])]);
  const newer = start('newer');
  goOn[1]();
  await newer;
  store.move('early', 'p');
  expect(held()).toEqual(['newer']);
  expect(store.keys()).toEqual(['p']);
});

test('onDidClear is raised each time everything is cleared, also when there was nothing', () => {
  const store = new CoverageStore();
  let clears = 0;
  const listening = store.onDidClear(() => clears++);
  store.clear();
  store.replace('a', [file('/a.ts', [[1, 1]])]);
  store.clear('a');
  expect(clears).toBe(1);
  store.clear();
  listening.dispose();
  store.clear();
  expect(clears).toBe(2);
});
