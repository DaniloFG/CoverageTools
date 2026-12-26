import type { Ecosystem } from '../../../src/adapters/types';
import type { ReportFormat } from '../../../src/parsers/types';
import type { Folder } from './discoveryCases';

export type Rules = 'posix' | 'windows';
export interface Owner { key: string; dir: string; ecosystem: Ecosystem }

export const WITHIN: ReadonlyArray<readonly [Rules, directory: string, path: string]> = [
  ['posix', '/w', '/w'], ['posix', '/w', '/w/a/b'], ['posix', '/w/', '/w/a/b'], ['posix', '/w', '/wx/a'], ['posix', '/w/a', '/w'], ['posix', '/', '/w/a'], ['posix', '/w', '/W/a'], ['posix', '/w', '/w/../x'],
  ['posix', '/w/./a/../b', '/w//b/c'], ['posix', '/w', '/w/..x/y'], ['posix', '/w', '/w/a\\b'],
  ['windows', 'C:\\w', 'C:\\w\\a'], ['windows', 'C:\\', 'c:\\w'], ['windows', 'C:\\W', 'D:\\W\\a'], ['windows', 'C:\\W', 'c:\\w'], ['windows', 'C:\\W', 'c:/w/A/b'], ['windows', 'C:\\W', 'C:\\W2\\a'], ['windows', 'C:\\W', 'C:\\W\\..\\x'],
  ['windows', 'C:\\\u00c1rea', 'c:\\\u00e1rea\\x'], ['windows', '\\\\server\\share', '\\\\SERVER\\share\\a'], ['windows', '\\\\server\\share', '\\\\server\\share2\\a'],
];

const at = (dir: string, ecosystem: Ecosystem = 'custom', key = dir): Owner => ({ key, dir, ecosystem });
const PYTHON_AND_NODE = [at('/w', 'python', 'python'), at('/w', 'node', 'node')];
const DOTNET_AND_NODE = [at('/w', 'dotnet', 'dotnet'), at('/w', 'node', 'node')];
/** Reports named as the tools of .NET, of Node and of Python name them. */
const NAMED: ReadonlyArray<readonly [report: string, format: ReportFormat]> = [
  ['TestResults/g1/coverage.cobertura.xml', 'cobertura'], ['TestResults/g1/ana_PC_2026-12-24.03_29_15.cobertura.xml', 'cobertura'], ['TestResults/g1/coverage.info', 'lcov'],
  ['coverage/coverage-final.json', 'istanbul'], ['coverage/lcov.info', 'lcov'], ['coverage/cobertura-coverage.xml', 'cobertura'],
  ['coverage.xml', 'cobertura'], ['coverage.lcov', 'lcov'], ['.coverage', 'coveragepy'],
];

export const OWNERS: ReadonlyArray<{ name: string; rules: Rules; report: string; format?: ReportFormat; projects: readonly Owner[] }> = [
  { name: 'the nearest project above', rules: 'posix', report: '/w/api/Tests/TestResults/g1/coverage.cobertura.xml', projects: [at('/w/api/Tests'), at('/w/api')] },
  { name: 'the nearest project above, in the other order', rules: 'posix', report: '/w/api/Tests/TestResults/g1/coverage.cobertura.xml', projects: [at('/w'), at('/w/api'), at('/w/api/Tests')] },
  { name: 'above a nested project', rules: 'posix', report: '/w/api/coverage/lcov.info', projects: [at('/w/api/Tests'), at('/w/api')] },
  { name: 'in the directory of the project', rules: 'posix', report: '/w/api/coverage.xml', projects: [at('/w/api')] },
  { name: 'a project in another directory', rules: 'posix', report: '/w/web/coverage/lcov.info', projects: [at('/w/api')] },
  { name: 'a directory whose name begins like that of the project', rules: 'posix', report: '/w/api2/coverage/lcov.info', projects: [at('/w/api')] },
  { name: 'no project', rules: 'posix', report: '/w/coverage/lcov.info', projects: [] },
  { name: 'another letter case', rules: 'posix', report: '/w/API/coverage/lcov.info', projects: [at('/w/api')] },
  { name: 'another letter case, Windows', rules: 'windows', report: 'c:\\work\\api\\tests\\TestResults\\g\\coverage.cobertura.xml', projects: [at('C:\\Work\\Api'), at('C:\\Work\\Api\\Tests')] },
  { name: 'forward slashes, Windows', rules: 'windows', report: 'C:/Work/API/coverage/lcov.info', projects: [at('C:\\Work\\Api'), at('C:\\Work\\Api\\Tests')] },
  { name: 'a directory whose name begins like that of the project, Windows', rules: 'windows', report: 'C:\\Work\\Api2\\coverage\\lcov.info', projects: [at('C:\\Work\\Api'), at('C:\\Work\\Api\\Tests')] },
  ...(['lcov', 'istanbul', 'coveragepy', 'cobertura'] as const).map(format => ({ name: `Python and Node in one directory, ${format}`, rules: 'posix' as const, report: '/w/out/report', format, projects: PYTHON_AND_NODE })),
  { name: 'Python and Node in one directory, an unknown format', rules: 'posix', report: '/w/out/report', projects: PYTHON_AND_NODE },
  ...(['lcov', 'cobertura'] as const).map(format => ({ name: `.NET and Node in one directory, ${format}`, rules: 'posix' as const, report: '/w/out/report', format, projects: DOTNET_AND_NODE })),
  { name: 'two Node projects in one directory', rules: 'posix', report: '/w/lcov.info', format: 'lcov', projects: [at('/w', 'node', 'b'), at('/w', 'python', 'c'), at('/w', 'node', 'a')] },
  { name: 'the format does not matter when one project is nearest', rules: 'posix', report: '/w/api/lcov.info', format: 'lcov', projects: [at('/w', 'node'), at('/w/api', 'python')] },
  { name: 'no project of the format in the nearest directory', rules: 'posix', report: '/w/lcov.info', format: 'lcov', projects: [at('/w', 'python', 'python'), at('/w', 'dotnet', 'dotnet')] },
  ...NAMED.map(([report, format]) => ({ name: `Python, .NET and Node in one directory, ${report}`, rules: 'posix' as const, report: `/w/${report}`, format, projects: [PYTHON_AND_NODE[0], ...DOTNET_AND_NODE] })),
  { name: 'a name in another letter case, Windows', rules: 'windows', report: 'C:\\w\\TestResults\\g\\Coverage.Cobertura.XML', format: 'cobertura', projects: [at('C:\\w', 'node', 'node'), at('C:\\w', 'dotnet', 'dotnet')] },
  { name: 'a name that ends almost like one of .NET', rules: 'posix', report: '/w/x-cobertura.xml', format: 'cobertura', projects: DOTNET_AND_NODE },
  ...(['coverage.xml', 'coverage.lcov'] as const).map(report => ({ name: `no Python project in the directory, ${report}`, rules: 'posix' as const, report: `/w/${report}`, format: report === 'coverage.xml' ? 'cobertura' as const : 'lcov' as const, projects: DOTNET_AND_NODE })),
  { name: 'two .NET projects and a Node one in one directory', rules: 'posix', report: '/w/TestResults/g1/coverage.cobertura.xml', format: 'cobertura', projects: [at('/w', 'dotnet', 'b'), at('/w', 'node', 'node'), at('/w', 'dotnet', 'a')] },
  { name: 'the name does not matter when one project is nearest', rules: 'posix', report: '/w/api/coverage.xml', format: 'cobertura', projects: [at('/w', 'python'), at('/w/api', 'node')] },
];

export const RESULTS: ReadonlyArray<readonly [Rules, report: string]> = [
  ['posix', '/w/TestResults/3f2a9c1e-0b7d-4c55-9a1e-2f3b4c5d6e7f/coverage.cobertura.xml'], ['posix', '/w/TestResults/coverage.cobertura.xml'], ['posix', '/w/coverage/lcov.info'], ['posix', '/w/TestResults/a/TestResults/b/c/x.cobertura.xml'],
  ['posix', '/w/testresults/g/coverage.cobertura.xml'], ['posix', '/w/TestResults.old/g/coverage.cobertura.xml'], ['posix', '/TestResults/coverage.xml'], ['posix', '/coverage.xml'],
  ['windows', 'C:\\w\\testresults\\g\\coverage.cobertura.xml'], ['windows', 'C:\\w\\TestResults\\a\\b\\coverage.cobertura.xml'], ['windows', 'C:\\w\\coverage\\lcov.info'], ['windows', 'C:\\coverage.xml'], ['windows', '\\\\server\\share\\TestResults\\g\\coverage.xml'],
];

/** Hits by line, by path relative to the root. */
export type Lines = Readonly<Record<string, ReadonlyArray<readonly [line: number, hits: number]>>>;
export interface Report { files: Lines; signature?: string; dropped?: number }
export interface Failed { error: { type: 'ReportParseError' | 'NotCoverageReportError' | 'Error'; message: string } }

const ONE_FILE: Lines = { 'one/a.js': [[1, 1], [2, 0]] };

export const APPLIED: ReadonlyArray<{ name: string } & Report> = [
  { name: 'files', files: ONE_FILE, dropped: 0 },
  { name: 'files, and others that were not found', files: ONE_FILE, dropped: 2 },
  { name: 'none of the files was found', files: {}, dropped: 3 },
  { name: 'no file at all', files: {}, dropped: 0 },
];

export const PATHS: ReadonlyArray<{ rules: Rules; folders: readonly Folder[]; paths: readonly string[] }> = [
  {
    rules: 'posix', folders: [{ path: '/w' }, { path: '/w/inner', settings: { exclude: ['**/gen/**', 'top.js'] } }],
    paths: [
      '/w/src/a.ts', '/w/a', '/w', '/w/inner/lib/b.py', '/w/inner', '/w/inner2/x', '/wx/a', '/x', '/W/a', '/w/.git/index', '/w/.git', '/w/sub/.git/refs/heads/x', '/w/inner/.git', '/w/.github/workflows/ci.yml', '/w/a.git/x', '/w/.gitignore',
      '/w/node_modules/p/i.js', '/w/node_modules', '/w/bin/Debug/x.dll', '/w/a/obj/y.json', '/w/binary/x', '/w/gen/x.ts', '/w/inner/gen/x.ts', '/w/inner/node_modules/p/i.js', '/w/inner/top.js', '/w/inner/a/top.js', '/w/build/lib/x.py', '/w/build/x.py',
    ],
  },
  { rules: 'windows', folders: [{ path: 'C:\\Work' }, { path: 'c:\\work\\Inner' }], paths: ['C:\\Work\\src\\a.ts', 'c:\\WORK\\src\\A.ts', 'C:\\Work\\inner\\b.py', 'C:\\Work2\\a', 'C:\\Work\\bin\\x.dll', 'C:\\Work\\.git\\index', 'c:\\work', 'D:\\Work\\a'] },
];

/** What a reading of a report gives, and how long it takes. */
export type Reading = (Report | Failed) & { takes?: number };
export type SequenceEvent =
  /** The file is written; `reads`: what each reading of it gives from then on, the last one for all that follow. */
  | { at: number; written: string; reads?: readonly Reading[] }
  /** A folder is created, or moved in, with files in it that were written before: there is one event, that of the folder. */
  | { at: number; folder: string; holding: Readonly<Record<string, { written: number; reads?: readonly Reading[] }>> }
  | { at: number; deleted: string }
  /** A run of a project of `projects`, by its key, that ends at `until` with this report. */
  | { at: number; run: string; target: 'full' | 'partial'; report: Report; until: number }
  /** A search for projects ends with those of `projects` that have these keys. Nothing is known before the first one. */
  | { at: number; found: readonly string[] }
  /** The user clears the coverage. */
  | { at: number; cleared: true }
  | { at: number; dispose: true };

export interface WatchedProject { key: string; dir: string; ecosystem: Ecosystem }
export interface Sequence {
  name: string;
  /** `one` and `two` with the default settings when omitted. */
  folders?: readonly Folder[];
  /** Known from the beginning, unless one of the events is a search that ends. */
  projects?: readonly WatchedProject[];
  events: readonly SequenceEvent[];
}

const lines = (path: string, ...hits: number[]): Lines => ({ [path]: hits.map((h, i) => [i + 1, h] as const) });
const report = (files: Lines, more: Omit<Report, 'files'> = {}): Report => ({ files, ...more });
const wrote = (at: number, written: string, ...reads: Reading[]): SequenceEvent => ({ at, written, reads: reads.length === 0 ? undefined : reads });
/** The file `coverage/lcov.info` of `count` numbered folders in `folder`. */
const numbered = (folder: string, count: number, file: { written: number; reads?: readonly Reading[] }): Record<string, { written: number; reads?: readonly Reading[] }> =>
  Object.fromEntries(Array.from({ length: count }, (_, i) => [`${folder}/${String(i + 1).padStart(2, '0')}/coverage/lcov.info`, file]));
const runs = (at: number, until: number, run: string, target: 'full' | 'partial', given: Report): SequenceEvent => ({ at, run, target, report: given, until });
const found = (at: number, ...keys: string[]): SequenceEvent => ({ at, found: keys });
const failed = (type: Failed['error']['type'], message: string): Failed => ({ error: { type, message } });
const TRUNCATED = failed('ReportParseError', 'unexpected end');

const A = report(lines('one/a.js', 1, 0));
const B = report(lines('one/a.js', 0, 2, 5));
const TWO = report(lines('two/b.js', 3));
const LCOV = 'one/coverage/lcov.info';
const WEB: WatchedProject = { key: 'web', dir: 'one/web', ecosystem: 'node' };
const API: WatchedProject = { key: 'api', dir: 'one/api', ecosystem: 'dotnet' };
const SHARED: readonly WatchedProject[] = [{ key: 'python', dir: 'one', ecosystem: 'python' }, { key: 'node', dir: 'one', ecosystem: 'node' }];
const DOTNET: WatchedProject = { key: 'dotnet', dir: 'one', ecosystem: 'dotnet' };
const WEB_LCOV = 'one/web/coverage/lcov.info';
const WEB_FINAL = 'one/web/coverage/coverage-final.json';
const WEB_XML = 'one/web/coverage.xml';
const web = (...hits: number[]): Report => report(lines('one/web/w.js', ...hits));

export const SEQUENCES: readonly Sequence[] = [
  { name: 'a report is read once it has been quiet for 750 ms', events: [wrote(0, LCOV, A), wrote(500, LCOV, A), wrote(1_249, LCOV, B)] },
  { name: 'a later report replaces the earlier one', events: [wrote(0, LCOV, report({ ...lines('one/a.js', 1, 0), ...lines('one/gone.js', 1) })), wrote(5_000, LCOV, B)] },
  { name: 'reports in two directories wait each by itself', events: [wrote(0, LCOV, A), wrote(400, 'two/coverage/lcov.info', TWO)] },
  { name: 'the best format of one directory', events: [wrote(0, 'one/coverage/coverage-final.json', A), wrote(0, 'one/coverage/cobertura-coverage.xml', B), wrote(0, LCOV, B)] },
  { name: 'the best format of a project, wherever the reports are', projects: [WEB], events: [wrote(0, 'one/web/coverage.xml', web(1)), wrote(0, WEB_LCOV, web(2)), wrote(100, 'one/web/packages/x/coverage/lcov.info', web(3))] },
  {
    name: 'the last report of a project in one format', projects: [API],
    events: [wrote(0, 'one/api/TestResults/g1/coverage.cobertura.xml', report(lines('one/api/1.cs', 1))), wrote(0, 'one/api/TestResults/g2/coverage.cobertura.xml', report(lines('one/api/2.cs', 1))), wrote(10, 'one/api/TestResults/g1/coverage.cobertura.xml', report(lines('one/api/1.cs', 1)))],
  },
  {
    name: 'every results directory no project owns, what they cover is the same',
    events: [
      wrote(0, 'one/TestResults/1111/coverage.cobertura.xml', report(lines('one/A.cs', 1), { signature: 'Api' })), wrote(0, 'one/TestResults/2222/first.cobertura.xml', report(lines('one/B.cs', 1), { signature: 'Api' })),
      wrote(0, 'one/TestResults/2222/second.cobertura.xml', report(lines('one/A.cs', 0, 4), { signature: 'Api' })),
    ],
  },
  {
    name: 'every results directory no project owns, what they cover differs',
    events: [wrote(0, 'one/TestResults/1111/coverage.cobertura.xml', report(lines('one/A.cs', 1), { signature: 'Api' })), wrote(0, 'one/TestResults/2222/coverage.cobertura.xml', report(lines('one/B.cs', 0), { signature: 'Web|Core' }))],
  },
  {
    name: 'the results directory written last is read last, each in its best format',
    events: [
      wrote(0, 'one/TestResults/1/coverage.cobertura.xml', A), wrote(0, 'one/TestResults/2/coverage.cobertura.xml', B), wrote(100, 'one/TestResults/1/coverage.lcov', B), wrote(200, 'one/TestResults/1/coverage.cobertura.xml', A),
    ],
  },
  { name: 'a file that is no coverage report', events: [wrote(0, 'one/coverage.xml', failed('NotCoverageReportError', 'not a report'))] },
  { name: 'a report that cannot be read is read once more after a second', events: [wrote(0, LCOV, TRUNCATED)] },
  { name: 'a report that can be read the second time', events: [wrote(0, LCOV, TRUNCATED, A)] },
  { name: 'a report written again before the second attempt', events: [wrote(0, LCOV, TRUNCATED), wrote(1_500, LCOV, A)] },
  { name: 'a report written again while it is read, and cannot be', events: [wrote(0, LCOV, { ...TRUNCATED, takes: 500 }), wrote(1_000, LCOV, A)] },
  { name: 'another report of the project is written while one is read that cannot be', projects: [WEB], events: [wrote(0, WEB_LCOV, { ...TRUNCATED, takes: 2_000 }, web(1)), wrote(1_000, WEB_FINAL, web(2))] },
  { name: 'only the report that could not be read is read again', events: [wrote(0, 'one/TestResults/1/coverage.cobertura.xml', A), wrote(0, 'one/TestResults/2/coverage.cobertura.xml', TRUNCATED, B)] },
  { name: 'any other failure', events: [wrote(0, LCOV, failed('Error', 'access denied'))] },
  { name: 'none of the files is found: the earlier coverage stays', events: [wrote(0, LCOV, A), wrote(1_000, LCOV, report({}, { dropped: 4 }))] },
  { name: 'none of the files is found, without earlier coverage', events: [wrote(0, LCOV, report({}, { dropped: 1 }))] },
  { name: 'some of the files are not found', events: [wrote(0, LCOV, report(lines('one/a.js', 7), { dropped: 2 }))] },
  { name: 'a report that is deleted', events: [wrote(0, LCOV, A), { at: 2_000, deleted: LCOV }] },
  { name: 'a report without files', events: [wrote(0, LCOV, A), wrote(1_000, LCOV, report({}))] },
  {
    name: 'Python and Node projects in one directory', projects: SHARED,
    events: [wrote(0, LCOV, A), wrote(0, 'one/coverage.xml', report(lines('one/b.py', 1))), wrote(2_000, 'one/coverage.xml', report(lines('one/c.py', 1))), wrote(4_000, 'one/coverage/coverage-final.json', B)],
  },
  { name: 'the nearest project', projects: [{ key: 'root', dir: 'one', ecosystem: 'node' }, WEB], events: [wrote(0, WEB_LCOV, web(1)), wrote(0, LCOV, A), wrote(0, 'two/coverage/lcov.info', TWO)] },
  { name: 'a file two projects cover', projects: [WEB, API], events: [wrote(0, WEB_LCOV, report(lines('one/shared.ts', 1, 0))), wrote(0, 'one/api/coverage.xml', report(lines('one/shared.ts', 2, 0, 1)))] },
  {
    name: 'while a project is run its reports are left alone, those of the others are not', projects: [WEB, API],
    events: [runs(0, 3_000, 'web', 'full', web(1, 1)), wrote(1_000, WEB_LCOV, web(9)), wrote(1_000, 'one/api/coverage.xml', report(lines('one/api/1.cs', 1))), wrote(1_000, 'two/coverage/lcov.info', TWO)],
  },
  {
    name: 'two projects in one directory: a report that may be of either is left alone while one of them is run', projects: [DOTNET, SHARED[1]],
    events: [
      runs(0, 1_000, 'dotnet', 'full', report(lines('one/b.cs', 1))), wrote(500, 'one/coverage.xml', report(lines('one/b.cs', 9))),
      runs(10_000, 11_000, 'node', 'full', A), wrote(12_000, 'one/coverage.xml', report(lines('one/b.cs', 9))), wrote(13_000, 'one/coverage.xml', report(lines('one/c.cs', 1))),
    ],
  },
  {
    name: 'two .NET projects in one directory, next to a Node one', projects: [DOTNET, SHARED[1], { key: 'dotnet2', dir: 'one', ecosystem: 'dotnet' }],
    events: [
      runs(0, 1_000, 'dotnet2', 'full', report(lines('one/b.cs', 1))), wrote(500, 'one/TestResults/g1/coverage.cobertura.xml', report(lines('one/b.cs', 9))),
      runs(10_000, 11_000, 'node', 'full', A), wrote(10_500, 'one/TestResults/g2/coverage.cobertura.xml', report(lines('one/c.cs', 1))),
    ],
  },
  {
    name: 'two projects in one directory: a report is left alone while its project is run, not while the other is', projects: SHARED,
    events: [
      runs(0, 1_000, 'python', 'full', report(lines('one/b.py', 1))), wrote(500, 'one/coverage.xml', report(lines('one/b.py', 9))),
      runs(10_000, 11_000, 'node', 'full', A), wrote(12_000, 'one/coverage.xml', report(lines('one/b.py', 9))), wrote(13_000, 'one/coverage.xml', report(lines('one/c.py', 1))),
    ],
  },
  {
    name: 'Python, Node and .NET projects in one directory, each with a Cobertura report', projects: [...SHARED, DOTNET],
    events: [wrote(0, 'one/coverage.xml', report(lines('one/b.py', 1))), wrote(0, 'one/coverage/cobertura-coverage.xml', A), wrote(0, 'one/TestResults/g1/coverage.cobertura.xml', report(lines('one/b.cs', 1)))],
  },
  {
    name: 'two projects in one directory, each with its report in several formats', projects: SHARED,
    events: [
      wrote(0, 'one/coverage/coverage-final.json', A), wrote(0, LCOV), wrote(0, 'one/coverage/cobertura-coverage.xml'),
      wrote(0, 'one/coverage.lcov'), wrote(0, 'one/coverage.xml', report(lines('one/b.py', 1))),
    ],
  },
  {
    name: 'two projects in one directory: a report, a full run of its project, and the report of that run after the two seconds', projects: SHARED,
    events: [
      wrote(0, LCOV, A), wrote(0, 'one/coverage.lcov', report(lines('one/b.py', 1, 0))),
      runs(5_000, 6_000, 'python', 'full', report(lines('one/b.py', 0, 1, 1))), wrote(5_900, 'one/coverage.lcov'), wrote(8_000, 'one/coverage.lcov', report(lines('one/b.py', 0, 1, 1))),
    ],
  },
  { name: 'two projects in one directory: a report that can only be of the one that is not run is read', projects: SHARED, events: [runs(0, 3_000, 'python', 'full', report(lines('one/b.py', 1))), wrote(500, LCOV, A)] },
  { name: 'reports written less than two seconds after a run are left alone', projects: [WEB], events: [runs(0, 1_000, 'web', 'full', web(1)), wrote(2_999, WEB_FINAL, web(8)), wrote(3_000, WEB_LCOV, web(9))] },
  {
    name: 'a second run before those two seconds are over', projects: [WEB],
    events: [runs(0, 1_000, 'web', 'full', web(1)), runs(2_500, 6_000, 'web', 'full', web(2)), wrote(3_100, WEB_LCOV, web(7)), wrote(7_999, WEB_FINAL, web(8)), wrote(8_000, WEB_LCOV, web(9))],
  },
  { name: 'two runs of a project at the same time', projects: [WEB], events: [runs(0, 3_000, 'web', 'full', web(1)), runs(1_000, 2_000, 'web', 'partial', web(2)), wrote(4_500, WEB_LCOV, web(9))] },
  { name: 'a report that waits when a run starts is dropped', projects: [WEB], events: [wrote(0, WEB_LCOV, web(9)), runs(500, 1_000, 'web', 'full', web(1))] },
  { name: 'a second attempt that waits when a run starts is dropped', projects: [WEB], events: [wrote(0, WEB_LCOV, TRUNCATED, web(9)), runs(1_000, 1_100, 'web', 'full', web(1))] },
  {
    name: 'a full run replaces, a partial one adds, a report replaces', projects: [WEB],
    events: [
      wrote(0, WEB_LCOV, report({ ...lines('one/web/w.js', 1, 0), ...lines('one/web/old.js', 1) })), runs(1_000, 2_000, 'web', 'partial', report({ ...lines('one/web/w.js', 2, 3), ...lines('one/web/new.js', 0) })),
      runs(5_000, 6_000, 'web', 'full', web(1, 0, 0)), runs(7_000, 8_000, 'web', 'partial', web(1, 1)), wrote(20_000, WEB_LCOV, web(4)),
    ],
  },
  { name: 'a partial run without earlier coverage', projects: [WEB], events: [runs(0, 100, 'web', 'partial', web(1, 0))] },
  { name: 'a report that is written while another of the project is read', projects: [WEB], events: [wrote(0, WEB_LCOV, { ...web(1), takes: 2_000 }), wrote(1_000, WEB_FINAL, web(2))] },
  { name: 'reports of two projects are read at the same time', projects: [WEB, API], events: [wrote(0, WEB_LCOV, { ...web(1), takes: 2_000 }), wrote(100, 'one/api/coverage.xml', report(lines('one/api/1.cs', 1)))] },
  { name: 'a folder where reports are not watched', folders: [{ path: 'one', settings: { watchEnabled: false } }, { path: 'two' }], events: [wrote(0, LCOV, A), wrote(0, 'two/coverage/lcov.info', TWO)] },
  { name: 'a folder with its own report globs', folders: [{ path: 'one', settings: { watchGlobs: ['out/*.xml', '**/x.info'] } }], events: [wrote(0, LCOV, A), wrote(0, 'one/out/r.xml', A), wrote(2_000, 'one/a/out/r.xml', B), wrote(4_000, 'one/a/b/x.info', B)] },
  { name: 'a folder without report globs', folders: [{ path: 'one', settings: { watchGlobs: [] } }], events: [wrote(0, LCOV, A)] },
  {
    name: 'excluded paths, the .git directory, paths in no folder and files that are no reports',
    events: ['one/node_modules/p/coverage/lcov.info', 'one/.git/coverage/lcov.info', 'three/coverage/lcov.info', 'one/src/a.js', 'one/lcov.info', 'one/LICENSE'].map(path => wrote(0, path)),
  },
  { name: 'a folder in another one', folders: [{ path: 'one' }, { path: 'one/inner', settings: { watchGlobs: ['*.xml'] } }], events: [wrote(0, 'one/inner/r.xml', A), wrote(2_000, 'one/inner/coverage/lcov.info', B), wrote(4_000, 'one/r.xml', B)] },
  { name: 'a folder that is created with a report in it', events: [{ at: 0, folder: 'one/coverage', holding: { [LCOV]: { written: 0, reads: [A] }, 'one/coverage/other.info': { written: 0 } } }] },
  { name: 'a folder and the report in it, each with its event', events: [{ at: 0, folder: 'one/coverage', holding: { [LCOV]: { written: 0, reads: [A] } } }, wrote(100, LCOV, B)] },
  {
    name: 'folders created one in the other, with an excluded one',
    events: [
      { at: 0, folder: 'one/out', holding: { 'one/out/coverage/lcov.info': { written: 0, reads: [A] }, 'one/out/node_modules/p/coverage/lcov.info': { written: 0 } } },
      { at: 100, folder: 'one/out/coverage', holding: {} }, { at: 200, folder: 'one/out/node_modules', holding: {} },
    ],
  },
  { name: 'a folder in an excluded one or in the .git directory', events: ['one/node_modules/p/coverage', 'one/.git/coverage'].map(folder => ({ at: 0, folder, holding: { [`${folder}/lcov.info`]: { written: 0 } } })) },
  {
    name: 'of a folder that is moved in, the reports of the last minute are read',
    events: [{ at: 0, folder: 'one/my.results', holding: { 'one/my.results/a/coverage/lcov.info': { written: -59_250, reads: [A] }, 'one/my.results/b/coverage/lcov.info': { written: -59_251 } } }],
  },
  { name: 'a recent report after 50 old ones', events: [{ at: 0, folder: 'one/moved', holding: { ...numbered('one/moved', 50, { written: -300_000 }), 'one/moved/new/coverage/lcov.info': { written: 0, reads: [A] } } }] },
  { name: 'at most 50 reports of a folder are read', events: [{ at: 0, folder: 'one/moved', holding: numbered('one/moved', 51, { written: 0, reads: [failed('NotCoverageReportError', 'not a report')] }) }] },
  { name: 'a report written during the first search is read after it, and is of its project', projects: [WEB], events: [wrote(0, WEB_LCOV, web(1, 1, 1)), found(5_000, 'web'), runs(10_000, 11_000, 'web', 'full', web(1, 0, 0))] },
  { name: 'the first search finds no project for a report', projects: [WEB], events: [wrote(0, LCOV, A), found(5_000)] },
  {
    name: 'of the reports written during the first search, one of each project', projects: [WEB, API],
    events: [
      wrote(0, WEB_FINAL, web(1)), wrote(0, WEB_LCOV), wrote(700, WEB_XML), wrote(2_000, 'one/api/TestResults/2/coverage.cobertura.xml', report(lines('one/api/1.cs', 1))),
      wrote(2_000, 'one/api/TestResults/1/coverage.cobertura.xml'), wrote(3_000, 'one/api/TestResults/2/coverage.cobertura.xml', report(lines('one/api/1.cs', 2))), found(5_000, 'web', 'api'),
    ],
  },
  {
    name: 'of the reports a project wrote one after the other during the first search, the last one, though another project never let it be quiet', projects: [WEB, API],
    events: [
      wrote(0, WEB_FINAL, web(1, 1, 1, 1)), wrote(700, 'one/api/coverage.xml'), wrote(1_400, 'one/api/coverage.xml', report(lines('one/api/1.cs', 1))), wrote(2_100, WEB_LCOV, web(1, 0, 0, 0)), found(5_000, 'web', 'api'),
    ],
  },
  { name: 'a report that takes more than 750 ms to write during the first search came together with the one before it', projects: [WEB], events: [wrote(0, WEB_FINAL, web(1, 1)), wrote(500, WEB_LCOV), wrote(1_000, WEB_LCOV), wrote(1_500, WEB_LCOV), found(5_000, 'web')] },
  {
    name: 'of the reports no project owns written one after the other during the first search, the last one of each results directory',
    events: [
      wrote(0, 'one/TestResults/1/coverage.cobertura.xml', A), wrote(0, 'one/TestResults/2/coverage.cobertura.xml', report(lines('one/b.js', 1), { signature: 'Api' })), wrote(3_000, 'one/TestResults/1/coverage.lcov', B), found(5_000),
    ],
  },
  { name: 'a report in another format right after the first search', projects: [WEB], events: [wrote(0, WEB_FINAL, web(1, 1)), found(5_000, 'web'), wrote(5_500, WEB_LCOV, web(1, 0))] },
  { name: 'reports in two formats, right before the end of the first search and right after it', projects: [WEB], events: [wrote(4_900, WEB_FINAL, web(1, 1)), found(5_000, 'web'), wrote(5_500, WEB_LCOV)] },
  { name: 'a report that is written again after the first search', projects: [WEB], events: [wrote(0, WEB_LCOV, web(1)), found(5_000, 'web'), wrote(5_500, WEB_LCOV, web(2))] },
  { name: 'a run that starts when the first search ends', projects: [WEB], events: [wrote(0, WEB_LCOV), found(5_000, 'web'), runs(5_000, 6_000, 'web', 'full', web(1))] },
  { name: 'a folder that is created during the first search', projects: [WEB], events: [{ at: 0, folder: 'one/web/coverage', holding: { [WEB_LCOV]: { written: 0, reads: [web(1)] } } }, found(100_000, 'web')] },
  {
    name: 'a project that is found after its report was read', projects: [WEB],
    events: [found(0), wrote(0, WEB_LCOV, web(1, 1, 1)), found(5_000, 'web'), runs(6_000, 7_000, 'web', 'full', web(1, 0, 0)), wrote(10_000, WEB_LCOV, web(0, 0, 1))],
  },
  { name: 'a partial run of a project that was found after its report was read', projects: [WEB], events: [found(0), wrote(0, WEB_LCOV, web(1, 0, 0)), found(5_000, 'web'), runs(6_000, 7_000, 'web', 'partial', web(0, 1, 0))] },
  {
    name: 'a project that is found after several of its reports were read has the last one', projects: [WEB],
    events: [found(0), wrote(0, WEB_LCOV, web(1)), wrote(1_000, WEB_XML, web(2, 2)), wrote(2_000, WEB_LCOV, web(3)), wrote(3_000, 'two/coverage/lcov.info', TWO), found(5_000, 'web')],
  },
  {
    name: 'two projects in one directory that are found after their reports were read', projects: SHARED,
    events: [found(0), wrote(0, LCOV, A), wrote(0, 'one/coverage.xml', report(lines('one/b.py', 1))), found(5_000, 'python', 'node')],
  },
  { name: 'a project that is found while its report is read', projects: [WEB], events: [found(0), wrote(0, WEB_LCOV, { ...web(1), takes: 2_000 }), found(1_500, 'web')] },
  {
    name: 'a report read while its project was not known does not take the place of a run that ended after it', projects: [WEB],
    events: [found(0, 'web'), runs(1_000, 4_000, 'web', 'full', web(1, 0)), found(1_500), wrote(2_000, WEB_LCOV, web(9, 9)), found(5_000, 'web')],
  },
  { name: 'a report read while its project was not known takes the place of the earlier one', projects: [WEB], events: [found(0, 'web'), wrote(0, WEB_LCOV, web(1, 1)), found(1_500), wrote(2_000, WEB_LCOV, web(0, 2)), found(5_000, 'web')] },
  { name: 'cleared during the first search', projects: [WEB], events: [wrote(0, WEB_LCOV), { at: 1_000, cleared: true }, wrote(2_000, 'one/api/coverage.xml', report(lines('one/api/1.cs', 1))), found(5_000, 'web'), wrote(10_000, WEB_LCOV, web(1))] },
  { name: 'cleared before the project of a report that was read is found', projects: [WEB], events: [found(0), wrote(0, WEB_LCOV, web(1)), { at: 2_000, cleared: true }, found(5_000, 'web')] },
  { name: 'the end during the first search', projects: [WEB], events: [wrote(0, WEB_LCOV), { at: 1_000, dispose: true }, found(5_000, 'web')] },
  { name: 'nothing is read after the end', events: [wrote(0, LCOV, A), { at: 700, dispose: true }] },
  { name: 'nothing is kept of what is read at the end', events: [wrote(0, LCOV, { ...A, takes: 1_000 }), { at: 1_000, dispose: true }] },
];
