// Puts c8 and all it depends on in a folder, as node_modules/, for the package of the Visual Studio extension.
//
//   node scripts/visualstudio-c8.mjs <folder>
//
// The project of the extension runs it when it makes the .vsix. What goes is what package-lock.json says that c8
// needs, from the node_modules of the repository, which has to be the one of that lock file ("npm ci").

import { cpSync, existsSync, readdirSync, readFileSync, realpathSync, rmSync } from 'node:fs';
import { basename, dirname, join, posix } from 'node:path';
import { fileURLToPath } from 'node:url';

const C8 = 'node_modules/c8';

// What of a package Node loads or a report needs, and its license: the same files that .vscodeignore keeps for the
// VS Code extension, with the two programs that have no extension in their names.
const KINDS = /\.([cm]?js|json|css|png)$|(^|\/)(LICENSE|LICENCE|license)[^/]*$/;
const PROGRAMS = /(^|\/)node_modules\/(yargs\/yargs|which\/bin\/[^/]+)$/;

/** The folder of a package and those of the packages around it, up to the root of the repository (''). */
function around(folder) {
  if (folder === '') return [''];
  return [folder, ...around(folder.slice(0, folder.lastIndexOf('node_modules/')).replace(/\/$/, ''))];
}

/**
 * The folders of c8 and of every package it needs, from the root of the repository.
 * @param {{ packages: object }} lock the content of package-lock.json
 * @returns {string[]}
 */
export function c8Packages({ packages }) {
  if (packages[C8] === undefined) throw new Error('package-lock.json has no c8, which the extension ships.');
  // As Node does: the nearest one.
  const find = (folder, name) =>
    around(folder).map((parent) => posix.join(parent, 'node_modules', name)).find((place) => packages[place] !== undefined);

  const found = new Set();
  const queue = [C8];
  while (queue.length > 0) {
    const folder = queue.pop();
    if (found.has(folder)) continue;
    found.add(folder);
    const { dependencies, optionalDependencies, peerDependencies, peerDependenciesMeta } = packages[folder];
    const peers = Object.keys(peerDependencies ?? {}).filter((name) => !peerDependenciesMeta?.[name]?.optional);
    for (const name of [...Object.keys(dependencies ?? {}), ...peers, ...Object.keys(optionalDependencies ?? {})]) {
      const place = find(folder, name);
      if (place !== undefined) queue.push(place);
      else if (optionalDependencies?.[name] === undefined) {
        throw new Error(`${folder} needs ${name}, which package-lock.json does not have: run "npm install".`);
      }
    }
  }
  return [...found].sort();
}

/** The files of a package that are shipped, from the root of the repository. The packages inside it are not its own. */
function shippedFiles(root, folder) {
  return readdirSync(join(root, folder), { withFileTypes: true }).flatMap((entry) => {
    const path = `${folder}/${entry.name}`;
    if (entry.isDirectory()) return entry.name === 'node_modules' ? [] : shippedFiles(root, path);
    return entry.isFile() && (KINDS.test(path) || PROGRAMS.test(path)) ? [path] : [];
  });
}

/**
 * Copies c8 and what it needs from the node_modules of `root` to the one of `folder`, which has nothing else then.
 * @param {string} root the repository
 * @param {string} folder
 * @returns {{ version: string, packages: number, files: number }}
 */
export function copyC8(root, folder) {
  const lock = JSON.parse(readFileSync(join(root, 'package-lock.json'), 'utf8'));
  const installed = c8Packages(lock).filter((place) => {
    const { version, optional } = lock.packages[place];
    const file = join(root, place, 'package.json');
    if (!existsSync(file)) {
      if (optional) return false;
      const why = 'The extension ships c8 with all it depends on.';
      throw new Error(`There is no ${place} in ${root}: run "npm ci" there. ${why}`);
    }
    const { version: there } = JSON.parse(readFileSync(file, 'utf8'));
    if (there === version) return true;
    throw new Error(`${place} is ${there}, and package-lock.json has ${version}: run "npm ci" in ${root}.`);
  });

  const target = join(folder, 'node_modules');
  if (existsSync(target) && realpathSync(target) === realpathSync(join(root, 'node_modules'))) {
    throw new Error(`${target} is the node_modules of the repository: give another folder, which is emptied first.`);
  }
  rmSync(target, { recursive: true, force: true, maxRetries: 3 });
  const files = installed.flatMap((place) => shippedFiles(root, place));
  for (const file of files) cpSync(join(root, file), join(folder, file));
  return { version: lock.packages[C8].version, packages: installed.length, files: files.length };
}

function main() {
  const [folder, ...rest] = process.argv.slice(2);
  if (folder === undefined || rest.length > 0) throw new Error('Usage: node scripts/visualstudio-c8.mjs <folder>');
  const { version, packages, files } = copyC8(join(dirname(fileURLToPath(import.meta.url)), '..'), folder);
  console.log(`c8 ${version}: ${packages} packages, ${files} files.`);
}

// Runs only when executed directly, not when imported.
if (process.argv[1] && realpathSync(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    main();
  } catch (error) {
    // In the form that MSBuild shows as an error of the build.
    const name = basename(process.argv[1], '.mjs');
    console.error(`${name} : error : ${error instanceof Error ? error.message : String(error)}`);
    process.exitCode = 1;
  }
}
