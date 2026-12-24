import { readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { zip } from './zip';

/** What is in a package: the content of each file, by its path. */
export type Files = Record<string, string | Buffer>;

export const target = (architecture: string, range = '[17.0,19.0)') =>
  `<InstallationTarget Id="Microsoft.VisualStudio.Community" Version="${range}"><ProductArchitecture>${architecture}</ProductArchitecture></InstallationTarget>`;

export const MANIFEST = `<?xml version="1.0" encoding="utf-8"?>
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

/** A package with nothing wrong, of version 0.1.2. */
export const GOOD: Files = {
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

/** What there is in a folder, by its path from there. */
export const filesOf = (folder: string): Files =>
  Object.fromEntries(
    readdirSync(folder, { recursive: true, withFileTypes: true })
      .filter((entry) => entry.isFile())
      .map((entry) => path.join(entry.parentPath, entry.name))
      .map((file) => [path.relative(folder, file).split(path.sep).join('/'), readFileSync(file)]),
  );

export const pack = (files: Files) => zip(Object.entries(files).map(([name, data]) => ({ name, data })));
