import type { FileCoverageData, FileSummary } from '../../../src/model';
import type { ParsedReport } from '../../../src/parsers/types';
import type { Engine } from './engine';

/** One call on a `FileBuilder`: which, then its arguments. */
export type Call =
  | readonly ['line', number, number]
  | readonly ['statement', number, number, number, number, number]
  | readonly ['branch', number, number, number, number]
  | readonly ['declaration', string, number, number, number, number, number];

export interface FileInput { path: string; calls: readonly Call[] }

export function build({ model }: Engine, { path, calls }: FileInput): FileCoverageData {
  const builder = new model.FileBuilder(path);
  for (const call of calls) {
    switch (call[0]) {
      case 'line': builder.addLine(call[1], call[2]); break;
      case 'statement': builder.addStatement(call[1], call[2], call[3], call[4], call[5]); break;
      case 'branch': builder.addBranch(call[1], call[2], call[3], call[4]); break;
      case 'declaration': builder.addDeclaration(call[1], call[2], call[3], call[4], call[5], call[6]); break;
    }
  }
  return builder.build();
}

/** Numbers JSON cannot hold are written as strings. */
export const callsJson = (calls: readonly Call[]): unknown[] =>
  calls.map(call => call.map(v => (typeof v === 'number' && !Number.isFinite(v) ? String(v) : v)));

export const inputJson = ({ path, calls }: FileInput): object => ({ path, calls: callsJson(calls) });

function rows(records: Uint32Array, stride: number): number[][] {
  return Array.from({ length: records.length / stride }, (_, i) => Array.from(records.subarray(i * stride, (i + 1) * stride)));
}

export function fileJson({ model }: Engine, file: FileCoverageData): object {
  return {
    path: file.path,
    statements: rows(file.statements, model.STATEMENT_STRIDE),
    branches: rows(file.branches, model.BRANCH_STRIDE),
    declarations: rows(file.declarations, model.DECLARATION_STRIDE),
    names: [...file.names],
    summary: summaryJson(model.summarize(file)),
  };
}

const count = ({ covered, total }: FileSummary['statements']): number[] => [covered, total];

export const summaryJson = (s: FileSummary): object => ({
  statements: count(s.statements), branches: count(s.branches), declarations: count(s.declarations),
});

/** A parsed report, with the totals the tool counts it to. */
export function reportJson(engine: Engine, report: ParsedReport): object {
  const store = new engine.store.CoverageStore();
  store.replace('report', report.files);
  return {
    signature: report.signature,
    dropped: report.dropped,
    totals: summaryJson(store.summary()),
    files: report.files.map(f => fileJson(engine, f)),
  };
}
