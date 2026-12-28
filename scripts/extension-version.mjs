// Chooses the extension version the publish workflow releases.
//
// The Marketplace rejects a version that already exists. So that nobody has to remember to bump the number on
// every merge, CI derives the version from the repository's v<version> tags (each publication creates its tag
// when it attaches the release). A minor or major bump is still made by hand in package.json.
//
// Rule:
//  - no valid tag, or the file version is above the last tag: the file version;
//  - otherwise (equal or below): the last tag with its last number + 1 (0.12.0 becomes 0.12.1).
//
//   node scripts/extension-version.mjs           prints that version
//   node scripts/extension-version.mjs released  prints the last version released when the commit checked out is
//                                                already in it, and nothing when it is not

import { execFileSync, spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const TAG = /^v\d+\.\d+\.\d+$/;
const VERSION = /^\d+\.\d+\.\d+$/;
const ROOT = join(dirname(fileURLToPath(import.meta.url)), '..');

/** "0.10.0" or "v0.10.0" become [0, 10, 0]: versions compare number by number, not as text. */
function parts(version) {
  return version.replace(/^v/, '').split('.').map(Number);
}

/** Negative, zero or positive, like a `sort` comparator. */
function compare(a, b) {
  const pa = parts(a);
  const pb = parts(b);
  for (let i = 0; i < 3; i++) {
    if (pa[i] !== pb[i]) return pa[i] - pb[i];
  }
  return 0;
}

/** The highest valid tag, compared by number, or undefined when there is none. */
function lastTag(tags) {
  return tags.filter((tag) => typeof tag === 'string' && TAG.test(tag)).sort(compare).at(-1);
}

/**
 * The version to publish, given the one in package.json and the repository's tag names.
 * Tags that are not `v<x>.<y>.<z>` are ignored.
 * @param {string} fileVersion
 * @param {string[]} [tags]
 * @returns {string}
 */
export function nextExtensionVersion(fileVersion, tags = []) {
  if (typeof fileVersion !== 'string' || !VERSION.test(fileVersion)) {
    throw new Error(`Invalid package.json version: "${fileVersion}" (expected x.y.z, e.g. 0.3.0).`);
  }

  const last = lastTag(tags);
  if (last === undefined) return fileVersion;

  // File version above the last tag: bumped by hand (minor or major).
  if (compare(fileVersion, last) > 0) return fileVersion;

  // Equal or below: publish the next patch of the last tag.
  const [major, minor, patch] = parts(last);
  return `${major}.${minor}.${patch + 1}`;
}

/** Whether a commit is the one that a tag is on, or comes before it. */
export function isInHistoryOf(commit, tag) {
  const { status } = spawnSync('git', ['merge-base', '--is-ancestor', commit, `refs/tags/${tag}`], { cwd: ROOT });
  if (status !== 0 && status !== 1) throw new Error(`git could not compare this commit with the tag ${tag}.`);
  return status === 0;
}

/** CI entry point: reads the file version and the tags, and prints only the version asked for. */
function main() {
  const [command, ...rest] = process.argv.slice(2);
  // A mistyped argument is an error: the version printed in its place would be taken for one that is out.
  if ((command !== undefined && command !== 'released') || rest.length > 0) {
    throw new Error('Usage: node scripts/extension-version.mjs [released]');
  }
  // Needs a checkout with fetch-depth: 0; without it the tags are missing and the automatic version is wrong.
  const output = execFileSync('git', ['tag', '-l', 'v*'], { cwd: ROOT, encoding: 'utf8' });
  const tags = output.split('\n').map((line) => line.trim()).filter(Boolean);
  if (command === 'released') {
    const last = lastTag(tags);
    if (last !== undefined && isInHistoryOf('HEAD', last)) process.stdout.write(`${last.slice(1)}\n`);
    return;
  }
  const pkg = JSON.parse(readFileSync(join(ROOT, 'package.json'), 'utf8'));
  process.stdout.write(`${nextExtensionVersion(pkg.version, tags)}\n`);
}

// Runs only when executed directly (node scripts/extension-version.mjs), not when imported.
if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  try {
    main();
  } catch (error) {
    process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
    process.exitCode = 1;
  }
}
