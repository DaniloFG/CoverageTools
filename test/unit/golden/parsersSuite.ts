import { mkdirSync, mkdtempSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import nodePath from 'node:path';
import type { ParseContext } from '../../../src/parsers/types';
import { reportJson } from './coverage';
import type { Engine, Engines } from './engine';
import { failure } from './failure';
import { coberturaCases, istanbulCases, lcovCases, loadCases, resolveCases, type LoadCase, type ReportCase } from './reports';
import { textJson } from './text';

const REPOSITORY = nodePath.join(__dirname, '../../..');

type Context = Pick<ParseContext, 'reportDir' | 'roots'> & { rules?: 'windows'; exists: readonly string[]; realRoots?: readonly string[] };

const POSIX_CODE = ['/w/src/Calc.cs', '/w/py/pkg/mod.py', '/w/src/math.js', '/w/Lib/Greeter.cs', '/w/Lib.Tests/GreeterTests.cs', '/elsewhere/Shared.cs'];

/** Where a report is, the roots, and every file that exists. */
const CONTEXTS: Readonly<Record<string, Context>> = {
  dotnet: { reportDir: '/w/TestResults/x', roots: ['/w'], exists: POSIX_CODE },
  'dotnet on Windows': { rules: 'windows', reportDir: 'C:\\w\\TestResults\\x', roots: ['C:\\w'], exists: ['C:\\w\\src\\Calc.cs', 'C:\\w\\Lib\\Greeter.cs'] },
  'native coverlet': { reportDir: '/w/out', roots: ['/w'], exists: ['/w/App/Service.cs', '/w/App/Service2.cs'] },
  'native mscoverage': { reportDir: '/w/out', roots: ['/w'], exists: ['/w/App/Service.cs', '/w/App/Service2.cs', '/w/M.Tests/T.cs'] },
  node: { reportDir: '/w/coverage', roots: ['/w'], exists: ['/w/src/a.ts', '/w/src/b.ts', '/w/src/a.js', '/w/src/b.js'] },
  'only b': { reportDir: '/w/coverage', roots: ['/w'], exists: ['/w/src/b.ts', '/w/src/b.js'] },
  'two projects': {
    reportDir: '/tmp/run-1', roots: ['/w/node-mocha', '/w/node-nyc'],
    exists: ['/w/node-mocha/src/calc.js', '/w/node-nyc/src/calc.js', '/w/node-nyc/src/only.js'],
  },
  'native jest': { reportDir: '/w/out', roots: ['/w'], exists: ['/w/src/m.js', '/w/src/unused.js'] },
  'native node': { reportDir: '/w/out', roots: ['/w'], exists: ['/w/src/m.js', '/w/src/m.test.js', '/w/src/unused.js'] },
};

const contextOf = ({ reportDir, roots, realRoots, exists }: Context): ParseContext =>
  ({ reportDir, roots, realRoots: realRoots && (() => realRoots), fileExists: p => exists.includes(p) });

type Parse = (engine: Engine) => (text: string, ctx: ParseContext) => ReturnType<Engine['lcov']['parseLcov']>;

async function parsed({ posix, windows }: Engines, cases: readonly ReportCase[], parse: Parse): Promise<object[]> {
  const out: object[] = [];
  for (const { name, context, ...input } of cases) {
    const where = CONTEXTS[context];
    const engine = where.rules === 'windows' ? windows : posix;
    const text = 'report' in input ? readFileSync(nodePath.join(REPOSITORY, input.report), 'utf8') : 'json' in input ? JSON.stringify(input.json) : input.text;
    out.push({
      name, context, ...input, ...('text' in input ? { text: textJson(input.text) } : {}),
      expected: await engine.run(() => failure(() => reportJson(engine, parse(engine)(text, contextOf(where))))),
    });
  }
  return out;
}

const BOMS = { 'utf-8': [], 'utf-8-bom': [0xef, 0xbb, 0xbf], 'utf-16le': [0xff, 0xfe], 'utf-16be': [0xfe, 0xff] } as const;

function encode(text: string, encoding: keyof typeof BOMS): Buffer {
  const body = encoding === 'utf-8' || encoding === 'utf-8-bom' ? Buffer.from(text, 'utf8') : Buffer.from(text, 'utf16le');
  return Buffer.concat([Buffer.from(BOMS[encoding]), encoding === 'utf-16be' ? body.swap16() : body]);
}

/** Reports read from a real directory, which holds `src/a.js` too. */
function loaded({ posix: engine }: Engines, cases: readonly LoadCase[]): object[] {
  return cases.map(({ name, file, text, encoding }) => {
    const root = realpathSync(mkdtempSync(nodePath.join(os.tmpdir(), 'coverage-tools-golden-')));
    try {
      const write = (rel: string, content: string | Buffer): void => {
        mkdirSync(nodePath.dirname(nodePath.join(root, rel)), { recursive: true });
        writeFileSync(nodePath.join(root, rel), content);
      };
      write('src/a.js', '');
      if (text !== undefined) write(file, encode(text, encoding ?? 'utf-8'));
      const expected = failure(() => reportJson(engine, engine.load.loadReport(nodePath.join(root, file), [root])));
      return { name, file, encoding, text: text === undefined ? undefined : textJson(text), expected: JSON.parse(JSON.stringify(expected).split(root).join('${root}')) as object };
    } finally {
      rmSync(root, { recursive: true, force: true });
    }
  });
}

const REPORT_NAMES = [
  'coverage/coverage-final.json', 'out/custom.json', 'coverage/lcov.info', 'coverage.lcov', 'TestResults/g/coverage.cobertura.xml', 'coverage.xml', '.coverage', '/w/py/.coverage',
  'notes.txt', 'C:\\w\\Coverage\\LCOV.INFO', 'C:\\w\\.COVERAGE', '/w/.coverage/notes.txt', '.coverage.host.123', 'x.coverage', 'coverage', 'lcov.info.bak', '.json', 'x.XML', 'a.json/', '',
];

export async function parsersSuite(engines: Engines): Promise<object> {
  const { posix, windows } = engines;
  return {
    about: 'Reports (`report` is a file of the repository, `text` the text itself, `json` a value whose JSON is the text), where they are read (`contexts`) and the model they give.',
    contexts: CONTEXTS,
    cobertura: await parsed(engines, coberturaCases(), e => e.cobertura.parseCobertura),
    istanbul: await parsed(engines, istanbulCases(), e => e.istanbul.parseIstanbul),
    lcov: await parsed(engines, lcovCases(), e => e.lcov.parseLcov),
    load: loaded(engines, loadCases()),
    formatOf: REPORT_NAMES.map(name => ({ name, expected: posix.load.formatOf(name) ?? null })),
    formatPriority: posix.parserTypes.FORMAT_PRIORITY,
    resolve: resolveCases().map(({ name, rules, raw, sources, reportDir, roots, realRoots, exists }) => {
      const engine = rules === 'windows' ? windows : posix;
      const ctx = contextOf({ reportDir, roots, realRoots, exists });
      return {
        name, rules, raw, sources, reportDir, roots, realRoots, exists,
        expected: engine.paths.resolveReportPath(raw, sources, ctx) ?? null,
        expectedPath: engine.paths.expectedPath(raw, sources, ctx),
      };
    }),
  };
}
