import { execFileSync, spawnSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { afterEach, beforeEach, describe, expect, test } from 'vitest';
import { nextExtensionVersion } from '../../../scripts/extension-version.mjs';
import { readManifest } from '../../../scripts/visualstudio-manifest.mjs';
import { MANIFEST, TAG_PREFIX, nextVisualStudioVersion } from '../../../scripts/visualstudio-version.mjs';

const ROOT = path.resolve(__dirname, '../../..');

test('the tags do not start with "v": that would publish the VS Code extension', () => {
  expect(TAG_PREFIX).toBe('for-visual-studio-v');
});

test.each([
  ['0.1.0', [], '0.1.0'], // no tag: the manifest version wins
  ['0.2.0', ['for-visual-studio-v0.1.3'], '0.2.0'], // manifest above the last tag: manual bump
  ['0.1.0', ['for-visual-studio-v0.1.0'], '0.1.1'], // equal: next patch
  ['0.1.0', ['for-visual-studio-v0.1.9', 'for-visual-studio-v0.1.10'], '0.1.11'], // numeric comparison, not text
  ['0.1.0', ['for-visual-studio-v0.1.2', 'for-visual-studio-v1', 'for-visual-studio-nightly'], '0.1.3'], // other formats
  ['0.1.0', ['v0.1.2', 'v5.0.0', 'x-for-visual-studio-v9.0.0'], '0.1.0'], // the VS Code tags are not ours
])('nextVisualStudioVersion(%s, %j) is %s', (manifest, tags, expected) => {
  expect(nextVisualStudioVersion(manifest, tags)).toBe(expected);
});

test('an invalid manifest version throws and says where it is', () => {
  expect(() => nextVisualStudioVersion('1.0')).toThrow(/source\.extension\.vsixmanifest/);
  expect(() => nextVisualStudioVersion(undefined as unknown as string)).toThrow(/x\.y\.z/);
});

test('the version of the VS Code extension ignores the tags of the Visual Studio one', () => {
  expect(nextExtensionVersion('0.1.0', ['for-visual-studio-v0.9.0'])).toBe('0.1.0');
  expect(nextExtensionVersion('0.1.0', ['v0.1.2', 'for-visual-studio-v0.9.0'])).toBe('0.1.3');
});

describe('in a scratch repository', () => {
  let repo: string;

  const git = (...args: string[]) =>
    execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@example.com', '-c', 'commit.gpgsign=false', ...args], {
      cwd: repo,
      encoding: 'utf8',
    });
  const write = (file: string, text: string) => {
    mkdirSync(path.dirname(path.join(repo, file)), { recursive: true });
    writeFileSync(path.join(repo, file), text);
  };
  const commit = (message: string) => {
    write('changed.txt', message);
    git('add', '.');
    git('commit', '-q', '-m', message);
  };
  const manifestText = (version: string) =>
    '<?xml version="1.0" encoding="utf-8"?>\n<PackageManifest Version="2.0.0">\n  <Metadata>\n' +
    `    <Identity Id="DaniloFG.CoverageTools.VisualStudio" Version="${version}" Language="en-US" Publisher="DaniloFG" />\n` +
    '  </Metadata>\n</PackageManifest>\n';

  function run(args: string[], env: Record<string, string> = {}) {
    const output = path.join(repo, 'github-output');
    writeFileSync(output, '');
    const { PATH, HOME, SystemRoot } = process.env as Record<string, string>;
    const result = spawnSync(process.execPath, [path.join(repo, 'scripts/visualstudio-version.mjs'), ...args], {
      encoding: 'utf8',
      env: { PATH, HOME, SystemRoot, GITHUB_OUTPUT: output, ...env },
    });
    return { status: result.status, stdout: result.stdout, stderr: result.stderr, output: readFileSync(output, 'utf8') };
  }

  const push = { EVENT_NAME: 'push', REF_TYPE: 'branch', REF_NAME: 'main', INPUT_VERSION: '' };
  const manual = (version: string) => ({ ...push, EVENT_NAME: 'workflow_dispatch', INPUT_VERSION: version });
  const tag = (name: string) => ({ ...push, REF_TYPE: 'tag', REF_NAME: name });

  beforeEach(() => {
    repo = realpathSync(mkdtempSync(path.join(tmpdir(), 'visual-studio-version-')));
    for (const name of ['extension-version', 'visualstudio-actions', 'visualstudio-manifest', 'visualstudio-version'].map((n) => `${n}.mjs`)) {
      cpSync(path.join(ROOT, 'scripts', name), path.join(repo, 'scripts', name));
    }
    git('init', '-q');
    write('package.json', '{ "name": "x", "version": "0.1.0" }\n');
    write(MANIFEST, manifestText('0.1.0'));
    commit('first');
  });

  afterEach(() => rmSync(repo, { recursive: true, force: true }));

  test('without arguments it prints only the automatic version, from its own tags', () => {
    git('tag', 'v0.7.0');
    expect(run([])).toMatchObject({ status: 0, stdout: '0.1.0\n' });
    git('tag', 'for-visual-studio-v0.1.0');
    expect(run([])).toMatchObject({ status: 0, stdout: '0.1.1\n' });
  });

  test('the VS Code version in the same repository does not see the Visual Studio tags', () => {
    git('tag', 'v0.1.2');
    git('tag', 'for-visual-studio-v3.0.0');
    const script = path.join(repo, 'scripts/extension-version.mjs');
    expect(execFileSync(process.execPath, [script], { encoding: 'utf8' })).toBe('0.1.3\n');
  });

  test('ci, first merge: the version of the manifest', () => {
    expect(run(['ci'], push)).toMatchObject({ status: 0, output: 'version=0.1.0\npublish=true\n' });
  });

  test('ci, a merge after a release: the next patch', () => {
    git('tag', 'for-visual-studio-v0.1.0');
    commit('second');
    expect(run(['ci'], push)).toMatchObject({ status: 0, output: 'version=0.1.1\npublish=true\n' });
  });

  test('ci, the same merge run again: nothing to publish, and no new number for the same code', () => {
    git('tag', 'for-visual-studio-v0.1.0');
    const result = run(['ci'], push);
    expect(result).toMatchObject({ status: 0, output: 'version=0.1.1\npublish=false\n' });
    expect(result.stdout).toMatch(/^::notice::.*0\.1\.0/m);
  });

  test('ci, an older merge run again after a newer release: its older code is not published over it', () => {
    const old = git('rev-parse', 'HEAD').trim();
    commit('second');
    git('tag', 'for-visual-studio-v0.1.0');
    git('checkout', '-q', old);
    expect(run(['ci'], push)).toMatchObject({ status: 0, output: 'version=0.1.1\npublish=false\n' });
  });

  test('ci, a manual run without a version on a released commit: a person asked, so the next patch goes out', () => {
    git('tag', 'for-visual-studio-v0.1.0');
    expect(run(['ci'], manual(''))).toMatchObject({ status: 0, output: 'version=0.1.1\npublish=true\n' });
  });

  test('ci, a typed version wins', () => {
    git('tag', 'for-visual-studio-v0.1.0');
    expect(run(['ci'], manual('0.3.0'))).toMatchObject({ status: 0, output: 'version=0.3.0\npublish=true\n' });
  });

  test('ci, the version of the pushed tag', () => {
    git('tag', 'for-visual-studio-v0.5.1');
    expect(run(['ci'], tag('for-visual-studio-v0.5.1'))).toMatchObject({
      status: 0,
      output: 'version=0.5.1\npublish=true\n',
    });
  });

  test('ci, a manual run started from a VS Code tag does not take its version', () => {
    git('tag', 'v0.7.0');
    expect(run(['ci'], { ...manual(''), REF_TYPE: 'tag', REF_NAME: 'v0.7.0' })).toMatchObject({
      status: 0,
      output: 'version=0.1.0\npublish=true\n',
    });
  });

  test('ci, a version released from another commit: a notice, not an error, and nothing to publish', () => {
    git('tag', 'for-visual-studio-v0.1.0');
    commit('second');
    const result = run(['ci'], manual('0.1.0'));
    expect(result).toMatchObject({ status: 0, output: 'version=0.1.0\npublish=false\n' });
    expect(result.stdout).toMatch(/^::notice::.*for-visual-studio-v0\.1\.0/m);
  });

  test('ci, a version released from this commit can go out again (recovery of a publication that stopped)', () => {
    git('tag', 'for-visual-studio-v0.1.0');
    expect(run(['ci'], manual('0.1.0'))).toMatchObject({ status: 0, output: 'version=0.1.0\npublish=true\n' });
  });

  test('ci, a version below the last released one is an error: it would replace the newer one', () => {
    git('tag', 'for-visual-studio-v0.2.0');
    commit('second');
    git('tag', 'for-visual-studio-v0.1.5');
    for (const env of [manual('0.1.9'), tag('for-visual-studio-v0.1.5')]) {
      const result = run(['ci'], env);
      expect(result).toMatchObject({ status: 1, output: '' });
      expect(result.stdout).toMatch(/^::error::.*0\.2\.0/m);
    }
  });

  test.each(['abc', '0.3.0\n0.4.0', '0.3.0; touch pwned', '1.0', '$(id)', ' 0.3.0', '0.3.0\n'])('ci refuses %j', (input) => {
    const result = run(['ci'], manual(input));
    expect(result).toMatchObject({ status: 1, output: '' });
    expect(result.stdout).toMatch(/^::error::Invalid version/m);
    // The text typed is never repeated: a line break in it could start a workflow command.
    expect(result.stdout.trim().split('\n')).toHaveLength(1);
  });

  test('ci refuses a tag that is only the prefix or has something after the version', () => {
    for (const name of ['for-visual-studio-v', 'for-visual-studio-v1', 'for-visual-studio-v0.5.1-beta']) {
      expect(run(['ci'], tag(name))).toMatchObject({ status: 1, output: '' });
    }
  });

  test('set writes the version in the manifest and in the other places that state it, and only there', () => {
    const project = path.dirname(MANIFEST);
    write(
      `${project}/CoverageTools.VisualStudio.csproj`,
      '<Project>\n  <PropertyGroup>\n    <Version>0.1.0</Version>\n    <AssemblyVersion>0.1.0.0</AssemblyVersion>\n' +
        '    <XunitVersion>0.1.0</XunitVersion>\n  </PropertyGroup>\n  <PackageReference Include="X" Version="0.1.0" />\n</Project>\n',
    );
    write(
      `${project}/Shell/CoverageToolsPackage.cs`,
      '[InstalledProductRegistration("Coverage Tools", "Test coverage.", "0.1.0")]\r\n// since 0.1.0\r\n' +
        'class P { const string Version = "0.1.0"; string other = "0.1.0"; }\r\nclass Q { string schema = "0.1.0"; }\r\n',
    );
    write('visualstudio/Directory.Build.props', '<Project>\n  <PropertyGroup><FileVersion>0.1.0</FileVersion></PropertyGroup>\n</Project>\n');
    write(`${project}/obj/Generated.cs`, '"0.1.0"');
    write(`${project}/bin/Release/Generated.cs`, '"0.1.0"');
    write('visualstudio/CHANGELOG.md', '## [0.1.0]\n');

    const result = run(['set', '0.4.2']);
    expect(result).toMatchObject({ status: 0, stderr: '' });
    const read = (file: string) => readFileSync(path.join(repo, file), 'utf8');
    expect(read(MANIFEST)).toBe(manifestText('0.4.2'));
    expect(read(`${project}/CoverageTools.VisualStudio.csproj`)).toBe(
      '<Project>\n  <PropertyGroup>\n    <Version>0.4.2</Version>\n    <AssemblyVersion>0.4.2.0</AssemblyVersion>\n' +
        '    <XunitVersion>0.1.0</XunitVersion>\n  </PropertyGroup>\n  <PackageReference Include="X" Version="0.1.0" />\n</Project>\n',
    );
    expect(read(`${project}/Shell/CoverageToolsPackage.cs`)).toBe(
      '[InstalledProductRegistration("Coverage Tools", "Test coverage.", "0.4.2")]\r\n// since 0.1.0\r\n' +
        'class P { const string Version = "0.4.2"; string other = "0.4.2"; }\r\nclass Q { string schema = "0.1.0"; }\r\n',
    );
    expect(read('visualstudio/Directory.Build.props')).toContain('<FileVersion>0.4.2</FileVersion>');
    expect(read(`${project}/obj/Generated.cs`)).toBe('"0.1.0"');
    expect(read(`${project}/bin/Release/Generated.cs`)).toBe('"0.1.0"');
    expect(read('visualstudio/CHANGELOG.md')).toBe('## [0.1.0]\n');
    expect(read('package.json')).toContain('"version": "0.1.0"');
    // The log says which files changed.
    expect(result.stdout.trim().split('\n')).toHaveLength(4);
    expect(result.stdout).toContain(MANIFEST);
  });

  test('set refuses what is not x.y.z and changes nothing', () => {
    for (const args of [['set'], ['set', '1.0'], ['set', '0.4.2', 'extra']]) {
      const result = run(args);
      expect(result.status).toBe(1);
      expect(result.stderr).not.toBe('');
    }
    expect(readFileSync(path.join(repo, MANIFEST), 'utf8')).toBe(manifestText('0.1.0'));
  });

  test('without the manifest the message names the file that is missing', () => {
    rmSync(path.join(repo, MANIFEST));
    for (const args of [[], ['ci'], ['set', '0.2.0']]) {
      const result = run(args, args[0] === 'ci' ? push : {});
      expect(result.status).toBe(1);
      expect(result.stdout + result.stderr).toContain('source.extension.vsixmanifest');
    }
  });

  test('an unknown command prints the usage', () => {
    const result = run(['bump']);
    expect(result.status).toBe(1);
    expect(result.stderr).toMatch(/usage/i);
  });

  // The sources come from this repository: the day the version is stated in a place that "set" does not know, this fails.
  test.skipIf(!existsSync(path.join(ROOT, MANIFEST)))('set leaves no other version in the real sources of the extension', () => {
    const generated = /(^|[\\/])(bin|obj|node_modules|\.vs)([\\/]|$)/;
    for (const name of ['Directory.Build.props', 'Directory.Build.targets', 'src']) {
      const source = path.join(ROOT, 'visualstudio', name);
      if (existsSync(source)) cpSync(source, path.join(repo, 'visualstudio', name), { recursive: true, filter: (file) => !generated.test(path.relative(ROOT, file)) });
    }
    const before = readManifest(readFileSync(path.join(repo, MANIFEST), 'utf8')).version ?? '';
    expect(run(['set', '97.98.99'])).toMatchObject({ status: 0, stderr: '' });
    expect(readManifest(readFileSync(path.join(repo, MANIFEST), 'utf8')).version).toBe('97.98.99');

    const stated = new RegExp(`["'>]${before.replaceAll('.', '\\.')}(\\.0)?["'<]`);
    const left = readdirSync(path.join(repo, 'visualstudio'), { recursive: true, encoding: 'utf8' })
      .filter((file) => /\.(cs|csproj|props|targets|vsct|vsixmanifest|resx)$/.test(file))
      .filter((file) => stated.test(readFileSync(path.join(repo, 'visualstudio', file), 'utf8')));
    expect(left).toEqual([]);
  });
});
