import type { FsReader } from '../../../src/adapters/types';
import type { Engine } from './engine';

/** Files by their path relative to the root, with `/`. */
export type Files = Readonly<Record<string, string>>;

/**
 * The file system a case describes: exact names, directories that exist because they hold a file, searches that
 * give what is below the directory, by code unit order.
 */
export class MemoryFs implements FsReader {
  private readonly files = new Map<string, string>();
  readonly root: string;

  constructor(private readonly engine: Engine, files: Files, root = engine.places.root) {
    this.root = root;
    for (const [rel, text] of Object.entries(files)) this.write(rel, text);
  }

  /** The native absolute path of a path relative to the root; `.` is the root itself. */
  at(rel: string): string {
    return rel === '.' ? this.root : this.engine.path.join(this.root, ...rel.split('/'));
  }

  write(rel: string, text: string): void {
    this.files.set(this.at(rel), text);
  }

  /** Removes a file, or everything below a directory. */
  remove(rel: string): void {
    const gone = this.at(rel);
    for (const file of [...this.files.keys()]) if (file === gone || this.isBelow(file, gone)) this.files.delete(file);
  }

  readText = async (path: string): Promise<string | undefined> => this.files.get(this.clean(path));

  exists = async (path: string): Promise<boolean> => (await this.kindOf(path)) !== undefined;

  kindOf = async (path: string): Promise<'file' | 'directory' | undefined> => {
    const clean = this.clean(path);
    if (this.files.has(clean)) return 'file';
    return [...this.files.keys()].some(file => this.isBelow(file, clean)) ? 'directory' : undefined;
  };

  find = async (dir: string, include: readonly string[], exclude: readonly string[]): Promise<string[]> => {
    const { matchesAny } = this.engine.glob;
    const base = this.clean(dir);
    return [...this.files.keys()].filter(file => {
      if (!this.isBelow(file, base)) return false;
      const rel = this.engine.path.relative(base, file).split(this.engine.path.sep).join('/');
      return matchesAny(rel, include) && !matchesAny(rel, exclude);
    }).sort();
  };

  private clean(path: string): string {
    return this.engine.path.resolve(path);
  }

  private isBelow(file: string, dir: string): boolean {
    return file.startsWith(dir.endsWith(this.engine.path.sep) ? dir : dir + this.engine.path.sep);
  }
}
