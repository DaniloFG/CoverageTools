import { existsSync, readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { describe, expect, test } from 'vitest';
import { parse } from 'yaml';
import { MANIFEST as MANIFEST_FILE } from '../../../scripts/visualstudio-version.mjs';

const ROOT = path.resolve(__dirname, '../../..');
const WORKFLOWS = path.join(ROOT, '.github/workflows');

interface Step {
  name?: string;
  uses?: string;
  run?: string;
  if?: string;
  env?: Record<string, string>;
  with?: Record<string, unknown>;
}

interface Job {
  'runs-on': string;
  'timeout-minutes'?: number;
  strategy?: { matrix: { os?: string[] } };
  env?: Record<string, string>;
  steps: Step[];
}

const read = (name: string) => readFileSync(path.join(WORKFLOWS, name), 'utf8');

/** On Windows, and also when the step before it failed: a test of the engine that fails says nothing of the extension. */
const ON_WINDOWS = "${{ !cancelled() && runner.os == 'Windows' }}";

describe('the tests in C#, in ci.yml', () => {
  const { jobs } = parse(read('ci.yml')) as { jobs: Record<string, Job> };
  const job = jobs['visual-studio'];
  const commands = job.steps.filter((step) => step.run !== undefined);
  const withText = (text: string) => commands.filter((step) => step.run?.includes(text));

  test('on Linux and on Windows, with the tools of the samples and both versions of .NET', () => {
    expect(job['runs-on']).toBe('${{ matrix.os }}');
    expect(job.strategy?.matrix.os).toEqual([expect.stringMatching(/^ubuntu-/), expect.stringMatching(/^windows-/)]);
    const dotnet = job.steps.find((step) => step.uses?.startsWith('actions/setup-dotnet@'))?.with?.['dotnet-version'];
    expect(String(dotnet).trim().split(/\s+/)).toEqual(['8.0.x', '10.0.x']);
    const [install] = withText('npm ci');
    const [samples] = withText('scripts/setup-samples.mjs');
    const [engine] = withText('dotnet test');
    const order = [install, samples, engine].map((step) => job.steps.indexOf(step));
    expect(order).toEqual([...order].sort((a, b) => a - b));
  });

  test('the engine runs on both systems, what depends on Visual Studio only on Windows', () => {
    const [engine, visualStudio, ...rest] = withText('dotnet test');
    expect(rest).toEqual([]);
    expect(engine).toEqual({ run: 'dotnet test visualstudio/tests/CoverageTools.Core.Tests -c Release' });
    expect(visualStudio).toEqual({
      if: ON_WINDOWS,
      run: 'dotnet test visualstudio/tests/CoverageTools.VisualStudio.Tests -c Release',
    });
  });

  test('the package that they build is checked', () => {
    const [check] = withText('check-vsix.mjs');
    expect(check.if).toBe(ON_WINDOWS);
    expect(commands.indexOf(check)).toBe(commands.length - 1);
    const [, project, name] = /check-vsix\.mjs (\S+)\/bin\/Release\/net472\/(\S+)\.vsix$/.exec(check.run ?? '') ?? [];
    expect(`${project}/source.extension.vsixmanifest`).toBe(MANIFEST_FILE);
    expect(existsSync(path.join(ROOT, project, `${name}.csproj`))).toBe(true);
  });

  test('no test is left out', () => {
    const filters = readdirSync(WORKFLOWS).flatMap((name) => read(name).split('\n').filter((line) => /--filter|VSTestTestCaseFilter/.test(line)));
    expect(filters).toEqual([]);
  });
});

describe('the tests in Visual Studio, in visualstudio.yml', () => {
  const text = read('visualstudio.yml');
  const { on, env, jobs } = parse(text) as {
    on: { push: { paths: string[] }; pull_request: { paths: string[] }; workflow_call: unknown };
    env: Record<'EXTENSION' | 'TESTS' | 'VSIX', string>;
    jobs: Record<string, Job>;
  };
  const { steps } = jobs.package;
  const at = (command: string) => steps.findIndex((step) => step.run?.startsWith(command));

  test('another workflow can call it, with the version that goes into the package', () => {
    expect(on.workflow_call).toEqual({ inputs: { version: { description: expect.any(String) as string, type: 'string', default: '' } } });
    const write = steps[at('node scripts/visualstudio-version.mjs')];
    expect(write).toMatchObject({
      if: "inputs.version != ''",
      env: { VERSION: '${{ inputs.version }}' },
      run: 'node scripts/visualstudio-version.mjs set $env:VERSION', // the shell is PowerShell
    });
  });

  test('before the build come c8, which goes into the package, and the version', () => {
    const order = [at('npm ci --omit=dev'), at('node scripts/visualstudio-version.mjs set'), at('dotnet build')];
    expect(order).toEqual([...order].sort((a, b) => a - b));
    expect(order).not.toContain(-1);
    for (const event of [on.push, on.pull_request]) {
      expect(event.paths).toEqual(expect.arrayContaining(['package-lock.json', 'scripts/visualstudio-c8.mjs']));
    }
  });

  test('which extension is tested, and by which tests, is said only at the top', () => {
    expect(Object.keys(env)).toEqual(['EXTENSION', 'TESTS', 'VSIX']);
    for (const value of Object.values(env)) expect(text.split(value)).toHaveLength(2);
    expect(JSON.stringify(jobs)).not.toMatch(/probe|CoverageTools/i);
    for (const folder of [env.EXTENSION, env.TESTS]) expect([folder, existsSync(path.join(ROOT, folder))]).toEqual([folder, true]);
  });

  // By the words of a line of the harness. If they changed on one side only, the warning would be gone and nobody would know.
  test('a Visual Studio that was opened again and a loading over its budget are warnings on the page of the run', () => {
    const [warn, ...rest] = jobs.integration.steps.filter((step) => step.run?.includes('::warning'));
    expect([warn.if, rest]).toEqual(['always()', []]);
    const words = [...(warn.run ?? '').matchAll(/'([^']+)'/g)].map(([, text]) => text);
    expect(words).toEqual(['IS OPENED AGAIN', 'IS OVER ITS BUDGET']);
    const written = readdirSync(path.join(ROOT, env.TESTS), { recursive: true, encoding: 'utf8' })
      .filter((name) => name.endsWith('.cs') && !/^(bin|obj)\b/.test(name))
      .flatMap((name) => readFileSync(path.join(ROOT, env.TESTS, name), 'utf8').match(/HarnessLog\.Write\([^;]+;/g) ?? []);
    for (const text of words) expect([text, written.filter((call) => call.includes(text)).length]).toEqual([text, 1]);
  });

  // The packager calls the file after the assembly, which has the name of the project if the project does not give another.
  test.each([env.EXTENSION, path.posix.dirname(MANIFEST_FILE)])('the package of %s has the name of its assembly', (folder) => {
    const [project] = readdirSync(path.join(ROOT, folder)).filter((name) => name.endsWith('.csproj'));
    const [, assembly] = /<AssemblyName>(.+)<\/AssemblyName>/.exec(readFileSync(path.join(ROOT, folder, project), 'utf8')) ?? [];
    const name = `${assembly ?? project.replace(/\.csproj$/, '')}.vsix`;
    if (folder === env.EXTENSION) expect(env.VSIX).toBe(name);
    else expect(name).toBe('CoverageTools.VisualStudio.vsix'); // what the page and CONTRIBUTING.md call it
  });
});
