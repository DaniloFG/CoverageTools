import { unionFiles } from '../merge';
import { FileBuilder } from '../model';
import { expectedPath, resolveReportPath } from './paths';
import type { ParseContext, ParsedReport } from './types';

/**
 * Collects the source files of a report while it is parsed: resolves each raw report path once and
 * counts the distinct raw paths that resolve to no existing file.
 *
 * A file that does not exist (code a source generator made, a file deleted since) is kept under the
 * path the report gives it, because the tool counts it in its totals. Only when no file of the report
 * exists is it all left out: then the report is about another machine or place.
 */
export class FileCollector {
  private readonly builders = new Map<string, FileBuilder[]>();
  private readonly resolved = new Map<string, string>();
  private anyExists = false;
  /** The files `recordFor` has handed out a first record of. */
  private readonly started = new Set<FileBuilder[]>();
  private readonly unresolved = new Set<string>();

  constructor(private readonly ctx: ParseContext) {}

  /** The builder of a file, shared by every entry of the report about it: their records add up. */
  builderFor(raw: string, sources: readonly string[] = []): FileBuilder {
    return this.buildersFor(raw, sources)[0];
  }

  /** A builder for one more complete record of a file: records of the same file are unioned. */
  recordFor(raw: string): FileBuilder {
    const builders = this.buildersFor(raw, []);
    if (!this.started.has(builders)) this.started.add(builders);
    else builders.push(new FileBuilder(this.resolved.get(raw)!));
    return builders[builders.length - 1];
  }

  private buildersFor(raw: string, sources: readonly string[]): FileBuilder[] {
    let path = this.resolved.get(raw);
    if (path === undefined) {
      path = resolveReportPath(raw, sources, this.ctx);
      if (path !== undefined) {
        this.anyExists = true;
      } else {
        this.unresolved.add(raw);
        path = expectedPath(raw, sources, this.ctx);
      }
      this.resolved.set(raw, path);
    }
    let builders = this.builders.get(path);
    if (builders === undefined) this.builders.set(path, (builders = [new FileBuilder(path)]));
    return builders;
  }

  /** Builds every file, sorted by path. */
  finish(signature: string): ParsedReport {
    return {
      files: this.anyExists ? [...this.builders.keys()].sort().map(p => unionFiles(this.builders.get(p)!.map(b => b.build()))) : [],
      signature,
      dropped: this.unresolved.size,
    };
  }
}
