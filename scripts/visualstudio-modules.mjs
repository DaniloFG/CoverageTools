// Follows what a Node script loads inside a set of files, to tell whether a package carries a whole tool without
// having to run it.
//
// Only names written in the code are seen: require('x'), import('x'), import … from 'x'. A name that is put
// together at run time has to be given by the caller.

import { isBuiltin } from 'node:module';
import { posix } from 'node:path';

const LOAD = /\b(require\s*\(|import\s*\(|import|from)\s*(['"])([^'"\s\\]+)\2/g;
const { dirname, join } = posix;

/** The path that a package's "exports" gives under these conditions, chosen as Node does: the first that applies. */
function pick(target, conditions) {
  if (typeof target === 'string') return target;
  const applies = ([condition]) => condition === 'default' || conditions.includes(condition);
  const options = Array.isArray(target)
    ? target
    : Object.entries(target ?? {}).filter(applies).map(([, value]) => value);
  for (const option of options) {
    const found = pick(option, conditions);
    if (found !== undefined) return found;
  }
  return undefined;
}

/** The entry of "exports" for a subpath ("." or "./x"), with the "*" of a pattern filled in. */
function exported(exports, subpath, conditions) {
  const paths = typeof exports === 'object' && !Array.isArray(exports) ? Object.keys(exports) : [];
  if (!paths.some((path) => path.startsWith('.'))) return subpath === '.' ? pick(exports, conditions) : undefined;
  if (paths.includes(subpath)) return pick(exports[subpath], conditions);
  for (const path of paths) {
    const [start, end] = path.split('*');
    if (end === undefined || subpath.length <= start.length + end.length) continue;
    if (!subpath.startsWith(start) || !subpath.endsWith(end)) continue;
    const middle = subpath.slice(start.length, subpath.length - end.length);
    return pick(exports[path], conditions)?.replaceAll('*', middle);
  }
  return undefined;
}

/**
 * Every load that would fail, as `<file> loads "<name>"`.
 *
 * A package that is not there counts only when the one that loads it declares it as a dependency: what is left are
 * optional packages, loaded behind a check, and text that only looks like a load.
 * @param {Map<string, Buffer>} files path with "/" → content
 * @param {[file: string, name: string][]} loads where to start: these files load these names
 * @returns {string[]}
 */
export function missingModules(files, loads) {
  const missing = new Set();
  const packages = new Map();

  /** The package.json of a folder: undefined without one, and an empty one (reported) when it is not JSON. */
  const packageIn = (folder) => {
    const file = join(folder, 'package.json');
    if (!packages.has(file)) {
      let content = files.has(file) ? {} : undefined;
      try {
        if (content !== undefined) content = JSON.parse(files.get(file).toString('utf8')) ?? {};
      } catch {
        missing.add(`${JSON.stringify(file)} is not JSON`);
      }
      packages.set(file, content);
    }
    return packages.get(file);
  };
  /** The folders around a file, from its own to the root. */
  const around = (file) => {
    const folders = [];
    for (let folder = dirname(file); folders.at(-1) !== '.'; folder = dirname(folder)) folders.push(folder);
    return folders;
  };
  /** The package.json files that apply to a file, the nearest first. Only the one of the package has a name. */
  const scopes = (file) => around(file).map(packageIn).filter((content) => content !== undefined);

  const asFile = (path) => ['', '.js', '.json', '.node'].map((end) => path + end).find((file) => files.has(file));
  const asPath = (path) => {
    const main = packageIn(path)?.main;
    const mains = typeof main === 'string' ? [join(path, main), join(path, main, 'index')] : [];
    return [path, ...mains, join(path, 'index')].map(asFile).find((file) => file !== undefined);
  };

  /** The file that `name` is for `file`; undefined when it is missing, null when it does not have to be there. */
  const resolve = (file, name, conditions) => {
    if (isBuiltin(name) || /^(#|\w+:)/.test(name)) return null;
    if (/^\.{0,2}\//.test(name) || name === '.' || name === '..') return asPath(join(dirname(file), name));
    const [, packageName, rest] = /^((?:@[^/]+\/)?[^/]+)\/?(.*)$/.exec(name);
    const folder = around(file)
      .map((parent) => join(parent, 'node_modules', packageName))
      .find((path) => packageIn(path) !== undefined);
    if (folder === undefined) {
      // Without the package.json of the one that loads it there is no telling, and that one is not whole either.
      const owner = scopes(file).find((content) => content.name !== undefined);
      return owner === undefined || packageName in (owner.dependencies ?? {}) ? undefined : null;
    }
    const { exports } = packageIn(folder);
    if (exports === undefined || exports === null) return asPath(join(folder, rest));
    // What "exports" names is the file itself: Node tries no extension on it.
    const target = exported(exports, rest === '' ? '.' : `./${rest}`, conditions);
    return target !== undefined && files.has(join(folder, target)) ? join(folder, target) : undefined;
  };

  const seen = new Set();
  const queue = loads.map(([file, name]) => ({ file, name, conditions: ['node', 'require'] }));
  while (queue.length > 0) {
    const { file, name, conditions } = queue.pop();
    const load = `${file} loads ${JSON.stringify(name)}`;
    const found = resolve(file, name, conditions);
    if (found === undefined) missing.add(load);
    if (!found || seen.has(found)) continue;
    seen.add(found);
    if (conditions.includes('require') && found.endsWith('.js') && scopes(found)[0]?.type === 'module') {
      missing.add(`${load} with require, but it is taken for an ES module: the package.json of its folder is missing`);
    }
    if (!/(^|\/)[^./]+$|\.[cm]?js$/.test(found)) continue;
    for (const [, how, , loaded] of files.get(found).toString('utf8').matchAll(LOAD)) {
      queue.push({ file: found, name: loaded, conditions: ['node', how.startsWith('require') ? 'require' : 'import'] });
    }
  }
  return [...missing].sort();
}
