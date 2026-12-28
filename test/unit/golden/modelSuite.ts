import { build, callsJson, fileJson, type Call } from './coverage';
import type { Engines } from './engine';

const EOL = 0xffffffff;
const MAX = 0xffffffff;

const CASES: ReadonlyArray<{ name: string; calls: readonly Call[] }> = [
  { name: 'nothing', calls: [] },
  {
    name: 'every kind of record, sorted; the records of one key are all kept',
    calls: [['line', 3, 0], ['line', 1, 2], ['line', 1, 1], ['branch', 1, 0, 0, 1], ['branch', 1, 0, 1, 0], ['declaration', 'f', 1, 0, 0, 0, 3]],
  },
  { name: 'the largest count next to another record of the same line', calls: [['line', 1, MAX], ['line', 1, 5]] },
  {
    name: 'statements sort by start line, start column, end line, end column',
    calls: [
      ['statement', 2, 4, 2, EOL, 1], ['statement', 2, 0, 3, 1, 2], ['statement', 2, 0, 2, 9, 3], ['line', 2, 4],
      ['statement', 2, 0, 2, 10, 5], ['statement', 1, 9, 9, 9, 6], ['statement', 10, 0, 10, 1, 7],
    ],
  },
  {
    name: 'branches sort by line, column, arm and keep the order of equal keys',
    calls: [['branch', 5, 0, 1, 1], ['branch', 2, 3, 0, 0], ['branch', 5, 0, 0, 2], ['branch', 5, 0, 1, 4], ['branch', 10, 0, 0, 1], ['branch', 2, 11, 0, 1]],
  },
  {
    name: 'declarations sort by name and start line only, and names are numbered in that order',
    calls: [
      ['declaration', 'zeta', 1, 0, 2, 1, 1], ['declaration', 'alpha', 9, 2, 10, 1, 0], ['declaration', 'alpha', 3, 0, 4, 1, 2],
      ['declaration', 'zeta', 1, 0, 2, 1, 6], ['declaration', 'alpha', 3, 9, 3, 12, 7], ['declaration', 'alpha', 3, 1, 3, 2, 8],
    ],
  },
  {
    name: 'names sort by UTF-16 code unit, whatever the culture',
    calls: ['Zeta', 'alpha', '_x', '\u00c1rvore', 'a', 'B', '\u00e9clair', 'z', '\uff5e', '\u{1f600}', 'a-b', 'ab', 'A', '', 'i', 'I', '\u0131']
      .map((name, i): Call => ['declaration', name, 1, 0, 1, EOL, i]),
  },
  {
    name: 'fractions are cut off, also when that makes two keys equal',
    calls: [
      ['line', 3, 1], ['line', 3.7, 2], ['branch', 2, 1.5, 0, 1], ['branch', 2, 1, 0.2, 4],
      ['declaration', 'f', 3.7, 0, 4, 1, 1], ['declaration', 'f', 3, 0.9, 4, 1, 2],
    ],
  },
  {
    name: 'places that are not numbers, negative or too large',
    calls: [
      ['line', 5, 1], ['line', NaN, 2], ['line', 2, 3], ['line', -4, 4], ['line', Infinity, 5], ['line', 1e300, 6], ['line', -Infinity, 7],
      ['statement', 1, NaN, 1, 0x1ffffffff, 6], ['branch', NaN, 0, 0, 1], ['branch', 1, 0, 0, 1], ['branch', 1, 0, Infinity, 1],
    ],
  },
  {
    name: 'counts that are fractions, negative, not numbers or too large',
    calls: [2.9, 0.5, -3, NaN, Infinity, -Infinity, 4294967294.5, 4294967295, 4294967295.5, 4294967296, 1e300, 0].map((count, i): Call => ['line', i + 1, count]),
  },
  {
    name: 'many records of few keys keep the order they came in',
    calls: Array.from({ length: 60 }, (_, i): Call => ['line', 1 + ((i * 7) % 3), i]),
  },
  {
    name: 'many declarations of few names keep the order they came in',
    calls: Array.from({ length: 48 }, (_, i): Call => ['declaration', ['m', 'n', 'l'][i % 3], 1 + ((i * 5) % 2), i, 9, 0, i]),
  },
];

const ADDITIONS = [[0, 0], [1, 2], [MAX, 0], [MAX, 1], [MAX - 1, 1], [MAX, MAX], [0x80000000, 0x7fffffff], [0x80000000, 0x80000000]] as const;

export function modelSuite({ posix: engine }: Engines): object {
  return {
    about: 'FileBuilder: the calls made on it, in order, and the file it builds. addCounts: two counts and their sum.',
    files: CASES.map(({ name, calls }) => ({ name, path: '/w/a.ts', calls: callsJson(calls), expected: fileJson(engine, build(engine, { path: '/w/a.ts', calls })) })),
    addCounts: ADDITIONS.map(([a, b]) => ({ name: `${a} + ${b}`, a, b, expected: engine.model.addCounts(a, b) })),
  };
}
