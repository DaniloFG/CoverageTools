import { execFileSync, spawnSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { afterEach, beforeEach, describe, expect, test } from 'vitest';
import { parse } from 'yaml';
import { MANIFEST as MANIFEST_FILE, TAG_PREFIX } from '../../../scripts/visualstudio-version.mjs';
import { GOOD, MANIFEST, pack, type Files } from './vsix';

const ROOT = path.resolve(__dirname, '../../..');

interface Step {
  name?: string;
  id?: string;
  uses?: string;
  run?: string;
  if?: string;
  env?: Record<string, string>;
  with?: Record<string, unknown>;
}

interface Job {
  'runs-on'?: string;
  uses?: string;
  with?: Record<string, string>;
  strategy?: { matrix: { os: string[] } };
  needs?: string | string[];
  if?: string;
  'timeout-minutes'?: number;
  permissions?: Record<string, string>;
  outputs?: Record<string, string>;
  env?: Record<string, string>;
  steps?: Step[];
}

interface Workflow {
  on: {
    push: { branches: string[]; paths: string[]; tags: string[] };
    workflow_dispatch: { inputs: Record<string, { description: string; required: boolean }> };
  };
  permissions: Record<string, string>;
  concurrency: { group: string; 'cancel-in-progress': boolean };
  defaults: { run: { shell: string } };
  env: Record<string, string>;
  jobs: Record<string, Job>;
}

function load(name: string) {
  const text = readFileSync(path.join(ROOT, '.github/workflows', name), 'utf8');
  return { text, workflow: parse(text) as Workflow };
}

const { text, workflow } = load('publish-visualstudio.yml');
const { workflow: ofVisualStudioCode } = load('publish-extension.yml');
const { workflow: ofVisualStudio } = load('visualstudio.yml');
const { version, tests, 'visual-studio': visualStudio, publish } = workflow.jobs;
const steps = (job: Job) => job.steps ?? [];
const allSteps = Object.values(workflow.jobs).flatMap(steps);

/**
 * Whether a branch, tag or path filter lets a name through, by the rules of GitHub: `*` is anything but "/", `**` is
 * anything, and the last pattern that matches decides, against when it starts with "!". The other characters that
 * have a meaning there are refused, not guessed.
 */
function lets(patterns: string[], name: string): boolean {
  return patterns.reduce((through, pattern) => {
    const positive = pattern.replace(/^!/, '');
    if (/[?+[\]\\!]/.test(positive)) throw new Error(`the test does not know the pattern ${pattern}`);
    const source = positive.replace(/[.{}()^$|]/g, '\\$&').replace(/\*+/g, (stars) => (stars === '*' ? '[^/]*' : '.*'));
    return new RegExp(`^${source}$`).test(name) ? positive === pattern : through;
  }, false);
}

test('the filters are read as GitHub documents them', () => {
  expect(lets(['v2*'], 'v2.9')).toBe(true);
  expect(lets(['v2*'], 'xv2')).toBe(false);
  expect(lets(['*'], 'releases/10')).toBe(false);
  expect(lets(['**'], 'releases/10')).toBe(true);
  expect(lets(['docs/**'], 'docs/a/b.md')).toBe(true);
  expect(lets(['sub/**', '!sub/docs/**'], 'sub/docs/a.md')).toBe(false);
  expect(lets(['*.md'], 'READMExmd')).toBe(false);
});

describe('what starts it', () => {
  test('a merge to main, a tag of its own, or a person', () => {
    expect(Object.keys(workflow.on).sort()).toEqual(['push', 'workflow_dispatch']);
    expect(workflow.on.push.branches).toEqual(['main']);
    expect(workflow.on.push.tags).toEqual([`${TAG_PREFIX}*`]);
    expect(Object.keys(workflow.on.workflow_dispatch.inputs)).toEqual(['version']);
    expect(workflow.on.workflow_dispatch.inputs.version.required).toBe(false);
  });

  test.each(['0.1.0', '0.1.10', '1.0.0', '20.3.4'])('a tag of version %s starts the workflow of its extension only', (number) => {
    expect(lets(workflow.on.push.tags, TAG_PREFIX + number)).toBe(true);
    expect(lets(ofVisualStudioCode.on.push.tags, TAG_PREFIX + number)).toBe(false);
    expect(lets(ofVisualStudioCode.on.push.tags, `v${number}`)).toBe(true);
    expect(lets(workflow.on.push.tags, `v${number}`)).toBe(false);
  });

  test('what goes into the package or on its page', () => {
    const page = JSON.parse(readFileSync(path.join(ROOT, 'visualstudio/publishManifest.json'), 'utf8')) as {
      overview: string;
      assetFiles: { pathOnDisk: string }[];
    };
    const files = [
      MANIFEST_FILE,
      'visualstudio/src/CoverageTools.Core/Parsers/Lcov.cs',
      'visualstudio/Directory.Build.props',
      'visualstudio/Directory.Build.targets',
      'visualstudio/publishManifest.json',
      'visualstudio/CHANGELOG.md',
      'visualstudio/images/icon.png',
      'visualstudio/images/preview.png',
      ...[page.overview, ...page.assetFiles.map((asset) => asset.pathOnDisk)].map((file) => path.posix.join('visualstudio', file)),
      'LICENSE',
      'package-lock.json', // the c8 that goes along
      'scripts/visualstudio-c8.mjs', // and which of its files
    ];
    for (const file of files) expect([file, lets(workflow.on.push.paths, file)]).toEqual([file, true]);
  });

  test('and nothing else', () => {
    const files = [
      'visualstudio/tests/CoverageTools.Core.Tests/Model/ModelGoldenTests.cs',
      'visualstudio/CoverageTools.VisualStudio.sln',
      'scripts/check-vsix.mjs',
      '.github/workflows/visualstudio.yml',
      'src/extension.ts',
      'README.md',
      'CHANGELOG.md',
      'package.json',
    ];
    for (const file of files) expect([file, lets(workflow.on.push.paths, file)]).toEqual([file, false]);
  });

  test('a merge that touches only the extension for Visual Studio does not publish the one for VS Code', () => {
    const files = execFileSync('git', ['ls-files', 'visualstudio', '.github'], { cwd: ROOT, encoding: 'utf8' }).trim().split('\n');
    expect(files.length).toBeGreaterThan(10);
    expect(files.filter((file) => lets(ofVisualStudioCode.on.push.paths, file))).toEqual([]);
  });

  test('every path it watches exists', () => {
    const missing = workflow.on.push.paths.filter((pattern) => !existsSync(path.join(ROOT, pattern.replace(/\/\*\*$/, ''))));
    expect(missing).toEqual([]);
  });

  test('one publication at a time, never cancelled, and not in the way of the one for VS Code', () => {
    expect(workflow.concurrency['cancel-in-progress']).toBe(false);
    expect(workflow.concurrency.group).toBe('publish-visualstudio');
    expect(ofVisualStudioCode.concurrency.group).not.toBe(workflow.concurrency.group);
  });
});

describe('what it is allowed to do', () => {
  test('only the job that publishes can write, and only the release', () => {
    expect(workflow.permissions).toEqual({ contents: 'read' });
    const own = Object.entries(workflow.jobs).filter(([, job]) => job.permissions !== undefined);
    expect(own.map(([name, job]) => [name, job.permissions])).toEqual([['publish', { contents: 'write' }]]);
    const checkout = steps(publish).find((step) => step.uses?.startsWith('actions/checkout@'));
    expect(checkout?.with, 'the token that writes would stay in .git/config').toEqual({ 'persist-credentials': false });
  });

  test('the token of the Marketplace reaches one step, by its environment', () => {
    expect(text.match(/secrets\b/g)).toHaveLength(1);
    const withToken = allSteps.filter((step) => step.env?.VSCE_PAT === '${{ secrets.VSCE_PAT }}');
    expect(withToken.map((step) => step.id)).toEqual(['marketplace']);
    expect(steps(publish)).toContain(withToken[0]);
    // The workflow that is called gets none: it would have to be handed over.
    expect(visualStudio).not.toHaveProperty('secrets');
  });

  test('no expression appears inside a run: block', () => {
    const runs = allSteps.filter((step) => step.run !== undefined);
    expect(runs.length).toBeGreaterThan(8);
    for (const step of runs) expect(step.run).not.toContain('${{');
  });

  test('what the event brings reaches the shell only by the environment of the step that validates it', () => {
    const lines = text.split('\n').filter((line) => /\$\{\{[^}]*github\.(event|ref|head)/.test(line));
    expect(lines.map((line) => line.trim()).sort()).toEqual([
      'EVENT_NAME: ${{ github.event_name }}',
      'INPUT_VERSION: ${{ github.event.inputs.version }}',
      'REF_NAME: ${{ github.ref_name }}',
      'REF_TYPE: ${{ github.ref_type }}',
    ]);
    const step = steps(version).find((s) => s.id === 'version');
    expect(Object.keys(step?.env ?? {}).sort()).toEqual(['EVENT_NAME', 'INPUT_VERSION', 'REF_NAME', 'REF_TYPE']);
  });
});

describe('the jobs', () => {
  const uses = (job: Job, action: string) => steps(job).filter((step) => step.uses?.startsWith(`${action}@`));

  test('the version is chosen with every tag at hand', () => {
    expect(uses(version, 'actions/checkout')[0].with).toEqual({ 'fetch-depth': 0 });
  });

  test('nothing is published before the tests of both systems and those in Visual Studio', () => {
    expect(publish.needs).toEqual(['version', 'tests', 'visual-studio']);
    expect(publish['runs-on']).toMatch(/^windows-/);
    expect(tests.needs).toBe('version');
    expect(tests['runs-on']).toBe('${{ matrix.os }}');
    expect(tests.strategy?.matrix.os).toEqual([expect.stringMatching(/^ubuntu-/), expect.stringMatching(/^windows-/)]);
    expect(steps(tests).filter((step) => step.run?.includes('dotnet test'))).toEqual([
      { run: 'dotnet test "$CORE_TESTS" -c Release' },
      { if: "runner.os == 'Windows'", run: 'dotnet test "$WINDOWS_TESTS" -c Release' },
    ]);
  });

  test('with nothing new to publish, only the version is chosen', () => {
    for (const job of [tests, visualStudio, publish]) expect(job.if).toBe("needs.version.outputs.publish == 'true'");
    expect(version.if).toBeUndefined();
  });

  test('none can hold the next publication for hours', () => {
    const own = Object.values(workflow.jobs).filter((job) => job.uses === undefined);
    expect(own).toHaveLength(3);
    for (const job of [...own, ...Object.values(ofVisualStudio.jobs)]) expect(job['timeout-minutes']).toBeLessThanOrEqual(45);
  });

  test('the package that is published is the one that was tested in Visual Studio, with the version of this run', () => {
    expect(visualStudio).toEqual({
      needs: 'version',
      if: expect.any(String) as string,
      uses: './.github/workflows/visualstudio.yml',
      with: { version: '${{ needs.version.outputs.version }}' },
    });
    // What one job of it makes, each of its tests installs, and this workflow takes, is the same artifact.
    const { package: packaging, integration } = ofVisualStudio.jobs;
    const [{ name }] = uses(packaging, 'actions/upload-artifact').map((step) => step.with ?? {});
    expect(integration.needs).toBe('package');
    expect(uses(integration, 'actions/download-artifact')[0].with).toMatchObject({ name });
    expect(uses(publish, 'actions/download-artifact').map((step) => step.with)).toEqual([
      { name, path: 'release' },
      { name: 'release-notes', path: 'release' },
    ]);
    // Neither made nor changed on the way.
    expect(steps(publish).filter((step) => /dotnet (build|test|publish|pack)|visualstudio-version/.test(step.run ?? ''))).toEqual([]);
  });

  test('the places of the parts are said once, and exist', () => {
    const places = Object.values(workflow.env).filter((value) => value.startsWith('visualstudio/'));
    expect(places).toHaveLength(4);
    for (const place of places) expect([place, existsSync(path.join(ROOT, place))]).toEqual([place, true]);
    expect(MANIFEST_FILE.startsWith(`${workflow.env.EXTENSION}/`)).toBe(true);
    for (const step of allSteps) expect(`${step.run} ${JSON.stringify(step.with)}`).not.toContain('visualstudio/');
  });

  // Of VsixPublisher 18.13.1091 the upload is refused, and 18.12.1606 cannot load what it signs in with: the one that
  // publishes is pinned apart from the build.
  test('the tool that publishes is a pinned one, found where the restore with that version puts it', () => {
    const find = steps(publish).find((step) => step.id === 'tool');
    expect(find?.env).toEqual({ PUBLISHER_BUILD_TOOLS: '18.5.40034' });
    for (const command of ['dotnet restore', 'dotnet msbuild']) {
      const line = find?.run?.split('\n').find((l) => l.includes(command));
      expect(line).toContain('-p:VssdkBuildToolsVersion="$PUBLISHER_BUILD_TOOLS"');
    }
    expect(find?.run).toContain('-getProperty:VsSDKToolsPath');
    expect(text).not.toMatch(/buildtools[\\/]|program files/i);
  });

  test('the release: a tag of its own, the package and the notes, and never the latest of the repository', () => {
    const release = steps(publish).at(-1);
    expect(release?.uses).toBe('softprops/action-gh-release@v2');
    // The same condition as the VS Code workflow, whose own test explains it.
    const theirs = steps(ofVisualStudioCode.jobs.publish).find((step) => step.uses === 'softprops/action-gh-release@v2');
    expect(release?.if).toBe(theirs?.if);
    expect(release?.with).toEqual({
      tag_name: `${TAG_PREFIX}\${{ needs.version.outputs.version }}`,
      name: 'Coverage Tools for Visual Studio ${{ needs.version.outputs.version }}',
      target_commitish: '${{ github.sha }}',
      files: 'release/*.vsix',
      fail_on_unmatched_files: true,
      body_path: 'release/release-notes.md',
      generate_release_notes: false,
      make_latest: false,
    });
  });
});

// Takes the place of dotnet, which only says where VsixPublisher is.
const DOTNET = `#!/usr/bin/env node
if (process.argv[2] === 'msbuild') process.stdout.write(process.env.FAKES + '\\r\\n');
`;
const VSIX_PUBLISHER = `#!/usr/bin/env node
const args = process.argv.slice(2);
require('node:fs').writeFileSync(process.env.FAKES + '/publisher.json', JSON.stringify(args));
console.log(args.join(' ') + "\\r\\nVSSDK: information VsixPub0038 : Uploaded 'Coverage Tools' to the marketplace.\\r");
`;

// The Windows jobs run in bash too, but in the one of Git, which is not always the first of the PATH.
describe.skipIf(process.platform === 'win32')('its commands, with other programs in the place of dotnet and VsixPublisher', () => {
  const TOKEN = 'not-a-real-token';
  let repo: string;
  let fakes: string;
  let manifest: string;
  let values: Record<string, string>;

  beforeEach(() => {
    repo = realpathSync(mkdtempSync(path.join(tmpdir(), 'publish visual studio ')));
    fakes = path.join(repo, 'fakes');
    mkdirSync(fakes);
    for (const file of ['scripts', 'visualstudio/CHANGELOG.md', 'visualstudio/publishManifest.json']) {
      cpSync(path.join(ROOT, file), path.join(repo, file), { recursive: true });
    }
    manifest = MANIFEST.replace('Version="0.1.2"', 'Version="0.1.0"');
    mkdirSync(path.join(repo, path.dirname(MANIFEST_FILE)), { recursive: true });
    writeFileSync(path.join(repo, MANIFEST_FILE), manifest);
    for (const [name, program] of [['dotnet', DOTNET], ['VsixPublisher.exe', VSIX_PUBLISHER]]) {
      writeFileSync(path.join(fakes, name), program, { mode: 0o755 });
    }
    const git = (...args: string[]) => execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@example.com', ...args], { cwd: repo });
    git('init', '-q');
    git('add', 'scripts');
    git('-c', 'commit.gpgsign=false', 'commit', '-q', '-m', 'first');

    values = {
      'github.event.inputs.version': '',
      'github.event_name': 'push',
      'github.ref_type': 'branch',
      'github.ref_name': 'main',
      'secrets.VSCE_PAT': TOKEN,
    };
  });

  afterEach(() => rmSync(repo, { recursive: true, force: true }));

  /** Puts the values of this run in the place of the expressions; one that is not known is an error. */
  const fill = (source: string) =>
    source.replace(/\$\{\{\s*(.+?)\s*\}\}/g, (_all, name: string) => {
      if (values[name] === undefined) throw new Error(`nothing gave a value to ${name}`);
      return values[name];
    });

  /** Runs the commands of a job as GitHub does, with the environment and the outputs that the workflow gives them. */
  function run(name: string): { failed?: string; log: string } {
    const job = workflow.jobs[name];
    let log = '';
    for (const step of steps(job).filter((s) => s.run !== undefined)) {
      const output = path.join(fakes, 'github-output');
      writeFileSync(output, '');
      const given = Object.entries({ ...workflow.env, ...job.env, ...step.env }).map(([key, value]) => [key, fill(value)]);
      const env = { PATH: `${fakes}:${process.env.PATH}`, HOME: process.env.HOME, FAKES: fakes, GITHUB_WORKSPACE: repo, GITHUB_OUTPUT: output };
      const result = spawnSync(workflow.defaults.run.shell, ['--noprofile', '--norc', '-eo', 'pipefail', '-c', step.run ?? ''], {
        cwd: repo,
        encoding: 'utf8',
        env: { ...env, ...Object.fromEntries(given) },
      });
      log += result.stdout + result.stderr;
      if (result.status !== 0) return { failed: step.name ?? step.run, log };
      for (const [, key, value] of readFileSync(output, 'utf8').matchAll(/^(\w+)=(.*)$/gm)) values[`steps.${step.id}.outputs.${key}`] = value;
    }
    for (const [key, value] of Object.entries(job.outputs ?? {})) values[`needs.${name}.outputs.${key}`] = fill(value);
    return { log };
  }

  const vsix = () => path.join(repo, 'release/CoverageTools.VisualStudio.vsix');

  /** Leaves the package where the artifact of the workflow that was called is downloaded. */
  const download = (files: Files = { ...GOOD, 'extension.vsixmanifest': manifest }) => {
    mkdirSync(path.dirname(vsix()), { recursive: true });
    writeFileSync(vsix(), pack(files));
  };

  /** Whether the release is made, given what the steps before it said. Only the operators of this condition are known. */
  const releases = () =>
    (steps(publish).at(-1)?.if ?? '').split('||').some((side) =>
      side.replace(/[()]/g, '').split('&&').every((comparison) => {
        const [, name, value] = /^\s*([\w.]+) == '(\w+)'\s*$/.exec(comparison) ?? [];
        if (name === undefined) throw new Error(`the test does not know the condition ${comparison}`);
        return values[name] === value;
      }),
    );

  test('a first merge: from the version to the Marketplace', () => {
    expect(run('version').failed).toBeUndefined();
    expect(values).toMatchObject({ 'needs.version.outputs.version': '0.1.0', 'needs.version.outputs.publish': 'true' });

    download();
    const published = run('publish');
    expect(published.failed).toBeUndefined();
    expect(JSON.parse(readFileSync(path.join(fakes, 'publisher.json'), 'utf8'))).toEqual([
      'publish',
      ...['-payload', vsix()],
      ...['-publishManifest', path.join(repo, 'visualstudio/publishManifest.json')],
      ...['-personalAccessToken', TOKEN],
    ]);
    expect(published.log).toContain('-personalAccessToken ***');
    expect(published.log).not.toContain(TOKEN);
    expect(values).toMatchObject({ 'steps.marketplace.outputs.configured': 'true', 'steps.marketplace.outputs.published': 'true' });
    expect(releases()).toBe(true);
    expect(readFileSync(path.join(repo, 'release/release-notes.md'), 'utf8')).toMatch(/^### Added\n/);
  });

  test('without the token: a warning, nothing sent, and the release all the same', () => {
    values['secrets.VSCE_PAT'] = ''; // what a secret that does not exist is
    run('version');
    download();
    const { failed, log } = run('publish');
    expect(failed).toBeUndefined();
    expect(log).toMatch(/^::warning::Secret VSCE_PAT is not configured: the extension was NOT published/m);
    expect(existsSync(path.join(fakes, 'publisher.json'))).toBe(false);
    expect(releases()).toBe(true);
  });

  test('a version that is already on the Marketplace: a warning, and no release', () => {
    const says = "console.log('VSSDK: error VsixPub0029 : Version number must increase each time an extension is published.'); process.exit(1);";
    writeFileSync(path.join(fakes, 'VsixPublisher.exe'), `#!/usr/bin/env node\n${says}\n`);
    run('version');
    download();
    expect(run('publish').failed).toBeUndefined();
    expect(releases()).toBe(false);
  });

  test('a typed version: a package with another one is not published', () => {
    values['github.event_name'] = 'workflow_dispatch';
    values['github.event.inputs.version'] = '0.1.7';
    expect(run('version').failed).toBeUndefined();
    expect(fill(visualStudio.with?.version ?? '')).toBe('0.1.7');
    download();
    const { failed, log } = run('publish');
    expect(failed).toMatch(/check/i);
    expect(log).toContain('"0.1.0", and this one is 0.1.7');
  });

  test('a minor version without a section in the changelog stops before anything is built', () => {
    writeFileSync(path.join(repo, 'visualstudio/CHANGELOG.md'), '# Changelog\n\n## [0.1.0]\n\n- The first one.\n');
    values['github.event_name'] = 'workflow_dispatch';
    values['github.event.inputs.version'] = '0.2.0';
    const { failed, log } = run('version');
    expect(failed).toMatch(/release notes/i);
    expect(log).toContain('## [0.2.0]');
  });

  test('a project that does not bring VsixPublisher: the step that looks for it says so', () => {
    run('version');
    download();
    rmSync(path.join(fakes, 'VsixPublisher.exe'));
    const { failed, log } = run('publish');
    expect(failed).toBe('Find VsixPublisher');
    expect(log).toMatch(/^::error::.*Microsoft\.VSSDK\.BuildTools/m);
  });

  test.each<[string, () => Files]>([
    ['something wrong', () => ({ ...GOOD, 'extension.vsixmanifest': manifest, 'x.pdb': 'x' })],
    ['the probe in it', () => ({ ...GOOD, 'extension.vsixmanifest': manifest.replace('DaniloFG.CoverageTools.VisualStudio', 'CoverageTools.Probe') })],
  ])('a package with %s is not published', (_name, files) => {
    run('version');
    download(files());
    expect(run('publish').failed).toMatch(/check/i);
    expect(existsSync(path.join(fakes, 'publisher.json'))).toBe(false);
  });
});
