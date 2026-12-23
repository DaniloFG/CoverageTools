import nodePath from 'node:path';

/** The parts of `node:path` used here; tests pass `path.win32` or `path.posix`. */
export type RelativePathApi = Pick<typeof nodePath, 'isAbsolute' | 'relative' | 'sep'>;

/** The path of `p` from `dir`: empty for `dir` itself, undefined for a path outside it. */
export function relativeWithin(dir: string, p: string, path: RelativePathApi = nodePath): string | undefined {
  const rel = path.relative(dir, p);
  // Only a whole `..` leads out: a name may begin with two dots. Between two Windows drives `rel` is absolute.
  return rel === '..' || rel.startsWith(`..${path.sep}`) || path.isAbsolute(rel) ? undefined : rel;
}
