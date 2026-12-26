import type { CoverageStore } from '../../../src/store';
import { build, fileJson, inputJson, summaryJson, type Call, type FileInput } from './coverage';
import type { Engine, Engines } from './engine';
import { failure } from './failure';

const EOL = 0xffffffff;

const lines = (path: string, ...counts: ReadonlyArray<readonly [number, number]>): FileInput =>
  ({ path, calls: counts.map(([line, count]): Call => ['line', line, count]) });
const file = (...calls: Call[]): FileInput => ({ path: '/w/a.ts', calls });

const UNIONS: ReadonlyArray<{ name: string; parts: readonly FileInput[] }> = [
  { name: 'one part is itself', parts: [lines('/w/a.ts', [1, 1], [2, 0])] },
  { name: 'matching records are summed, the others kept', parts: [lines('/w/a.ts', [1, 1], [2, 0]), lines('/w/a.ts', [2, 4], [9, 1])] },
  { name: 'a whole line and a range on it are two statements', parts: [file(['line', 1, 1]), file(['statement', 1, 0, 1, EOL, 2])] },
  {
    name: 'statements match by all four places',
    parts: [
      file(['statement', 1, 0, 2, 5, 1], ['statement', 1, 0, 2, 6, 1], ['statement', 1, 0, 3, 5, 1], ['statement', 1, 1, 2, 5, 1]),
      file(['statement', 1, 0, 2, 6, 10], ['statement', 1, 1, 2, 5, 10], ['statement', 1, 1, 2, 4, 10]),
    ],
  },
  {
    name: 'declarations match by name and start line, branches by line, column and arm',
    parts: [
      file(['branch', 1, 0, 0, 1], ['branch', 1, 0, 1, 0], ['declaration', 'f', 1, 0, 3, 1, 1], ['declaration', 'g', 5, 0, 6, 1, 0]),
      file(
        ['branch', 1, 0, 1, 2], ['branch', 1, 4, 0, 1], ['declaration', 'f', 1, 0, 3, 1, 2], ['declaration', 'f', 9, 0, 9, EOL, 1],
        ['declaration', 'g', 5, 0, 6, 1, 3], ['declaration', 'h', 2, 0, 2, EOL, 0],
      ),
    ],
  },
  { name: 'declarations of one line and two names stay two', parts: [file(['declaration', 'f', 4, 0, 5, 1, 1]), file(['declaration', 'g', 4, 0, 5, 1, 2])] },
  { name: 'a matching declaration keeps the range of the first part', parts: [file(['declaration', 'f', 4, 2, 8, 1, 1]), file(['declaration', 'f', 4, 7, 9, EOL, 5])] },
  { name: 'a matching declaration keeps the range of the first part, the other way round', parts: [file(['declaration', 'f', 4, 7, 9, EOL, 5]), file(['declaration', 'f', 4, 2, 8, 1, 1])] },
  { name: 'three parts, with a sum over the largest count', parts: [lines('/w/a.ts', [1, 0xfffffff0]), lines('/w/a.ts', [1, 0x20], [2, 1]), lines('/w/a.ts', [2, 2])] },
  {
    name: 'every kind of record stops at the largest count',
    parts: [0xffffffff, 0xffffffff].map(count => file(['statement', 1, 0, 1, 5, count], ['branch', 1, 0, 0, count], ['declaration', 'f', 1, 0, 2, 0, count])),
  },
  {
    name: 'of the records of one key the first matches the first, the second the second, and the rest is kept',
    parts: [
      file(['line', 1, 1], ['line', 1, 2], ['line', 1, 3], ['line', 2, 0], ['branch', 1, 0, 0, 1], ['branch', 1, 0, 0, 0], ['declaration', '<>', 1, 0, 1, 5, 1], ['declaration', '<>', 1, 9, 1, 12, 0]),
      file(['line', 1, 10], ['line', 1, 20], ['line', 3, 1], ['branch', 1, 0, 0, 5], ['declaration', '<>', 1, 0, 1, 5, 0], ['declaration', '<>', 1, 9, 1, 12, 7], ['declaration', '<>', 1, 20, 1, 30, 9]),
    ],
  },
  {
    name: 'more records of one key on the right than on the left',
    parts: [file(['line', 4, 1], ['branch', 4, 0, 0, 1]), file(['line', 4, 10], ['line', 4, 20], ['line', 4, 30], ['branch', 4, 0, 0, 0], ['branch', 4, 0, 0, 0])],
  },
  {
    name: 'names are numbered again, by code unit order',
    parts: [
      file(['declaration', 'b', 1, 0, 2, 0, 1], ['declaration', 'Z', 9, 0, 9, 1, 1], ['declaration', '\uff5e', 3, 0, 4, 0, 1]),
      file(['declaration', 'a', 5, 0, 6, 0, 0], ['declaration', 'c', 1, 0, 2, 0, 1], ['declaration', '\u{1f600}', 3, 0, 4, 0, 2], ['declaration', 'Z', 9, 0, 9, 1, 0]),
    ],
  },
  { name: 'a part without records of a kind leaves the other part\'s', parts: [file(['branch', 1, 0, 0, 1], ['declaration', 'f', 1, 0, 2, 0, 1]), file(['line', 1, 1])] },
  { name: 'an empty part first', parts: [file(), file(['line', 1, 1], ['branch', 1, 0, 0, 1], ['declaration', 'f', 1, 0, 2, 0, 1])] },
  { name: 'no part', parts: [] },
  { name: 'parts of two files', parts: [lines('/w/a.ts', [1, 1]), lines('/w/b.ts', [1, 1])] },
];

const LISTS: ReadonlyArray<{ name: string; left: readonly FileInput[]; right: readonly FileInput[] }> = [
  {
    name: 'files of one side only are kept, in order of first appearance',
    left: [lines('/w/b.ts', [1, 0], [2, 1]), lines('/w/a.ts', [1, 1])],
    right: [lines('/w/d.ts', [4, 1]), lines('/w/b.ts', [1, 2]), lines('/w/c.ts', [4, 0])],
  },
  { name: 'a file listed twice on one side is joined', left: [lines('/w/a.ts', [1, 1]), lines('/w/a.ts', [1, 2], [2, 0])], right: [] },
  { name: 'paths are compared as they are written', left: [lines('/w/a.ts', [1, 1])], right: [lines('/w/A.ts', [1, 1])] },
  { name: 'nothing', left: [], right: [] },
];

type Step =
  | { do: 'replace' | 'union'; key: string; files: readonly FileInput[] }
  | { do: 'move'; key: string; to: string }
  | { do: 'clear'; key?: string };

const branchy = (path: string, counts: ReadonlyArray<readonly [number, number]>, arms: readonly [number, number], declared: number): FileInput => ({
  path,
  calls: [...lines(path, ...counts).calls, ['branch', 1, 0, 0, arms[0]], ['branch', 1, 0, 1, arms[1]], ['declaration', 'f', 1, 0, 2, 0, declared]],
});

const STORES: ReadonlyArray<{ name: string; steps: readonly Step[] }> = [
  {
    name: 'replacing one project leaves the others alone',
    steps: [
      { do: 'replace', key: 'p1', files: [lines('/w/a.ts', [1, 1])] },
      { do: 'replace', key: 'p2', files: [lines('/w/b.ts', [1, 0])] },
      { do: 'replace', key: 'p1', files: [lines('/w/c.ts', [1, 1])] },
    ],
  },
  {
    name: 'a union adds to what a project holds, and creates a project',
    steps: [
      { do: 'replace', key: 'p1', files: [lines('/w/a.ts', [1, 1], [2, 0])] },
      { do: 'union', key: 'p1', files: [lines('/w/a.ts', [2, 1]), lines('/w/b.ts', [1, 0])] },
      { do: 'union', key: 'p2', files: [lines('/w/c.ts', [1, 1])] },
    ],
  },
  {
    name: 'a file two projects cover counts once, as their union',
    steps: [
      { do: 'replace', key: 'p1', files: [branchy('/w/a.ts', [[1, 1], [2, 0]], [1, 0], 0), lines('/w/z.ts', [1, 1])] },
      { do: 'replace', key: 'p2', files: [branchy('/w/a.ts', [[2, 1], [3, 0]], [0, 1], 1)] },
      { do: 'clear', key: 'p1' },
    ],
  },
  {
    name: 'changes that change nothing',
    steps: [
      { do: 'clear' },
      { do: 'clear', key: 'missing' },
      { do: 'replace', key: 'p1', files: [] },
      { do: 'replace', key: 'p1', files: [] },
      { do: 'union', key: 'p1', files: [] },
      { do: 'union', key: 'p2', files: [] },
      { do: 'replace', key: 'p1', files: [lines('/w/a.ts', [1, 1])] },
      { do: 'replace', key: 'p1', files: [] },
      { do: 'clear', key: 'p1' },
      { do: 'clear' },
      { do: 'clear' },
    ],
  },
  {
    name: 'what one project holds goes to another, unless that one was replaced later',
    steps: [
      { do: 'replace', key: 'p1', files: [lines('/w/a.ts', [1, 1])] },
      { do: 'replace', key: 'p2', files: [lines('/w/b.ts', [1, 1])] },
      { do: 'move', key: 'p1', to: 'p3' },
      { do: 'replace', key: 'p1', files: [lines('/w/a.ts', [1, 2])] },
      { do: 'move', key: 'p1', to: 'p2' },
      { do: 'replace', key: 'p1', files: [lines('/w/a.ts', [1, 3])] },
      { do: 'replace', key: 'p3', files: [lines('/w/c.ts', [1, 1])] },
      { do: 'union', key: 'p1', files: [lines('/w/a.ts', [1, 1])] },
      { do: 'move', key: 'p1', to: 'p3' },
      { do: 'move', key: 'p1', to: 'p3' },
      { do: 'union', key: 'p4', files: [lines('/w/d.ts', [1, 1])] },
      { do: 'move', key: 'p3', to: 'p4' },
      { do: 'replace', key: 'p5', files: [lines('/w/e.ts', [1, 1])] },
      { do: 'clear', key: 'p5' },
      { do: 'move', key: 'p4', to: 'p5' },
    ],
  },
  {
    name: 'a file a report lists twice is joined, and files sort by code unit order',
    steps: [{ do: 'replace', key: 'p', files: [lines('/w/b.ts', [1, 1]), lines('/w/B.ts', [1, 0]), lines('/w/b.ts', [1, 1], [2, 0]), lines('/w/\u00e1.ts', [1, 1]), lines('/w/a-b.ts', [1, 1]), lines('/w/a/b.ts', [1, 1])] }],
  },
];

function snapshot(engine: Engine, store: CoverageStore): object {
  const { covered, total } = store.totals();
  return {
    keys: store.keys(),
    totals: [covered, total],
    summary: summaryJson(store.summary()),
    projects: store.keys().map(key => ({ key, summary: summaryJson(store.summaryOf(key)!) })),
    merged: store.merged().map(e => ({ path: e.path, parts: e.parts.map(p => fileJson(engine, p)), summary: summaryJson(e.summary) })),
  };
}

function replay(engine: Engine, steps: readonly Step[]): object[] {
  const store = new engine.store.CoverageStore();
  let changes = 0;
  store.onDidChange(() => changes++);
  return steps.map(step => {
    changes = 0;
    if (step.do === 'clear') store.clear(step.key);
    else if (step.do === 'move') store.move(step.key, step.to);
    else store[step.do](step.key, step.files.map(f => build(engine, f)));
    return { changes, ...snapshot(engine, store) };
  });
}

const stepJson = (step: Step): object => (step.do === 'clear' || step.do === 'move' ? step : { do: step.do, key: step.key, files: step.files.map(inputJson) });

export function mergeSuite({ posix: engine }: Engines): object {
  const { unionFiles, unionFileLists } = engine.merge;
  return {
    about: 'unionFiles: the parts of one file and their union. unionFileLists: two lists of files. store: steps on one CoverageStore and what it holds after each.',
    unionFiles: UNIONS.map(({ name, parts }) => ({
      name, parts: parts.map(inputJson), expected: failure(() => fileJson(engine, unionFiles(parts.map(p => build(engine, p))))),
    })),
    unionFileLists: LISTS.map(({ name, left, right }) => ({
      name, left: left.map(inputJson), right: right.map(inputJson),
      expected: unionFileLists(left.map(f => build(engine, f)), right.map(f => build(engine, f))).map(f => fileJson(engine, f)),
    })),
    store: STORES.map(({ name, steps }) => ({ name, steps: steps.map(stepJson), expected: replay(engine, steps) })),
  };
}
