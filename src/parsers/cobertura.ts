import type { FileBuilder } from '../model';
import { FileCollector } from './collect';
import { NotCoverageReportError, type ParseContext, type ParsedReport } from './types';
import { scanXml } from './xml';

/** Reads `(covered/total)` from a condition-coverage value such as `50% (1/2)`. */
function parseConditions(value: string): [number, number] | undefined {
  const open = value.indexOf('(');
  const slash = value.indexOf('/', open + 1);
  const close = value.indexOf(')', slash + 1);
  if (open < 0 || slash < 0 || close < 0) return undefined;
  const covered = parseInt(value.slice(open + 1, slash), 10);
  const total = parseInt(value.slice(slash + 1, close), 10);
  if (!(total > 0) || !(covered >= 0)) return undefined;
  return [Math.min(covered, total), total];
}

function lineNumber(value: string | undefined): number {
  const n = value === undefined ? NaN : parseInt(value, 10);
  return n >= 1 ? n : 0;
}

/** Each file may be looked for under all of them. */
const MAX_SOURCES = 100;

/** More branches than any report has: a line can say that it has billions, and each is counted out. */
const MAX_ARMS = 5_000_000;

/** Which `<line>` elements are counted: the ones directly in the class, or the ones of its methods. */
type Level = 'class' | 'method';

/** A class whose lines show fewer branches than its `branch-rate` stands for. */
interface ClassBranches { builder: FileBuilder; covered: number; total: number; rate: number }

interface Pass {
  report: ParsedReport;
  /** `lines-valid` of the report; undefined when it does not say. */
  linesValid: number | undefined;
  classLines: number;
  methodLines: number;
}

/**
 * Parses a Cobertura XML report (coverlet, coverage.py, Istanbul, Microsoft.CodeCoverage dialects).
 *
 * The totals are the ones the tool itself reports (`lines-valid`, `branches-valid`). Every `<line>`
 * counts, also when several classes or methods share it. The class-level `<lines>` are the ones to
 * count, except when the report's own total is that of the method-level ones: Microsoft's collector
 * counts a line once per method (lambdas, properties on one line) but lists it once in the class.
 */
export function parseCobertura(xml: string, ctx: ParseContext): ParsedReport {
  const pass = parseLevel(xml, ctx, 'class');
  // A tool that does not add up its lines may write 0 or nothing for the total.
  const isOfMethods = pass.methodLines > 0 && pass.methodLines === pass.linesValid && pass.classLines !== pass.linesValid;
  if (isOfMethods) return parseLevel(xml, ctx, 'method').report;
  return pass.report;
}

/** Whether `covered / total` is `rate` as reports write it (coverlet cuts it to four decimals). */
function hasRate(covered: number, total: number, rate: number): boolean {
  return Math.abs((total === 0 ? 1 : covered / total) - rate) < 1.1e-4;
}

/** Most branches a class is searched for beyond the ones on its lines. */
const MAX_UNPLACED = 200;

/**
 * Counts the branches that are in the report's total but on no `<line>` (coverlet leaves out methods
 * whose branches are on no line of their own). The class they belong to is told by its `branch-rate`;
 * they are only added when that explains the report's total exactly.
 */
function addUnplacedBranches(classes: readonly ClassBranches[], covered: number, total: number): void {
  if (!(total > 0) || total > MAX_ARMS || !(covered >= 0) || covered > total) return;
  if (classes.length === 0) return;
  const found: Array<[number, number]> = classes.length === 1 ? [[covered, total]] : [];
  if (classes.length > 1) {
    for (const c of classes) {
      const limit = Math.min(total, MAX_UNPLACED);
      search: for (let t = 1; t <= limit; t++) {
        for (let n = 0; n <= t; n++) {
          if (!hasRate(c.covered + n, c.total + t, c.rate)) continue;
          found.push([n, t]);
          break search;
        }
      }
    }
    if (found.length !== classes.length) return;
    if (found.reduce((n, [c]) => n + c, 0) !== covered || found.reduce((n, [, t]) => n + t, 0) !== total) return;
  } else if (!hasRate(classes[0].covered + covered, classes[0].total + total, classes[0].rate)) {
    return;
  }
  classes.forEach((c, i) => {
    for (let arm = 0; arm < found[i][1]; arm++) c.builder.addBranch(0, 0, arm, arm < found[i][0] ? 1 : 0);
  });
}

function parseLevel(xml: string, ctx: ParseContext, level: Level): Pass {
  const sources: string[] = [];
  const packages = new Set<string>();
  const collector = new FileCollector(ctx);
  const stack: string[] = [];

  let sourceText: string | undefined;
  let builder: FileBuilder | undefined;
  let methodName: string | undefined;
  let methodLine = 0;
  let methodHits = 0;
  let linesValid: number | undefined;
  let classLines = 0;
  let methodLines = 0;
  let armCount = 0;
  /** What the report counts and its lines do not show yet. */
  let branchesCovered = NaN;
  let branchesTotal = NaN;
  let current: ClassBranches | undefined;
  const mismatched: ClassBranches[] = [];

  scanXml(xml, {
    open(name, attrs) {
      const parent = stack.length > 0 ? stack[stack.length - 1] : undefined;
      if (parent === undefined && name !== 'coverage') {
        throw new NotCoverageReportError(`Not a Cobertura report: the root element is <${name}>`);
      }
      stack.push(name);
      switch (name) {
        case 'coverage':
          if (attrs['lines-valid'] !== undefined) linesValid = Number(attrs['lines-valid']);
          branchesCovered = Number(attrs['branches-covered']);
          branchesTotal = Number(attrs['branches-valid']);
          return;
        case 'line': {
          if (builder === undefined || parent !== 'lines') return;
          const owner = stack[stack.length - 3];
          const line = lineNumber(attrs.number);
          if (line === 0) return;
          const hits = Number(attrs.hits);
          if (owner === 'class') classLines++;
          else if (owner === 'method') methodLines++;
          if (owner === level) {
            builder.addLine(line, hits);
            if (attrs.branch !== undefined && attrs.branch.toLowerCase() === 'true') {
              const cond = attrs['condition-coverage'];
              const arms = cond === undefined ? undefined : parseConditions(cond);
              if (arms !== undefined) {
                armCount += arms[1];
                if (armCount > MAX_ARMS) throw new NotCoverageReportError('Not a Cobertura report: it has more branches than there can be');
                branchesCovered -= arms[0];
                branchesTotal -= arms[1];
                if (current !== undefined) {
                  current.covered += arms[0];
                  current.total += arms[1];
                }
                for (let arm = 0; arm < arms[1]; arm++) builder.addBranch(line, 0, arm, arm < arms[0] ? 1 : 0);
              }
            }
          }
          if (owner === 'method' && methodName !== undefined) {
            // Placed at its first line; a method ran when any of its lines did, which is how coverlet counts it.
            const first = methodLine === 0 || line < methodLine;
            if (first) methodLine = line;
            if (hits > 0 && (first || methodHits === 0)) methodHits = hits;
          }
          return;
        }
        case 'class': {
          const raw = attrs.filename;
          builder = raw === undefined || raw === '' ? undefined : collector.builderFor(raw, sources);
          current = builder === undefined || attrs['branch-rate'] === undefined
            ? undefined
            : { builder, covered: 0, total: 0, rate: Number(attrs['branch-rate']) };
          return;
        }
        case 'method':
          methodName = attrs.name ?? '';
          methodLine = 0;
          methodHits = 0;
          return;
        case 'package':
          if (attrs.name !== undefined) packages.add(attrs.name);
          return;
        case 'source':
          sourceText = '';
          return;
      }
    },
    text(t) {
      if (sourceText !== undefined) sourceText += t;
    },
    close(name) {
      stack.pop();
      switch (name) {
        case 'method':
          if (builder !== undefined && methodName !== undefined && methodLine > 0) {
            builder.addDeclaration(methodName, methodLine, 0, 0, 0, methodHits);
          }
          methodName = undefined;
          return;
        case 'class':
          if (current !== undefined && !hasRate(current.covered, current.total, current.rate)) mismatched.push(current);
          current = undefined;
          builder = undefined;
          return;
        case 'source': {
          const source = (sourceText ?? '').trim();
          if (source !== '' && sources.length < MAX_SOURCES) sources.push(source);
          sourceText = undefined;
          return;
        }
      }
    },
  });

  addUnplacedBranches(mismatched, branchesCovered, branchesTotal);
  return { report: collector.finish([...packages].sort().join('|')), linesValid, classLines, methodLines };
}
