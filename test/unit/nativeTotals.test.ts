import { readFileSync } from 'node:fs';
import path from 'node:path';
import { expect, test } from 'vitest';
import { unionFileLists } from '../../src/merge';
import { summarize, type FileCoverageData, type FileSummary } from '../../src/model';
import { parseCobertura } from '../../src/parsers/cobertura';
import { parseIstanbul } from '../../src/parsers/istanbul';
import { parseLcov } from '../../src/parsers/lcov';
import type { ParseContext } from '../../src/parsers/types';
import { toDetails } from '../../src/details';

/**
 * Reports written by the real tools for code with async methods, iterators, lambdas, a source generator
 * and several functions on one line. What the extension counts must be what each tool itself printed.
 */
const fixture = (name: string): string => readFileSync(path.join(__dirname, '..', 'fixtures', 'native', name), 'utf8');
/** Every file exists but the generated one, which the compiler never writes to disk. */
const ctx: ParseContext = {
  reportDir: '/w/out', roots: ['/w'], path: path.posix,
  fileExists: p => p.startsWith('/w/') && !p.startsWith('/w/out/') && !p.endsWith('.g.cs'),
};

function totals(files: readonly FileCoverageData[]): FileSummary {
  const sum: FileSummary = { statements: { covered: 0, total: 0 }, branches: { covered: 0, total: 0 }, declarations: { covered: 0, total: 0 } };
  for (const file of files) {
    const s = summarize(file);
    for (const kind of ['statements', 'branches', 'declarations'] as const) {
      sum[kind].covered += s[kind].covered;
      sum[kind].total += s[kind].total;
    }
  }
  return sum;
}

const COVERLET: FileSummary = {
  // lines-covered/lines-valid and branches-covered/branches-valid of the report; 20 of 28 methods.
  statements: { covered: 128, total: 223 }, branches: { covered: 39, total: 84 }, declarations: { covered: 20, total: 28 },
};

test('coverlet: lines, branches and methods are the ones coverlet reports', () => {
  expect(totals(parseCobertura(fixture('coverlet.cobertura.xml'), ctx).files)).toEqual(COVERLET);
});

test('Microsoft Code Coverage: lines and branches are the ones of the report', () => {
  const t = totals(parseCobertura(fixture('mscoverage.cobertura.xml'), ctx).files);
  expect(t.statements).toEqual({ covered: 143, total: 244 });
  expect(t.branches).toEqual({ covered: 46, total: 92 });
});

test('Jest: statements, branches and functions are the ones of its summary', () => {
  const native = (JSON.parse(fixture('jest-summary.json')) as Record<string, Record<string, { covered: number; total: number }>>).total;
  const pick = (k: string) => ({ covered: native[k].covered, total: native[k].total });
  expect(totals(parseIstanbul(fixture('jest-final.json'), ctx).files))
    .toEqual({ statements: pick('statements'), branches: pick('branches'), declarations: pick('functions') });
});

test('node --test: lines, branches and functions are the ones Node reports', () => {
  const text = fixture('node-test.info');
  const sum = (tag: string) => [...text.matchAll(new RegExp(`^${tag}:(\\d+)$`, 'gm'))].reduce((n, m) => n + Number(m[1]), 0);
  expect(totals(parseLcov(text, ctx).files)).toEqual({
    statements: { covered: sum('LH'), total: sum('LF') },
    branches: { covered: sum('BRH'), total: sum('BRF') },
    declarations: { covered: sum('FNH'), total: sum('FNF') },
  });
});

test('joining a report with itself (two test projects over one library) changes no total', () => {
  const files = parseCobertura(fixture('coverlet.cobertura.xml'), ctx).files;
  expect(totals(unionFileLists(files, files))).toEqual(COVERLET);
});

test('the line detail shows each line once and leaves out what has no position', () => {
  const file = parseCobertura(fixture('mscoverage.cobertura.xml'), ctx).files.find(f => f.path.endsWith('/Service.cs'))!;
  const starts = toDetails(file).flatMap(d => (d.kind === 'statement' ? [d.start.line] : []));
  expect(starts).toEqual([...new Set(starts)]);
  const coverlet = parseCobertura(fixture('coverlet.cobertura.xml'), ctx).files.find(f => f.path.endsWith('/Service.cs'))!;
  expect(toDetails(coverlet).some(d => d.start.line < 1)).toBe(false);
});
