// The version of the Visual Studio extension.
//
//   node scripts/visualstudio-version.mjs              prints the automatic version
//   node scripts/visualstudio-version.mjs set <x.y.z>  writes a version in the manifest and wherever else it is stated
//   node scripts/visualstudio-version.mjs ci           what the publish workflow runs: chooses the version of the run
//                                                      and writes "version" and "publish" to $GITHUB_OUTPUT
//
// The rule is the one of the VS Code extension (scripts/extension-version.mjs), applied to the version of the
// package manifest and to the for-visual-studio-v<version> tags: the manifest version while it is above the last
// tag, otherwise the last tag with its last number + 1. A minor or major bump is made by hand in the manifest.
//
// The tags do not start with "v" on purpose: publish-extension.yml publishes the VS Code extension on every v* tag.

import { execFileSync, spawnSync } from 'node:child_process';
import { appendFileSync, existsSync, readdirSync, readFileSync, realpathSync, statSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { nextExtensionVersion } from './extension-version.mjs';
import { annotation } from './visualstudio-actions.mjs';
import { readManifest, withVersion } from './visualstudio-manifest.mjs';

export const TAG_PREFIX = 'for-visual-studio-v';

/** The manifest of the package, from the root of the repository. */
export const MANIFEST = 'visualstudio/src/CoverageTools.VisualStudio/source.extension.vsixmanifest';

// Where else the version may be stated: the build files and the C# sources.
const STATED_IN = ['visualstudio/Directory.Build.props', 'visualstudio/Directory.Build.targets', 'visualstudio/src'];
const VERSION = /^\d+\.\d+\.\d+$/;
const ROOT = join(dirname(fileURLToPath(import.meta.url)), '..');

/** The versions among the tags of this extension; any other tag is ignored. */
function released(tags) {
  return tags
    .filter((tag) => typeof tag === 'string' && tag.startsWith(TAG_PREFIX))
    .map((tag) => tag.slice(TAG_PREFIX.length))
    .filter((version) => VERSION.test(version));
}

/** Compares number by number: 0.1.10 is above 0.1.9. */
const { compare } = new Intl.Collator('en', { numeric: true });

/**
 * The version to publish, given the one in the package manifest and the repository's tag names.
 * @param {string} manifestVersion
 * @param {string[]} [tags]
 * @returns {string}
 */
export function nextVisualStudioVersion(manifestVersion, tags = []) {
  if (typeof manifestVersion !== 'string' || !VERSION.test(manifestVersion)) {
    throw new Error(`Invalid version in ${MANIFEST}: "${manifestVersion}" (expected x.y.z, e.g. 0.3.0).`);
  }
  return nextExtensionVersion(manifestVersion, released(tags).map((version) => `v${version}`));
}

function readManifestFile() {
  const file = join(ROOT, MANIFEST);
  if (!existsSync(file)) throw new Error(`${MANIFEST} not found: the version of the extension is in it.`);
  return readFileSync(file, 'utf8');
}

/** Needs a checkout with fetch-depth: 0; without it the tags are missing and the automatic version is wrong. */
function readTags() {
  const output = execFileSync('git', ['tag', '-l', `${TAG_PREFIX}*`], { cwd: ROOT, encoding: 'utf8' });
  return output.split('\n').map((line) => line.trim()).filter(Boolean);
}

/** The commit a name points to, or null when the name does not exist. */
function commitOf(name) {
  const args = ['rev-parse', '--quiet', '--verify', `${name}^{commit}`];
  const result = spawnSync('git', args, { cwd: ROOT, encoding: 'utf8' });
  return result.status === 0 ? result.stdout.trim() : null;
}

function isInHistoryOf(commit, name) {
  const { status } = spawnSync('git', ['merge-base', '--is-ancestor', commit, name], { cwd: ROOT });
  if (status !== 0 && status !== 1) throw new Error(`git could not compare this commit with ${name}.`);
  return status === 0;
}

/**
 * The version of a workflow run and whether there is anything to publish. The typed version wins, then the pushed
 * tag, then the automatic one.
 *
 * VsixPublisher sends whatever version it is given, and the Marketplace replaces one that already exists. So what
 * is already out, and what would go back to an older version, is told here, by the tags.
 */
function versionOfRun({ typed, event, refType, refName }) {
  const tags = readTags();
  const last = released(tags).sort(compare).at(-1);
  const fromTag = refType === 'tag' && refName.startsWith(TAG_PREFIX);
  const automatic = typed === '' && !fromTag;
  const version = automatic
    ? nextVisualStudioVersion(readManifest(readManifestFile()).version, tags)
    : typed || refName.slice(TAG_PREFIX.length);
  // The text itself is not repeated: it was typed by someone, and a line break in it could start a workflow command.
  if (!VERSION.test(version)) throw new Error('Invalid version (expected x.y.z, e.g. 0.5.1).');

  // A merge that is run again is already in the last release, or is older than it.
  if (automatic && event === 'push' && last !== undefined && isInHistoryOf('HEAD', `refs/tags/${TAG_PREFIX}${last}`)) {
    const why = `This commit is already in ${last}, the last version released: nothing to publish.`;
    return { version, publish: false, why };
  }
  if (last !== undefined && compare(version, last) < 0) {
    throw new Error(
      `Version ${version} is below ${last}, the last one released: nobody would get it as an update. ` +
        `Choose a version above ${last}.`,
    );
  }
  const tag = TAG_PREFIX + version;
  const commit = commitOf(`refs/tags/${tag}`);
  if (commit !== null && commit !== commitOf('HEAD')) {
    const why = `Version ${version} is already released (tag ${tag}, on another commit): nothing to publish.`;
    return { version, publish: false, why };
  }
  return { version, publish: true };
}

function ci() {
  const { INPUT_VERSION = '', EVENT_NAME = '', REF_TYPE = '', REF_NAME = '', GITHUB_OUTPUT } = process.env;
  const run = { typed: INPUT_VERSION, event: EVENT_NAME, refType: REF_TYPE, refName: REF_NAME };
  const { version, publish, why } = versionOfRun(run);
  if (why !== undefined) console.log(annotation('notice', why));
  const output = `version=${version}\npublish=${publish}\n`;
  if (GITHUB_OUTPUT) appendFileSync(GITHUB_OUTPUT, output);
  process.stdout.write(output);
}

/** The build files and C# sources under a path of the repository, without what a build generates. */
function sources(path) {
  if (!existsSync(join(ROOT, path))) return [];
  if (statSync(join(ROOT, path)).isFile()) return /\.(cs|csproj|props|targets)$/.test(path) ? [path] : [];
  return readdirSync(join(ROOT, path))
    .filter((name) => !/^(\..*|bin|obj|node_modules)$/.test(name))
    .flatMap((name) => sources(`${path}/${name}`));
}

/**
 * Writes the version in the manifest, and in the MSBuild properties and the C# lines about a version that state the
 * current one. The manifest file is the only one that has to have it.
 */
function set(version) {
  const text = readManifestFile();
  const changed = withVersion(text, version);
  const current = readManifest(text).version;
  const old = `${current.replaceAll('.', '\\.')}(\\.0)?`;
  const names = 'Version|VersionPrefix|AssemblyVersion|FileVersion|InformationalVersion|PackageVersion';
  const property = new RegExp(`(<(${names})>\\s*)${old}(\\s*</\\2>)`, 'g');
  const literal = new RegExp(`"${old}"`, 'g');
  const inProperties = (text) =>
    text.replace(property, (_all, start, _name, revision = '', end) => start + version + revision + end);
  const inCode = (text) =>
    text.replace(/^.*(?:Version|InstalledProductRegistration).*$/gm, (line) =>
      line.replace(literal, (_all, revision = '') => `"${version}${revision}"`),
    );

  const write = (file, content) => {
    writeFileSync(join(ROOT, file), content);
    console.log(`${file}: ${current} -> ${version}`);
  };
  write(MANIFEST, changed);
  for (const file of STATED_IN.flatMap(sources)) {
    const before = readFileSync(join(ROOT, file), 'utf8');
    const after = file.endsWith('.cs') ? inCode(before) : inProperties(before);
    if (after !== before) write(file, after);
  }
}

function main() {
  const [command, version, ...rest] = process.argv.slice(2);
  if (command === undefined) {
    console.log(nextVisualStudioVersion(readManifest(readManifestFile()).version, readTags()));
  } else if (command === 'ci' && version === undefined) {
    ci();
  } else if (command === 'set' && version !== undefined && rest.length === 0) {
    set(version);
  } else {
    throw new Error('Usage: node scripts/visualstudio-version.mjs [ci | set <x.y.z>]');
  }
}

// Runs only when executed directly, not when imported.
if (process.argv[1] && realpathSync(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    main();
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    if (process.argv[2] === 'ci') console.log(annotation('error', message));
    else console.error(message);
    process.exitCode = 1;
  }
}
