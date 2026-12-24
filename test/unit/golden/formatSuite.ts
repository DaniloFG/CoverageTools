import type { DisplayedPercent } from '../../../src/format';
import type { FileSummary } from '../../../src/model';
import { summaryJson } from './coverage';
import type { Engines } from './engine';

const summary = (statements: readonly number[], branches: readonly number[] = [0, 0], declarations: readonly number[] = [0, 0]): FileSummary => ({
  statements: { covered: statements[0], total: statements[1] },
  branches: { covered: branches[0], total: branches[1] },
  declarations: { covered: declarations[0], total: declarations[1] },
});

const SUMMARIES: readonly FileSummary[] = [
  summary([3, 4], [1, 2], [1, 1]), summary([23, 26], [3, 4], [4, 4]), summary([128, 223], [39, 84], [20, 28]), summary([3, 4]), summary([1, 1], [0, 3]), summary([1, 2], [2, 2], [0, 1]),
  summary([0, 0], [1, 2]), summary([0, 0], [0, 0], [1, 4]), summary([0, 0]), summary([0, 5]), summary([99999, 100000]), summary([1, 3]), summary([2, 3], [1, 7], [5, 9]),
];
const MODES = ['totalCoverage', 'statement', 'minimum', 'other'] as const;

/** Values where rounding goes wrong first: exact ties, sums just under them, and just below full coverage. */
const VALUES = [
  0, 1, 0.5, 1 / 3, 2 / 3, 5 / 7, 23 / 26, 30 / 34, 128 / 223, 1 / 32, 3 / 32, 5 / 32, 9 / 32, 0.01005, 0.00005, 0.000049, 0.07125, 0.615,
  0.9999, 0.99994, 0.99995, 0.99999, 1 - 1e-6, 1 - 1e-7, 1 - 1e-8, 0.1, 0.29, 0.57, 0.58, 0.145, 0.0000001,
];

const KEYS = [
  'project:/w/api/Api.Tests.csproj', 'project:/w/a#b/package.json', 'project:C:\\w\\api\\Api.Tests.csproj', 'unowned:/w/api/TestResults#Api|Api.Core', 'unowned:/w/web/coverage#',
  'unowned:/w/C#/Api/TestResults#Api', 'unowned:/w/C#/web/coverage#', 'unowned:/w/x', 'plain', 'plain#x', '',
];

const POSIX_FOLDERS = [
  { name: 'python-pytest', fsPath: '/tmp/ws/samples/python-pytest' }, { name: 'node-jest', fsPath: '/tmp/ws/samples/node-jest' },
  { name: 'web', fsPath: '/repo' }, { name: 'inner', fsPath: '/repo/packages/inner' },
];
const POSIX_LOCATIONS = [
  '/tmp/ws/samples/python-pytest', '/tmp/ws/samples/node-jest/package.json', '/repo/api/Api.Tests/Api.Tests.csproj', '/repo/packages/inner/package.json', '/repo/packages/inner',
  '/repo/packages/inner2/package.json', '/repo-other/package.json', '/elsewhere/coverage', '/repo/..x/package.json', '/Repo/a', '/',
];
const DISK = { name: '', fsPath: '/' };
const WINDOWS_FOLDERS = [{ name: 'api', fsPath: 'C:\\Work\\Api' }, { name: 'web', fsPath: 'C:\\Work\\Api\\Web' }];
const WINDOWS_LOCATIONS = ['c:\\work\\api\\Api.Tests\\Api.Tests.csproj', 'C:\\Work\\Api', 'C:\\Work\\Api\\WEB\\package.json', 'D:\\Work\\Api\\x', 'C:\\Work\\Apis\\x', 'C:\\Work'];

export function formatSuite({ posix, windows }: Engines): object {
  const { coverageFraction, countsText, formatPercent, keyPath } = posix.format;
  return {
    about: 'percent: the fraction of a summary ([covered, total] per kind) in each mode, and how it reads. formatPercent, countsText, keyPath and projectLabel: the argument and the text.',
    percent: SUMMARIES.map(s => ({
      name: countsText(s) || 'nothing to count',
      summary: summaryJson(s),
      expected: Object.fromEntries(MODES.map(mode => {
        const fraction = coverageFraction(s, mode as DisplayedPercent);
        return [mode, { fraction, text: formatPercent(fraction) }];
      })),
    })),
    formatPercent: VALUES.map(value => ({ name: String(value), value, expected: formatPercent(value) })),
    countsText: SUMMARIES.map((s, i) => ({ name: `summary ${i + 1}`, summary: summaryJson(s), expected: countsText(s) })),
    keyPath: KEYS.map(key => ({ name: key, expected: keyPath(key) })),
    projectLabel: [
      ...POSIX_LOCATIONS.map(location => ({ name: location, rules: 'posix', location, folders: POSIX_FOLDERS, expected: posix.format.projectLabel(location, POSIX_FOLDERS) })),
      { name: 'no folder is open', rules: 'posix', location: '/repo/a', folders: [], expected: posix.format.projectLabel('/repo/a', []) },
      { name: 'the folder is the root of a disk, which has no name', rules: 'posix', location: '/', folders: [DISK], expected: posix.format.projectLabel('/', [DISK]) },
      ...WINDOWS_LOCATIONS.map(location => ({ name: location, rules: 'windows', location, folders: WINDOWS_FOLDERS, expected: windows.format.projectLabel(location, WINDOWS_FOLDERS) })),
    ],
  };
}
