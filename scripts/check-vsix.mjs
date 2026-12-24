// Checks the package of the Visual Studio extension before it is published.
//
//   node scripts/check-vsix.mjs <package.vsix> [version]
//
// Without a version, it expects the one of the manifest in the repository.
//
// Prints every problem it finds, each with what to do about it, and fails when there is one. It looks for what the
// build lets through: a package without its .pkgdef (it installs and never loads), without part of c8 (Node
// projects fail), or with assemblies that Visual Studio already has (the second copy can win).

import { existsSync, readFileSync, realpathSync, statSync } from 'node:fs';
import { basename, dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { annotation } from './visualstudio-actions.mjs';
import { readManifest } from './visualstudio-manifest.mjs';
import { missingModules } from './visualstudio-modules.mjs';
import { MANIFEST as SOURCE_MANIFEST } from './visualstudio-version.mjs';
import { readZip } from './visualstudio-zip.mjs';

/** The budget of the design: what everyone downloads and Visual Studio unpacks. */
export const MAX_PACKAGE_BYTES = 5 * 1024 * 1024;

const IDENTITY = 'DaniloFG.CoverageTools.VisualStudio';
const EDITION = 'Microsoft.VisualStudio.Community'; // the smallest one: the others take what it takes
const VISUAL_STUDIO = '[17.0,19.0)'; // 2022 and 2026
const ARCHITECTURES = ['amd64', 'arm64'];
const MANIFEST = 'extension.vsixmanifest';

const C8 = 'node_modules/c8/bin/c8.js'; // where the extension looks for it: PackageFiles.cs
// The extension runs c8 with --reporter=json, and c8 puts the path of the reporter together at run time.
const C8_REPORTER = 'istanbul-reports/lib/json/index.js';

const OURS = /^CoverageTools\./;
const IN_VISUAL_STUDIO = new RegExp(
  '^(Microsoft\\.(Internal\\.)?VisualStudio\\.|Microsoft\\.(ServiceHub|VSSDK)\\.|Newtonsoft\\.Json\\.|StreamJsonRpc\\.' +
    '|EnvDTE|VSLangProj|stdole\\.)',
  'i',
);
const TEST_FOLDER = /(^|\/)(tests?|__tests__|fixtures|samples|golden)\//i;
const TEST_ASSEMBLY = new RegExp(
  '(^|/)(xunit|nunit|mstest|testhost|Microsoft\\.TestPlatform|Microsoft\\.VisualStudio\\.Test)[^/]*\\.(dll|exe)$' +
    '|tests?\\.(dll|exe)$',
  'i',
);

const count = (number) => number.toLocaleString('en-US');

/** The first few names, quoted (they come from the package), and how many more there are. */
function some(names, describe = JSON.stringify) {
  const shown = names.slice(0, 5).map((name) => describe(name)).join(', ');
  return names.length > 5 ? `${shown} and ${names.length - 5} more` : shown;
}

/** The path a file is installed at: packages escape what a URI cannot have. */
function installedPath(name) {
  try {
    return decodeURIComponent(name);
  } catch {
    return name;
  }
}

/** Whether Windows would write the file somewhere else, or not at all. */
function isUnsafe(path) {
  return /[\u0000-\u001f<>:"|?*\\]/.test(path) || path.split('/').some((part) => part === '' || /[. ]$/.test(part));
}

/**
 * What is wrong with the package; nothing when it can be published.
 * @param {Buffer} vsix
 * @param {{ version: string, publisher: string }} expected
 * @returns {string[]}
 */
export function checkVsix(vsix, expected) {
  let entries;
  try {
    entries = readZip(vsix).map((entry) => ({
      path: installedPath(entry.name),
      packed: entry.compressedSize,
      content: entry.read(),
    }));
  } catch (error) {
    return [`The package cannot be read: ${error.message}. Build the package again.`];
  }
  const files = new Map(entries.map((entry) => [entry.path, entry.content]));
  return [
    ...sizeProblems(vsix.length, entries),
    ...pathProblems(entries.map((entry) => entry.path)),
    ...unwantedProblems([...files.keys()]),
    ...containerProblems(files),
    ...manifestProblems(files, expected),
    ...c8Problems(files),
  ];
}

function sizeProblems(size, entries) {
  if (size <= MAX_PACKAGE_BYTES) return [];
  const largest = entries.toSorted((a, b) => b.packed - a.packed);
  return [
    `The package has ${count(size)} bytes, above the limit of ${count(MAX_PACKAGE_BYTES)} bytes (5 MB). ` +
      'Leave out what is not used at run time. The largest files: ' +
      `${some(largest, (entry) => `${JSON.stringify(entry.path)} (${count(entry.packed)})`)}.`,
  ];
}

function pathProblems(paths) {
  const problems = [];
  const unsafe = paths.filter(isUnsafe);
  if (unsafe.length > 0) {
    problems.push(
      `Files with a path outside the folder of the extension, or that Windows does not take: ${some(unsafe)}. ` +
        'In the project, give those items a VSIXSubPath: the path of their folder inside the extension.',
    );
  }
  const repeated = [...Map.groupBy(paths, (path) => path.toLowerCase()).values()].filter((same) => same.length > 1);
  if (repeated.length > 0) {
    const names = some(repeated, (same) => same.map((path) => JSON.stringify(path)).join(' and '));
    problems.push(`Files that are the same one for Windows: ${names}. Keep one of each.`);
  }
  return problems;
}

/** What a build can bring along and nobody who installs the extension needs. */
function unwantedProblems(paths) {
  const symbols = paths.filter((path) => /\.pdb$/i.test(path));
  // c8's packages ship a few tests of their own, as they do in the VS Code extension.
  const tests = paths.filter(
    (path) => TEST_ASSEMBLY.test(path) || (TEST_FOLDER.test(path) && !path.includes('node_modules/')),
  );
  const assemblies = paths.filter(
    (path) => /\.(dll|exe)$/i.test(path) && !tests.includes(path) && !OURS.test(basename(path)),
  );
  const [known, unknown] = [true, false].map((expected) =>
    assemblies.filter((path) => IN_VISUAL_STUDIO.test(basename(path)) === expected),
  );
  return [
    symbols.length > 0 &&
      `Debug symbols: ${some(symbols)}. The target CompleteVsix of the project leaves them out: check that it runs, ` +
        'after GetVsixSourceItems.',
    tests.length > 0 &&
      `Files of tests: ${some(tests)}. The project of the package must not reference test projects or packages, nor ` +
        'include their files.',
    known.length > 0 &&
      `Assemblies that come with Visual Studio: ${some(known)}. A second copy can be loaded in place of its own: add ` +
        'ExcludeAssets="runtime" to their PackageReference.',
    unknown.length > 0 &&
      `Assemblies that are not ours: ${some(unknown)}. The extension uses nothing at run time besides Visual Studio ` +
        'and c8: remove the reference that brings them.',
  ].filter(Boolean);
}

/** The files that the packager of the Visual Studio SDK writes around ours. */
function containerProblems(files) {
  return ['[Content_Types].xml', 'manifest.json', 'catalog.json']
    .filter((name) => !files.has(name))
    .map(
      (name) =>
        `${name} is missing, and Visual Studio does not take the package without it. Build the package with the ` +
        'VSSDK build tools instead of putting it together by hand.',
    );
}

function manifestProblems(files, { version, publisher }) {
  if (!files.has(MANIFEST)) {
    return [`${MANIFEST} is missing: this is not the package of an extension. Check which file the build wrote.`];
  }
  let manifest;
  try {
    manifest = readManifest(files.get(MANIFEST).toString('utf8'));
  } catch (error) {
    return [`${MANIFEST} cannot be read. ${error.message}`];
  }

  const problems = [];
  if (manifest.id !== IDENTITY) {
    problems.push(
      `The manifest has the identity ${JSON.stringify(manifest.id)}, and the extension is ${IDENTITY}: with ` +
        'another one, Visual Studio would not update the extension people have, but install a second one.',
    );
  }
  if (manifest.publisher !== publisher) {
    problems.push(
      `The manifest has the publisher ${JSON.stringify(manifest.publisher)}, and the one that publishes is ` +
        `${publisher} (visualstudio/publishManifest.json).`,
    );
  }
  if (manifest.version !== version) {
    problems.push(
      `The manifest has the version ${JSON.stringify(manifest.version)}, and this one is ${version}: run ` +
        `"node scripts/visualstudio-version.mjs set ${version}" before the build.`,
    );
  }
  // The limits of VsixPublisher, which would stop after the merge.
  const { displayName: DisplayName = '', description: Description = '' } = manifest;
  for (const [name, text, limit] of [['DisplayName', DisplayName, 80], ['Description', Description, 280]]) {
    if (text.length >= 1 && text.length <= limit) continue;
    problems.push(`The ${name} of the manifest has ${text.length} characters: the Marketplace takes from 1 to ${limit}.`);
  }
  return [...problems, ...targetProblems(manifest.targets), ...referenceProblems(files, manifest)];
}

function targetProblems(targets) {
  const problems = [];
  for (const { id = '', version = '', architectures } of targets) {
    const names = architectures.length > 0 ? some(architectures) : 'no architecture';
    if (id !== EDITION) {
      problems.push(
        `An InstallationTarget (${names}) is ${JSON.stringify(id)}: with ${EDITION} the extension installs in every ` +
          'edition.',
      );
    }
    if (version.replaceAll(' ', '') !== VISUAL_STUDIO) {
      problems.push(
        `An InstallationTarget (${names}) has the range ${JSON.stringify(version)}: change it to ${VISUAL_STUDIO}, ` +
          'the versions the extension is tested in.',
      );
    }
    if (architectures.length !== 1 || !ARCHITECTURES.includes(architectures[0].toLowerCase())) {
      problems.push(
        `An InstallationTarget is for ${names}: each one is for ${ARCHITECTURES.join(' or ')}, in its ` +
          'ProductArchitecture.',
      );
    }
  }
  const covered = targets.flatMap((target) => target.architectures).map((architecture) => architecture.toLowerCase());
  for (const architecture of ARCHITECTURES.filter((name) => !covered.includes(name))) {
    problems.push(
      `The extension does not install on ${architecture}: add an InstallationTarget with that ProductArchitecture ` +
        `and the range ${VISUAL_STUDIO}.`,
    );
  }
  return problems;
}

/** The files that the manifest names: each has to be in the package, and not empty. */
function referenceProblems(files, manifest) {
  const problems = [];
  const check = (what, path, advice) => {
    const content = files.get(path.replaceAll('\\', '/'));
    const wrong = content === undefined ? 'is not in the package' : 'is empty';
    if (!content?.length) problems.push(`${what} of the manifest is ${JSON.stringify(path)}, which ${wrong}. ${advice}`);
  };

  const { license: License, icon: Icon, previewImage: PreviewImage } = manifest;
  for (const [name, path] of Object.entries({ License, Icon, PreviewImage })) {
    if (path) check(`The ${name}`, path, 'Add the file to the project, as a VSIXSourceItem with that name.');
    else problems.push(`The manifest has no ${name}: add it to its Metadata, with a file of the package.`);
  }

  const needed = {
    'Microsoft.VisualStudio.VsPackage': 'the commands and the window',
    'Microsoft.VisualStudio.MefComponent': 'the marks in the editor',
  };
  for (const [type, lost] of Object.entries(needed)) {
    if (manifest.assets.some((asset) => asset.type === type)) continue;
    problems.push(`The manifest has no Asset of type ${type}, and without it ${lost} would not exist: add it.`);
  }
  for (const { type = '', path = '' } of manifest.assets) {
    const advice = path.endsWith('.pkgdef')
      ? 'Without it the extension installs and never loads: set GeneratePkgDefFile to true in the project.'
      : 'Check the Assets of the manifest against what the project builds.';
    check(`An Asset (${type})`, path, advice);
  }
  return problems;
}

function c8Problems(files) {
  if (!files.has(C8)) {
    return [
      `c8 is missing: the extension runs ${C8} for Node projects without a coverage tool of their own. Include ` +
        'node_modules/c8 and the packages it depends on, at the same paths.',
    ];
  }
  const missing = missingModules(files, [
    [C8, `./${basename(C8)}`],
    [C8, C8_REPORTER],
  ]);
  if (missing.length === 0) return [];
  return [
    `c8 would not start, because the package does not have all it loads: ${some(missing, String)}. ` +
      'Include every package c8 depends on, whole.',
  ];
}

/** An annotation of the run in GitHub Actions. */
function report(problem) {
  if (process.env.GITHUB_ACTIONS === 'true') console.log(annotation('error', problem));
  else console.error(problem);
}

function main() {
  const root = join(dirname(fileURLToPath(import.meta.url)), '..');
  const ours = () => readManifest(readFileSync(join(root, SOURCE_MANIFEST), 'utf8')).version;
  const [file, version = ours(), ...rest] = process.argv.slice(2);
  if (file === undefined || !/^\d+\.\d+\.\d+$/.test(version ?? '') || rest.length > 0) {
    throw new Error('Usage: node scripts/check-vsix.mjs <package.vsix> [version x.y.z]');
  }
  if (!existsSync(file)) {
    const where = "in the project's output folder, or where -p:TargetVsixContainer=<file> says";
    throw new Error(`There is no ${file}. The build makes the package only on Windows, ${where}.`);
  }
  const { size } = statSync(file);
  if (size > 20 * MAX_PACKAGE_BYTES) {
    throw new Error(`${file} has ${count(size)} bytes: it is not the package (limit ${count(MAX_PACKAGE_BYTES)}).`);
  }
  const { publisher } = JSON.parse(readFileSync(join(root, 'visualstudio/publishManifest.json'), 'utf8'));
  const vsix = readFileSync(file);
  const problems = checkVsix(vsix, { version, publisher });
  problems.forEach((problem) => report(problem));
  if (problems.length > 0) {
    process.exitCode = 1;
    return;
  }
  const limit = `limit ${count(MAX_PACKAGE_BYTES)}`;
  console.log(`${basename(file)}: ${count(size)} bytes (${limit}), ${readZip(vsix).length} files, version ${version}.`);
}

// Runs only when executed directly, not when imported.
if (process.argv[1] && realpathSync(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    main();
  } catch (error) {
    report(error instanceof Error ? error.message : String(error));
    process.exitCode = 1;
  }
}
