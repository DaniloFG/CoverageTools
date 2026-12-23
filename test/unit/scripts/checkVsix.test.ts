import { spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { existsSync, mkdtempSync, readdirSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { afterAll, beforeAll, describe, expect, test } from 'vitest';
import { MAX_PACKAGE_BYTES, checkVsix } from '../../../scripts/check-vsix.mjs';
import { zip } from './zip';

const ROOT = path.resolve(__dirname, '../../..');
const EXPECTED = { version: '0.1.2', publisher: 'DaniloFG' };

type Files = Record<string, string | Buffer>;

const target = (architecture: string, range = '[17.0,19.0)') =>
  `<InstallationTarget Id="Microsoft.VisualStudio.Community" Version="${range}"><ProductArchitecture>${architecture}</ProductArchitecture></InstallationTarget>`;

const MANIFEST = `<?xml version="1.0" encoding="utf-8"?>
<PackageManifest Version="2.0.0" xmlns="http://schemas.microsoft.com/developer/vsx-schema/2011">
  <Metadata>
    <Identity Id="DaniloFG.CoverageTools.VisualStudio" Version="0.1.2" Language="en-US" Publisher="DaniloFG" />
    <DisplayName>Coverage Tools</DisplayName>
    <Description>Test coverage.</Description>
    <License>LICENSE</License>
    <Icon>images\\icon.png</Icon>
    <PreviewImage>images\\preview.png</PreviewImage>
  </Metadata>
  <Installation>${target('amd64')}${target('arm64')}</Installation>
  <Assets>
    <Asset Type="Microsoft.VisualStudio.VsPackage" Path="CoverageTools.VisualStudio.pkgdef" />
    <Asset Type="Microsoft.VisualStudio.MefComponent" Path="CoverageTools.VisualStudio.dll" />
  </Assets>
</PackageManifest>`;

/** The parts of c8's tree that load each other in every way the real one does. */
const C8: Files = {
  'node_modules/c8/package.json': JSON.stringify({
    name: 'c8',
    bin: { c8: './bin/c8.js' },
    main: './index.js',
    dependencies: { yargs: '1', '@bcoe/v8-coverage': '1', 'istanbul-reports': '1', 'v8-to-istanbul': '1' },
    peerDependencies: { 'monocart-coverage-reports': '2' },
  }),
  'node_modules/c8/bin/c8.js': "#!/usr/bin/env node\nconst fs = require('fs')\nconst { buildYargs } = require('../lib/parse-args')\n",
  'node_modules/c8/lib/parse-args.js':
    "const Yargs = require('yargs/yargs')\nconst { applyExtends } = require('yargs/helpers')\nconst { outputReport } = require('./commands')\n",
  'node_modules/c8/lib/commands/index.js': "const Report = require('../report')\n",
  'node_modules/c8/lib/report.js':
    "const { mergeProcessCovs } = require('@bcoe/v8-coverage')\nconst reports = require('istanbul-reports')\n" +
    "const v8toIstanbul = require('v8-to-istanbul')\nconst { pathToFileURL } = require('node:url')\n" +
    "const text = 'Converted from ' + from + ' to ' + to\n" +
    "async function other () { const MCR = require('monocart-coverage-reports'); await import('v8-to-istanbul') }\n",
  'node_modules/@bcoe/v8-coverage/package.json': JSON.stringify({ name: '@bcoe/v8-coverage', main: 'dist/lib/index' }),
  'node_modules/@bcoe/v8-coverage/dist/lib/index.js': "const data = require('./data')\n",
  'node_modules/@bcoe/v8-coverage/dist/lib/data.json': '{}',
  'node_modules/istanbul-reports/package.json': JSON.stringify({ name: 'istanbul-reports' }),
  'node_modules/istanbul-reports/index.js': "const path = require('path')\nCons = require(path.join(__dirname, 'lib', name))\n",
  'node_modules/istanbul-reports/lib/json/index.js': "'use strict'\nconst { ReportBase } = require('istanbul-lib-report')\n",
  'node_modules/istanbul-lib-report/package.json': JSON.stringify({ name: 'istanbul-lib-report', main: './index.js' }),
  'node_modules/istanbul-lib-report/index.js': 'module.exports = {}\n',
  // A package with both kinds of module: the small package.json of each folder says which one its files are.
  'node_modules/v8-to-istanbul/package.json': JSON.stringify({
    name: 'v8-to-istanbul',
    type: 'module',
    exports: { '.': { import: './dist/esm/index.js', require: './dist/commonjs/index.js' } },
    dependencies: { 'convert-source-map': '2', '@types/x': '1' },
  }),
  'node_modules/v8-to-istanbul/dist/esm/index.js': "import convertSourceMap from 'convert-source-map'\n",
  'node_modules/v8-to-istanbul/dist/commonjs/package.json': '{ "type": "commonjs" }',
  'node_modules/v8-to-istanbul/dist/commonjs/index.js': "const convertSourceMap = require('convert-source-map')\n",
  'node_modules/v8-to-istanbul/node_modules/convert-source-map/package.json': JSON.stringify({ name: 'convert-source-map' }),
  'node_modules/v8-to-istanbul/node_modules/convert-source-map/index.js': 'module.exports = {}\n',
  'node_modules/yargs/package.json': JSON.stringify({
    name: 'yargs',
    type: 'module',
    exports: {
      './package.json': './package.json',
      '.': [{ import: './index.mjs', require: './index.cjs' }, './index.cjs'],
      './helpers': { import: './helpers/helpers.mjs', require: './helpers/index.js' },
      './yargs': [{ import: './yargs.mjs', require: './yargs' }, './yargs'],
    },
    dependencies: { 'yargs-parser': '1' },
  }),
  'node_modules/yargs/yargs': "module.exports = require('./index.cjs')\n",
  'node_modules/yargs/yargs.mjs': "import esmPlatformShim from './lib/esm.mjs'\nexport default esmPlatformShim\n",
  'node_modules/yargs/index.cjs': "const parser = require('yargs-parser')\n",
  'node_modules/yargs/helpers/package.json': '{ "type": "commonjs" }',
  'node_modules/yargs/helpers/index.js': "const { applyExtends } = require('../index.cjs')\n",
  'node_modules/yargs-parser/package.json': JSON.stringify({
    name: 'yargs-parser',
    exports: { '.': [{ import: './index.js', require: { types: './index.d.ts', default: './build/index.cjs' } }] },
  }),
  'node_modules/yargs-parser/build/index.cjs': 'module.exports = {}\n',
};

const GOOD: Files = {
  'extension.vsixmanifest': MANIFEST,
  'manifest.json': '{"id":"DaniloFG.CoverageTools.VisualStudio","version":"0.1.2"}',
  'catalog.json': '{}',
  '[Content_Types].xml': '<Types />',
  'CoverageTools.VisualStudio.dll': 'MZ',
  'CoverageTools.Core.dll': 'MZ',
  'fr/CoverageTools.VisualStudio.resources.dll': 'MZ',
  'CoverageTools.VisualStudio.pkgdef': '[$RootKey$\\Packages\\{0}]',
  LICENSE: 'MIT License',
  'images/icon.png': 'PNG',
  'images/preview.png': 'PNG',
  ...C8,
};

const pack = (files: Files) => zip(Object.entries(files).map(([name, data]) => ({ name, data })));
const problems = (files: Files, expected = EXPECTED) => checkVsix(pack(files), expected);
/** The good package without the files whose path matches. */
const without = (pattern: RegExp): Files => Object.fromEntries(Object.entries(GOOD).filter(([name]) => !pattern.test(name)));
const withManifest = (from: string | RegExp, to: string): Files => ({ ...GOOD, 'extension.vsixmanifest': MANIFEST.replace(from, to) });

test('a right package has no problem', () => {
  expect(problems(GOOD)).toEqual([]);
});

test('the longest name and description that the Marketplace takes', () => {
  const longest = MANIFEST.replace('Coverage Tools', 'x'.repeat(80)).replace('Test coverage.', 'x'.repeat(280));
  expect(problems({ ...GOOD, 'extension.vsixmanifest': longest })).toEqual([]);
});

test('names escaped the way packages escape them are the same files', () => {
  const escaped = Object.fromEntries(Object.entries(GOOD).map(([name, data]) => [name.replace('@', '%40'), data]));
  expect(Object.keys(escaped).some((name) => name.includes('%40bcoe'))).toBe(true);
  expect(problems(escaped)).toEqual([]);
});

/** Each of these has exactly one problem, and the message says what to do about it. */
const WRONG: [string, Files, RegExp][] = [
  // The size.
  ['above 5 MB', { ...GOOD, 'big.bin': randomBytes(MAX_PACKAGE_BYTES) }, /5,242,880 bytes.*"big\.bin"/s],

  // What Visual Studio and the Marketplace need.
  ['no manifest', without(/^extension\.vsixmanifest$/), /extension\.vsixmanifest is missing/],
  ['a manifest that is not XML', { ...GOOD, 'extension.vsixmanifest': 'oops' }, /extension\.vsixmanifest.*Invalid manifest/s],
  ['no manifest.json', without(/^manifest\.json$/), /manifest\.json is missing.*VSSDK/s],
  ['no catalog.json', without(/^catalog\.json$/), /catalog\.json is missing.*VSSDK/s],
  ['no content types', without(/^\[Content_Types\]\.xml$/), /\[Content_Types\]\.xml is missing.*VSSDK/s],
  ['no license', without(/^LICENSE$/), /License.*"LICENSE".*not in the package/s],
  ['an empty license', { ...GOOD, LICENSE: '' }, /"LICENSE".*empty/s],
  ['a manifest without a license', withManifest(/<License>.*<\/License>/, ''), /no License/],
  ['no icon', without(/^images\/icon\.png$/), /Icon.*"images\\\\icon\.png".*not in the package/s],
  ['a manifest without an icon', withManifest(/<Icon>.*<\/Icon>/, ''), /no Icon/],
  ['no preview image', without(/^images\/preview\.png$/), /PreviewImage.*not in the package/s],
  ['no .pkgdef', without(/\.pkgdef$/), /\.pkgdef.*GeneratePkgDefFile/s],
  ['an empty .pkgdef', { ...GOOD, 'CoverageTools.VisualStudio.pkgdef': '' }, /\.pkgdef".*empty/s],
  ['a manifest that registers no package', withManifest(/<Asset Type="Microsoft.VisualStudio.VsPackage".*\/>/, ''), /VsPackage.*window/s],
  ['a manifest that registers nothing for the editor', withManifest(/<Asset Type="Microsoft.VisualStudio.MefComponent".*\/>/, ''), /MefComponent.*editor/s],
  ['a manifest that points to a file that is not there', without(/^CoverageTools\.VisualStudio\.dll$/), /"CoverageTools\.VisualStudio\.dll".*not in the package/s],
  ['a manifest with a token the build did not replace', withManifest('Path="CoverageTools.VisualStudio.dll"', 'Path="|%CurrentProject%|"'), /"\|%CurrentProject%\|".*not in the package/s],

  // Who and what it is.
  ['no description', withManifest(/<Description>.*<\/Description>/, ''), /Description.*0 characters.*280/s],
  ['a description too long', withManifest('Test coverage.', 'x'.repeat(281)), /Description.*281 characters.*280/s],
  ['a name too long', withManifest('Coverage Tools', 'x'.repeat(81)), /DisplayName.*81 characters.*80/s],
  ['another version', withManifest('Version="0.1.2"', 'Version="0.1.0"'), /version "0\.1\.0".*0\.1\.2.*visualstudio-version\.mjs set 0\.1\.2/s],
  ['another identity', withManifest('Id="DaniloFG.CoverageTools.VisualStudio"', 'Id="CoverageTools.Probe"'), /"CoverageTools\.Probe".*DaniloFG\.CoverageTools\.VisualStudio/s],
  ['another publisher', withManifest('Publisher="DaniloFG"', 'Publisher="Someone"'), /publisher "Someone".*DaniloFG/s],

  // Where it installs.
  ['no ARM64', withManifest(target('arm64'), ''), /arm64.*InstallationTarget/s],
  ['no x64', withManifest(target('amd64'), ''), /amd64.*InstallationTarget/s],
  ['a range without an end', withManifest(target('amd64'), target('amd64', '[17.0,)')), /"\[17\.0,\)".*\[17\.0,19\.0\)/s],
  ['another range', withManifest(target('arm64'), target('arm64', '[17.4,19.0)')), /"\[17\.4,19\.0\)".*\[17\.0,19\.0\)/s],
  ['32 bits', withManifest(target('arm64'), target('arm64') + target('x86')), /"x86"/],
  // The runners have the Enterprise edition: an extension that only installs there passes every other test.
  ['one edition only', withManifest('Id="Microsoft.VisualStudio.Community"', 'Id="Microsoft.VisualStudio.Enterprise"'), /"Microsoft\.VisualStudio\.Enterprise".*Microsoft\.VisualStudio\.Community/s],

  // What must stay out.
  ['debug symbols', { ...GOOD, 'CoverageTools.Core.pdb': 'x' }, /"CoverageTools\.Core\.pdb".*IncludeDebugSymbolsInVSIXContainer/s],
  ['a test assembly', { ...GOOD, 'CoverageTools.Core.Tests.dll': 'x' }, /"CoverageTools\.Core\.Tests\.dll".*test/s],
  ['an integration test assembly', { ...GOOD, 'CoverageTools.VisualStudio.IntegrationTests.dll': 'x' }, /IntegrationTests\.dll".*test/s],
  ['a test framework', { ...GOOD, 'xunit.assert.dll': 'x' }, /"xunit\.assert\.dll".*test/s],
  ['the test host', { ...GOOD, 'testhost.net472.exe': 'x' }, /"testhost\.net472\.exe".*test/s],
  ['a test folder', { ...GOOD, 'tests/golden/model.json': '{}' }, /"tests\/golden\/model\.json".*test/s],
  ['a Visual Studio assembly', { ...GOOD, 'Microsoft.VisualStudio.Shell.15.0.dll': 'x' }, /come with Visual Studio: "Microsoft\.VisualStudio\.Shell\.15\.0\.dll".*ExcludeAssets/s],
  ['Newtonsoft.Json', { ...GOOD, 'Newtonsoft.Json.dll': 'x' }, /come with Visual Studio: "Newtonsoft\.Json\.dll".*ExcludeAssets/s],
  ['a library that is not ours', { ...GOOD, 'lib/Some.Library.dll': 'x' }, /not ours: "lib\/Some\.Library\.dll"/],
  ['an absolute path', { ...GOOD, '/etc/passwd': 'x' }, /"\/etc\/passwd".*path/s],
  ['a path with a drive', { ...GOOD, 'C:/Windows/x.txt': 'x' }, /"C:\/Windows\/x\.txt".*path/s],
  ['a path that goes up', { ...GOOD, '../node_modules/x.txt': 'x' }, /"\.\.\/node_modules\/x\.txt".*Link/s],
  ['a path that goes up in the middle', { ...GOOD, 'a/../../x.txt': 'x' }, /"a\/\.\.\/\.\.\/x\.txt".*path/s],
  ['an escaped path that goes up', { ...GOOD, '%2e%2e/x.txt': 'x' }, /"\.\.\/x\.txt".*path/s],
  ['a path with backslashes', { ...GOOD, 'a\\b.txt': 'x' }, /"a\\\\b\.txt".*path/s],
  ['a path with a control character', { ...GOOD, 'a\nb.txt': 'x' }, /"a\\nb\.txt".*path/s],
  ['the same path twice for Windows', { ...GOOD, license: 'x' }, /"license".*"LICENSE"|"LICENSE".*"license"/s],

  // c8.
  ['no c8', without(/^node_modules\//), /c8 is missing/],
  ['no c8 executable', without(/c8\/bin\/c8\.js$/), /c8 is missing/],
  ['a file of c8', without(/c8\/lib\/report\.js$/), /node_modules\/c8\/lib\/commands\/index\.js.*"\.\.\/report"/s],
  ['a package that c8 loads', without(/@bcoe/), /node_modules\/c8\/lib\/report\.js.*"@bcoe\/v8-coverage"/s],
  ['a file without extension', without(/yargs\/yargs$/), /"yargs\/yargs"/],
  ['a data file', without(/data\.json$/), /"\.\/data"/],
  ['the file behind a condition of "exports"', without(/yargs-parser\/build\/index\.cjs$/), /"yargs-parser"/],
  ['a dependency of a dependency', without(/convert-source-map/), /v8-to-istanbul\/dist\/commonjs\/index\.js.*"convert-source-map"/s],
  ['the package.json that says a folder is not of ES modules', without(/yargs\/helpers\/package\.json$/), /"yargs\/helpers".*ES module.*package\.json/s],
  ['the reporter the extension asks for', without(/istanbul-reports\/lib\/json/), /istanbul-reports\/lib\/json/],
  ['only the .js files of c8 and its packages', without(/^node_modules\/.*(?<!\.js)$/), /"yargs\/yargs"/],
  ['a package.json that is not JSON', { ...GOOD, 'node_modules/yargs/package.json': '{' }, /"node_modules\/yargs\/package\.json".*JSON/s],
];

test.each(WRONG)('%s: one problem', (_name, files, message) => {
  const found = problems(files);
  expect(found).toHaveLength(1);
  expect(found[0]).toMatch(message);
});

test('what c8 can do without is not a problem', () => {
  // An optional peer, a package only of types, and the ES module twin of a file that is loaded with require.
  expect(Object.keys(GOOD).join()).not.toMatch(/monocart|@types|esm\.mjs/);
  expect(problems(without(/yargs\/yargs\.mjs$/))).toEqual([]);
});

test('the tests that c8\'s own packages ship are not test code of ours', () => {
  expect(problems({ ...GOOD, 'node_modules/isexe/test/basic.js': 'x', 'node_modules/test-exclude/index.js': 'x' })).toEqual([]);
});

test('every problem is reported, not only the first', () => {
  const found = problems({
    ...without(/^LICENSE$|\.pkgdef$/),
    'extension.vsixmanifest': MANIFEST.replace('0.1.2', '9.9.9'),
    'x.pdb': 'x',
  });
  expect(found).toHaveLength(4);
});

test('a problem with many files names a few and counts the rest', () => {
  const symbols = Object.fromEntries(Array.from({ length: 40 }, (_, i) => [`s${i}.pdb`, 'x']));
  const found = problems({ ...GOOD, ...symbols });
  expect(found).toHaveLength(1);
  expect(found[0]).toMatch(/and 35 more/);
});

describe('a file that is not a right zip', () => {
  test.each<[string, Buffer, RegExp]>([
    ['text', Buffer.from('<html>not a package</html>'.repeat(10)), /not a zip/i],
    ['cut in half', pack(GOOD).subarray(0, 4000), /not a zip/i],
    ['a damaged file inside', zip([{ name: 'a.txt', data: 'abc', crc: 1 }]), /corrupted/i],
  ])('%s: one problem, with nothing guessed about the content', (_name, buffer, message) => {
    const found = checkVsix(buffer, EXPECTED);
    expect(found).toHaveLength(1);
    expect(found[0]).toMatch(message);
    expect(found[0]).toMatch(/build the package again/i);
  });
});

describe('with the c8 installed in this repository', () => {
  const MODULES = realpathSync(path.join(ROOT, 'node_modules'));
  let real: Files;

  /** c8 and every package it depends on, as npm laid them out, without what is not run (as .vscodeignore does). */
  beforeAll(() => {
    real = { ...without(/^node_modules\//) };
    const find = (from: string, name: string): string => {
      const candidate = path.join(from, 'node_modules', name);
      return existsSync(path.join(candidate, 'package.json')) ? candidate : find(path.dirname(from), name);
    };
    const add = (dir: string) => {
      const at = (file: string) => `node_modules/${path.relative(MODULES, file).split(path.sep).join('/')}`;
      if (at(path.join(dir, 'package.json')) in real) return;
      const walk = (folder: string) => {
        for (const entry of readdirSync(folder, { withFileTypes: true })) {
          const file = path.join(folder, entry.name);
          if (entry.isDirectory()) {
            if (entry.name !== 'node_modules') walk(file);
          } else if (!/\.(md|markdown|map|[cm]?ts|txt|yml)$|^\./.test(entry.name)) {
            real[at(file)] = readFileSync(file);
          }
        }
      };
      walk(dir);
      const { dependencies = {} } = JSON.parse(readFileSync(path.join(dir, 'package.json'), 'utf8')) as { dependencies?: object };
      for (const name of Object.keys(dependencies)) add(find(dir, name));
    };
    add(path.join(MODULES, 'c8'));
  });

  test('nothing is missing, and the package is well under the limit', () => {
    expect(Object.keys(real).length).toBeGreaterThan(300);
    expect(problems(real)).toEqual([]);
    expect(pack(real).length).toBeLessThan(MAX_PACKAGE_BYTES / 2);
  });

  test.each([
    'node_modules/c8/lib/report.js',
    'node_modules/yargs/yargs.cjs',
    'node_modules/yargs/build/index.cjs',
    'node_modules/istanbul-reports/lib/json/index.js',
    'node_modules/@istanbuljs/schema/index.js',
    'node_modules/foreground-child/dist/commonjs/watchdog.js',
    'node_modules/test-exclude/package.json',
    'node_modules/minipass/package.json',
    'node_modules/minipass/dist/commonjs/package.json',
  ])('without %s c8 does not start, and the check says so', (file) => {
    expect(Object.keys(real)).toContain(file);
    const rest = { ...real };
    delete rest[file];
    const found = problems(rest);
    expect(found).toHaveLength(1);
    expect(found[0]).toMatch(/c8/);
  });
});

describe('the command', () => {
  let dir: string;

  beforeAll(() => {
    dir = realpathSync(mkdtempSync(path.join(tmpdir(), 'check-vsix-')));
    writeFileSync(path.join(dir, 'good.vsix'), pack(GOOD));
    writeFileSync(path.join(dir, 'bad.vsix'), pack({ ...without(/^LICENSE$/), 'a::error::b\n::warning::c.pdb': 'x' }));
  });

  afterAll(() => rmSync(dir, { recursive: true, force: true }));

  // GITHUB_ACTIONS is set by hand: these tests run in Actions too.
  const run = (args: string[], env: Record<string, string> = {}) =>
    spawnSync(process.execPath, [path.join(ROOT, 'scripts/check-vsix.mjs'), ...args], {
      cwd: dir,
      encoding: 'utf8',
      env: { ...process.env, GITHUB_ACTIONS: '', ...env },
    });

  test('a right package: its size, and exit code 0', () => {
    const result = run(['good.vsix', '0.1.2']);
    expect(result).toMatchObject({ status: 0, stderr: '' });
    expect(result.stdout).toMatch(/good\.vsix: [\d,]+ bytes \(limit 5,242,880\), \d+ files, version 0\.1\.2/);
  });

  test('a wrong one: every problem, and exit code 1', () => {
    const result = run(['bad.vsix', '0.1.3']);
    expect(result.status).toBe(1);
    expect(result.stderr).toMatch(/LICENSE/);
    expect(result.stderr).toMatch(/0\.1\.3/);
    expect(result.stderr).toMatch(/\.pdb/);
  });

  test('in GitHub Actions each problem is an annotation, and a name in the package cannot make another', () => {
    const result = run(['bad.vsix', '0.1.2'], { GITHUB_ACTIONS: 'true' });
    expect(result.status).toBe(1);
    const lines = result.stdout.trim().split('\n');
    expect(lines.filter((line) => line.startsWith('::error::')).length).toBe(3); // the license, the path and the .pdb
    expect(lines.filter((line) => /^\s*::(?!error::)/.test(line))).toEqual([]);
  });

  test.each([[[]], [['good.vsix']], [['good.vsix', 'abc']], [['good.vsix', '0.1.2', 'x']]])('bad arguments %j: the usage', (args) => {
    const result = run(args);
    expect(result.status).toBe(1);
    expect(result.stderr).toMatch(/usage/i);
  });

  test('a file that does not exist: a message, not a stack', () => {
    const result = run(['none.vsix', '0.1.2']);
    expect(result.status).toBe(1);
    expect(result.stderr).toMatch(/none\.vsix/);
    expect(result.stderr).not.toMatch(/\n\s+at /);
  });
});
