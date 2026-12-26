import { execFileSync, spawnSync } from 'node:child_process';
import { copyFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { afterEach, beforeEach, describe, expect, test } from 'vitest';
import { parse } from 'yaml';

const ROOT = path.resolve(__dirname, '../../..');
const WORKFLOW = path.join(ROOT, '.github/workflows/publish-extension.yml');

interface Step {
  name?: string;
  id?: string;
  uses?: string;
  run?: string;
  if?: string;
  'continue-on-error'?: boolean;
  env?: Record<string, string>;
  with?: Record<string, unknown>;
}

interface Job {
  'runs-on': string;
  permissions?: Record<string, string>;
  steps: Step[];
}

interface Workflow {
  name: string;
  on: {
    push: { branches: string[]; paths: string[]; tags: string[] };
    workflow_dispatch: { inputs: Record<string, { description: string; required: boolean }> };
  };
  permissions: Record<string, string>;
  concurrency: { group: string; 'cancel-in-progress': boolean };
  jobs: Record<string, Job>;
}

const text = readFileSync(WORKFLOW, 'utf8');
// YAML 1.2 (the `yaml` package's default) keeps the bare key `on` a string, as GitHub reads it.
const workflow = parse(text) as Workflow;
const steps = workflow.jobs.publish.steps;

function stepNamed(fragment: string): Step {
  const step = steps.find((s) => s.name?.toLowerCase().includes(fragment.toLowerCase()));
  if (!step) throw new Error(`no step named like "${fragment}"`);
  return step;
}

test('triggers on push to main, on v* tags and manually with a version input', () => {
  expect(workflow.on.push.branches).toEqual(['main']);
  expect(workflow.on.push.tags).toEqual(['v*']);
  expect(workflow.on.push.paths).toEqual([
    'src/**',
    'scripts/**',
    '!scripts/check-vsix.*',
    '!scripts/visualstudio-*',
    'package.json',
    'package-lock.json',
    'esbuild.mjs',
    'tsconfig.json',
    '.vscodeignore',
    'README.md',
    'CHANGELOG.md',
    'docs/images/**',
    'media/**',
  ]);
  expect(Object.keys(workflow.on.workflow_dispatch.inputs)).toEqual(['version']);
  expect(workflow.on.workflow_dispatch.inputs.version.required).toBe(false);
  expect(Object.keys(workflow.on).sort()).toEqual(['push', 'workflow_dispatch']);
});

test('CONTRIBUTING.md names every path that publishes, and what of scripts/ does not', () => {
  const contributing = readFileSync(path.join(ROOT, 'CONTRIBUTING.md'), 'utf8');
  const section = /^### When the workflow runs$([\s\S]*?)^### /m.exec(contributing)?.[1];
  for (const pattern of workflow.on.push.paths) expect(section).toContain(`\`${pattern.replace(/^!|\*\*$/g, '')}\``);
});

test('top-level permissions are read-only and only the publish job can write contents', () => {
  expect(workflow.permissions).toEqual({ contents: 'read' });
  expect(Object.keys(workflow.jobs)).toEqual(['publish']);
  expect(workflow.jobs.publish.permissions).toEqual({ contents: 'write' });
});

test('one publication at a time, never cancelled', () => {
  expect(workflow.concurrency).toEqual({ group: 'publish-extension', 'cancel-in-progress': false });
});

test('the steps follow the GitTools order', () => {
  const summary = steps.map((s) => s.uses ?? s.run?.trim().split('\n')[0] ?? s.name);
  expect(summary.slice(0, 7)).toEqual([
    'actions/checkout@v4',
    'actions/setup-node@v4',
    'npm ci',
    'npm run lint',
    'npm run build',
    'npm run check:size',
    'npm test',
  ]);
  expect(steps[0].with).toEqual({ 'fetch-depth': 0 });
  expect(steps[1].with).toEqual({ 'node-version': 22, cache: 'npm' });

  const order = [
    stepNamed('version'),
    stepNamed('release notes'),
    steps.find((s) => s.run?.trim() === 'npm run package'),
    stepNamed('Marketplace'),
    stepNamed('Open VSX'),
    steps.find((s) => s.uses === 'softprops/action-gh-release@v2'),
    steps.find((s) => s.uses === 'actions/upload-artifact@v4'),
  ];
  const indexes = order.map((s) => (s ? steps.indexOf(s) : -1));
  expect(indexes).toEqual([7, 8, 9, 10, 11, 12, 13]);
  expect(steps).toHaveLength(14);
  expect(steps[9].env).toEqual({ NODE_ENV: 'production' });
});

test('no ${{ … }} expression appears inside a run: block', () => {
  const runs = steps.filter((s) => s.run !== undefined);
  expect(runs.length).toBeGreaterThan(5);
  for (const step of runs) expect(step.run).not.toContain('${{');
});

test('event inputs and secrets reach the shell only through env:', () => {
  const lines = text.split('\n').filter((line) => /\$\{\{[^}]*(github\.event|github\.ref|secrets\.)/.test(line));
  expect(lines.length).toBeGreaterThan(0);
  for (const line of lines) {
    // Either an env entry (NAME: ${{ … }}) or an action input under `with:` / an `if:` condition.
    expect(line).toMatch(/^\s+([A-Z_]+|tag_name|if): /);
  }
  expect(stepNamed('version').env).toMatchObject({
    INPUT_VERSION: '${{ github.event.inputs.version }}',
    EVENT_NAME: '${{ github.event_name }}',
    REF_TYPE: '${{ github.ref_type }}',
    REF_NAME: '${{ github.ref_name }}',
  });
  expect(stepNamed('Marketplace').env).toMatchObject({ VSCE_PAT: '${{ secrets.VSCE_PAT }}' });
  expect(stepNamed('Open VSX').env).toMatchObject({ OVSX_PAT: '${{ secrets.OVSX_PAT }}' });
});

test('release notes come from the changelog; a patch may be neutral, a minor or major may not (auto mode)', () => {
  const notes = stepNamed('release notes');
  expect(notes.env).toEqual({ VERSION: '${{ steps.version.outputs.version }}' });
  expect(notes.run).toContain('node scripts/release-notes.mjs "$VERSION" "$RUNNER_TEMP/release-notes.md" auto');
});

test('an Open VSX failure only warns and never stops the release', () => {
  const ovsx = stepNamed('Open VSX');
  expect(ovsx['continue-on-error']).toBe(true);
  expect(ovsx.run).toContain('::warning::');
  expect(ovsx.run).not.toMatch(/exit "\$CODE"/);
  const release = steps.find((s) => s.uses === 'softprops/action-gh-release@v2');
  expect(release?.if).not.toMatch(/ovsx|open/i);
});

test('the Marketplace and Open VSX steps publish release/coverage-tools-<version>.vsix', () => {
  const marketplace = stepNamed('Marketplace');
  expect(marketplace.id).toBe('marketplace');
  expect(marketplace.run).toContain(
    'npx --no-install vsce publish --no-yarn --packagePath release/coverage-tools-"$VERSION".vsix',
  );
  for (const output of ['published=true', 'published=false', 'configured=true', 'configured=false']) {
    expect(marketplace.run).toContain(`echo "${output}" >> "$GITHUB_OUTPUT"`);
  }
  expect(marketplace.run).toMatch(/already exists/);
  expect(stepNamed('Open VSX').run).toContain('npx --no-install ovsx publish release/coverage-tools-"$VERSION".vsix -p "$OVSX_PAT"');
});

test('vsce and ovsx are pinned devDependencies, run without fetching anything', () => {
  const pkg = JSON.parse(readFileSync(path.join(ROOT, 'package.json'), 'utf8')) as { devDependencies: Record<string, string> };
  expect(Object.keys(pkg.devDependencies)).toEqual(expect.arrayContaining(['@vscode/vsce', 'ovsx']));
  const npx = text.split('\n').filter((line) => /\bnpx\b/.test(line));
  expect(npx.length).toBe(2);
  for (const line of npx) expect(line).toMatch(/npx --no-install (vsce|ovsx) /);
});

test('the release step runs on a tag push, after a Marketplace publish, or when VSCE_PAT is absent', () => {
  const release = steps.find((s) => s.uses === 'softprops/action-gh-release@v2');
  const condition = release?.if?.replace(/\s+/g, ' ').trim();
  expect(condition).toBe(
    "(github.event_name == 'push' && github.ref_type == 'tag') || steps.marketplace.outputs.published == 'true' || steps.marketplace.outputs.configured == 'false'",
  );
  // Only a tag push uses the pushed tag; a manual run (even started from a tag) releases v<its version>.
  expect(release?.with).toEqual({
    tag_name: "${{ github.event_name == 'push' && github.ref_type == 'tag' && github.ref_name || format('v{0}', steps.version.outputs.version) }}",
    target_commitish: '${{ github.sha }}',
    files: 'release/*.vsix',
    generate_release_notes: false,
    body_path: '${{ runner.temp }}/release-notes.md',
  });
});

// The publish job runs on ubuntu-latest, so its bash scripts are only run where a POSIX shell and tools are.
test.skipIf(process.platform === 'win32')('a release that is missing: only the push of its tag makes it, as CONTRIBUTING.md says', () => {
  const folder = mkdtempSync(path.join(tmpdir(), 'publish-marketplace-'));
  try {
    const npx = '#!/bin/sh\necho "ERROR  DaniloFG.coverage-tools v0.1.1 already exists."\nexit 1\n';
    writeFileSync(path.join(folder, 'npx'), npx, { mode: 0o755 });
    const output = path.join(folder, 'github-output');
    const env = { PATH: `${folder}:${process.env.PATH}`, GITHUB_OUTPUT: output, VSCE_PAT: 'x', VERSION: '0.1.1' };
    const args = ['--noprofile', '--norc', '-eo', 'pipefail', '-c', stepNamed('Marketplace').run ?? ''];
    const { status, stdout } = spawnSync('bash', args, { env, encoding: 'utf8' });
    expect(status).toBe(0);
    expect(stdout).toMatch(/^::notice::.*push the tag v0\.1\.1/m);
    const outputs = Object.fromEntries([...readFileSync(output, 'utf8').matchAll(/^(\w+)=(.*)$/gm)].map(([, key, value]) => [key, value]));

    // The operators of the condition are those of JavaScript.
    const condition = steps.find((s) => s.uses === 'softprops/action-gh-release@v2')?.if;
    const made = new Function('github', 'steps', `return ${condition}`) as (github: object, steps: object) => boolean;
    const makes = (event_name: string, ref_type: string) => made({ event_name, ref_type }, { marketplace: { outputs } });
    expect(makes('push', 'tag')).toBe(true);
    expect(makes('push', 'branch')).toBe(false); // the merge run again, or a later one
    expect(makes('workflow_dispatch', 'branch')).toBe(false);
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
});

test('with nothing to publish, only the version is chosen', () => {
  const release = steps.find((s) => s.uses === 'softprops/action-gh-release@v2');
  // The release has a condition of its own (above): a tag push, which always publishes, or what the Marketplace step says.
  const after = steps.slice(steps.indexOf(stepNamed('version')) + 1).filter((step) => step !== release);
  expect(after).toHaveLength(5);
  for (const step of after) expect([step, step.if]).toEqual([step, "steps.version.outputs.publish == 'true'"]);
});

test('the .vsix is kept as the coverage-tools-vsix artifact', () => {
  const upload = steps.find((s) => s.uses === 'actions/upload-artifact@v4');
  expect(upload?.with).toEqual({ name: 'coverage-tools-vsix', path: 'release/*.vsix' });
});

describe.skipIf(process.platform === 'win32')('the version step, run in a scratch git repository', () => {
  let repo: string;

  const git = (...args: string[]) =>
    execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@example.com', ...args], { cwd: repo });
  const commit = (message: string) => git('commit', '-q', '--allow-empty', '-m', message);

  const push = { EVENT_NAME: 'push', REF_TYPE: 'branch', REF_NAME: 'main', INPUT_VERSION: '' };
  const manual = (version: string) => ({ ...push, EVENT_NAME: 'workflow_dispatch', INPUT_VERSION: version });
  const tag = (name: string) => ({ ...push, REF_TYPE: 'tag', REF_NAME: name });

  // 0.1.0 is out, and a merge came after it.
  beforeEach(() => {
    repo = mkdtempSync(path.join(tmpdir(), 'publish-version-'));
    mkdirSync(path.join(repo, 'scripts'));
    copyFileSync(path.join(ROOT, 'scripts/extension-version.mjs'), path.join(repo, 'scripts/extension-version.mjs'));
    git('init', '-q');
    writeFileSync(path.join(repo, 'package.json'), '{ "name": "x", "version": "0.1.0" }\n');
    git('add', '.');
    git('commit', '-q', '-m', 'init');
    git('tag', 'v0.1.0');
    commit('a merge');
  });

  afterEach(() => rmSync(repo, { recursive: true, force: true }));

  function runVersionStep(env: Record<string, string>) {
    writeFileSync(path.join(repo, 'package.json'), '{ "name": "x", "version": "0.1.0" }\n');
    const output = path.join(repo, 'github-output');
    writeFileSync(output, '');
    // GitHub runs `run:` blocks with `bash --noprofile --norc -eo pipefail`.
    const result = spawnSync('bash', ['--noprofile', '--norc', '-eo', 'pipefail', '-c', stepNamed('version').run ?? ''], {
      cwd: repo,
      encoding: 'utf8',
      env: { PATH: process.env.PATH, HOME: process.env.HOME, GITHUB_OUTPUT: output, ...env },
    });
    const pkg = JSON.parse(readFileSync(path.join(repo, 'package.json'), 'utf8')) as { version: string };
    return { status: result.status, stdout: result.stdout, output: readFileSync(output, 'utf8'), version: pkg.version };
  }

  test('empty input on a branch push: the automatic version (next patch of the last tag)', () => {
    const r = runVersionStep(push);
    expect(r).toMatchObject({ status: 0, output: 'version=0.1.1\npublish=true\n', version: '0.1.1' });
  });

  test('before the first release: the version of package.json', () => {
    git('tag', '-d', 'v0.1.0');
    expect(runVersionStep(push)).toMatchObject({ status: 0, output: 'version=0.1.0\npublish=true\n' });
  });

  test('a manual input wins', () => {
    const r = runVersionStep(manual('0.3.0'));
    expect(r).toMatchObject({ status: 0, output: 'version=0.3.0\npublish=true\n', version: '0.3.0' });
  });

  test('a tag push uses the tag without the v', () => {
    const r = runVersionStep(tag('v0.5.1'));
    expect(r).toMatchObject({ status: 0, output: 'version=0.5.1\npublish=true\n', version: '0.5.1' });
  });

  test('the same merge run again: nothing to publish, and no new number for the same code', () => {
    git('tag', 'v0.1.1');
    const r = runVersionStep(push);
    expect(r).toMatchObject({ status: 0, output: 'publish=false\n', version: '0.1.0' });
    expect(r.stdout).toMatch(/^::notice::.*0\.1\.1/m);
  });

  test('an older merge run again after a newer release: its older code is not published over it', () => {
    commit('the next merge');
    git('tag', 'v0.1.1');
    git('checkout', '-q', 'HEAD~1');
    expect(runVersionStep(push)).toMatchObject({ status: 0, output: 'publish=false\n' });
  });

  test.each([
    ['by hand, without a version', manual(''), '0.1.2'],
    ['by hand, with one', manual('0.3.0'), '0.3.0'],
    ['by hand, from its tag', { ...manual(''), REF_TYPE: 'tag', REF_NAME: 'v0.1.1' }, '0.1.1'],
    ['by its tag', tag('v0.1.1'), '0.1.1'],
    ['by another tag', tag('v0.5.1'), '0.5.1'],
  ])('a commit that is released goes out again when a person asks: %s', (_how, env, version) => {
    git('tag', 'v0.1.1');
    expect(runVersionStep(env)).toMatchObject({ status: 0, output: `version=${version}\npublish=true\n` });
  });

  test('a merge is not held by tags that are no release of this extension, or that came from another branch', () => {
    // The first one is what the extension for Visual Studio puts on the same merge.
    for (const name of ['for-visual-studio-v0.1.0', 'v1', 'v9.9.9-beta']) git('tag', name);
    git('checkout', '-q', '-b', 'hotfix', 'v0.1.0');
    commit('a hotfix');
    git('tag', 'v0.1.1');
    git('checkout', '-q', '-');
    expect(runVersionStep(push)).toMatchObject({ status: 0, output: 'version=0.1.2\npublish=true\n' });
  });

  test.each(['abc', '0.3.0\n0.4.0', '0.3.0; touch pwned', '1.0'])('rejects %j', (input) => {
    const r = runVersionStep(manual(input));
    expect(r.status).toBe(1);
    expect(r.stdout).toContain('::error::');
    expect(r).toMatchObject({ output: '', version: '0.1.0' });
  });
});
