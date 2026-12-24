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
      if: "runner.os == 'Windows'",
      run: 'dotnet test visualstudio/tests/CoverageTools.VisualStudio.Tests -c Release',
    });
  });

  test('the package that they build is checked', () => {
    const [check] = withText('check-vsix.mjs');
    expect(check.if).toBe("runner.os == 'Windows'");
    expect(commands.indexOf(check)).toBe(commands.length - 1);
    const [, project, name] = /check-vsix\.mjs (\S+)\/bin\/Release\/net472\/(\S+)\.vsix$/.exec(check.run ?? '') ?? [];
    expect(`${project}/source.extension.vsixmanifest`).toBe(MANIFEST_FILE);
    expect(existsSync(path.join(ROOT, project, `${name}.csproj`))).toBe(true);
  });

  test('what waits for another part is left out in one place, while there is such a thing', () => {
    const [filter, ...more] = readdirSync(WORKFLOWS).flatMap((name) =>
      read(name).split('\n').filter((line) => /Phase|--filter/.test(line) && !/^\s*#/.test(line)).map((line) => `${name}: ${line.trim()}`),
    );
    const waiting = existsSync(path.join(ROOT, 'visualstudio/tests/CoverageTools.Core.Tests/Support/Phase.cs'));
    expect(more).toEqual([]);
    expect(filter, 'the line and Phase.cs go away together').toBe(waiting ? 'ci.yml: VSTestTestCaseFilter: Phase!=Integration' : undefined);
    if (waiting) expect(job.env).toEqual({ VSTestTestCaseFilter: 'Phase!=Integration' });
  });
});
