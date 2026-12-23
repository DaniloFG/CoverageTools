import { EOL, type FileBuilder } from '../model';
import { FileCollector } from './collect';
import { NotCoverageReportError, ReportParseError, type ParseContext, type ParsedReport } from './types';

interface Position { line?: unknown; column?: unknown }
interface Range { start?: Position; end?: Position }

function isObject(v: unknown): v is Record<string, unknown> {
  return typeof v === 'object' && v !== null && !Array.isArray(v);
}

/** A line (1-based), or 0 when missing or invalid. */
function lineOf(p: Position | undefined): number {
  const v = p?.line;
  return typeof v === 'number' && v >= 1 ? Math.trunc(v) : 0;
}

function startColOf(p: Position | undefined): number {
  const v = p?.column;
  return typeof v === 'number' && v >= 0 ? Math.min(Math.trunc(v), EOL) : 0;
}

/** An end column; null, missing or out of range becomes EOL (c8 writes Infinity, which JSON stores as null). */
function endColOf(p: Position | undefined): number {
  const v = p?.column;
  return typeof v === 'number' && v >= 0 && v < EOL ? Math.trunc(v) : EOL;
}

function countOf(v: unknown): number {
  return typeof v === 'number' ? v : 0;
}

function asRange(v: unknown): Range | undefined {
  return isObject(v) ? (v as Range) : undefined;
}

/**
 * The helper functions esbuild prepends to CommonJS output (tsx, for one). They have no source mapping, so
 * c8 reports them at 1:0 of the original file: they are counted, as c8 does, but shown nowhere. Told by
 * name only: a real function can sit at 1:0.
 */
const ESBUILD_HELPERS = new Set([
  '__export', '__toCommonJS', '__copyProps', '__name', '__defProp', '__getOwnPropDesc', '__getOwnPropNames', '__hasOwnProp',
]);

/**
 * Adds one record per counter of the file (`s`, `f`, `b`), as Istanbul's own summary counts them. One
 * without a usable position is still counted, at line 0.
 */
function addFile(b: FileBuilder, data: Record<string, unknown>): void {
  const statementMap = isObject(data.statementMap) ? data.statementMap : {};
  const s = isObject(data.s) ? data.s : {};
  for (const id in s) {
    const r = asRange(statementMap[id]);
    const line = lineOf(r?.start);
    if (line === 0) b.addStatement(0, 0, 0, 0, countOf(s[id]));
    else b.addStatement(line, startColOf(r?.start), Math.max(lineOf(r?.end), line), endColOf(r?.end), countOf(s[id]));
  }

  const fnMap = isObject(data.fnMap) ? data.fnMap : {};
  const f = isObject(data.f) ? data.f : {};
  for (const id in f) {
    const fn = isObject(fnMap[id]) ? fnMap[id] : {};
    const loc = asRange(fn.loc) ?? asRange(fn.decl);
    const line = lineOf(loc?.start);
    const name = typeof fn.name === 'string' && fn.name !== '' ? fn.name : `(anonymous_${id})`;
    if (line === 0 || ESBUILD_HELPERS.has(name)) b.addDeclaration(name, 0, 0, 0, 0, countOf(f[id]));
    else b.addDeclaration(name, line, startColOf(loc?.start), Math.max(lineOf(loc?.end), line), endColOf(loc?.end), countOf(f[id]));
  }

  const branchMap = isObject(data.branchMap) ? data.branchMap : {};
  const counts = isObject(data.b) ? data.b : {};
  /** Next arm per `line:col`, so branch entries that start at one position (e.g. `a && b ? c : d`) stay distinct. */
  const nextArm = new Map<string, number>();
  for (const id in counts) {
    const br = isObject(branchMap[id]) ? branchMap[id] : {};
    const arms = counts[id];
    if (!Array.isArray(arms)) continue;
    let start = asRange(br.loc)?.start;
    if (lineOf(start) === 0) {
      const first = Array.isArray(br.locations) ? asRange(br.locations[0]) : undefined;
      start = lineOf(first?.start) > 0 ? first?.start : { line: br.line, column: 0 };
    }
    const line = lineOf(start);
    const col = line === 0 ? 0 : startColOf(start);
    const key = `${line}:${col}`;
    const base = nextArm.get(key) ?? 0;
    nextArm.set(key, base + arms.length);
    for (let arm = 0; arm < arms.length; arm++) b.addBranch(line, col, base + arm, countOf(arms[arm]));
  }
}

/** Parses an Istanbul `coverage-final.json` report. Paths are resolved with no `<source>` roots. */
export function parseIstanbul(json: string, ctx: ParseContext): ParsedReport {
  let root: unknown;
  try {
    root = JSON.parse(json.charCodeAt(0) === 0xfeff ? json.slice(1) : json);
  } catch (e) {
    throw new ReportParseError(`Malformed or truncated JSON: ${(e as Error).message}`);
  }
  if (!isObject(root)) throw new NotCoverageReportError('Not an Istanbul report: the top level is not an object');
  for (const key in root) {
    const entry = root[key];
    if (!isObject(entry) || !isObject(entry.statementMap)) {
      throw new NotCoverageReportError(`Not an Istanbul report: entry "${key}" is not a file entry with a statementMap`);
    }
  }

  const collector = new FileCollector(ctx);
  for (const key in root) {
    const data = root[key] as Record<string, unknown>;
    const raw = typeof data.path === 'string' && data.path !== '' ? data.path : key;
    addFile(collector.recordFor(raw), data);
  }
  return collector.finish('');
}
