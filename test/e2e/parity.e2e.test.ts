import { execFileSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readdirSync, readFileSync, realpathSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { afterAll, expect, test } from 'vitest';
import { dotnetVstestAdapter } from '../../src/adapters/dotnetVstest';
import { jestAdapter } from '../../src/adapters/jest';
import { nodeGenericAdapter } from '../../src/adapters/nodeGeneric';
import type { Adapter } from '../../src/adapters/types';
import { vitestAdapter } from '../../src/adapters/vitest';
import type { Count, FileSummary } from '../../src/model';
import { runProject } from '../../src/runner/runProject';
import { prepareDotnetEnv } from './dotnetEnv';
import { createRealDeps, nodeFsReader, sampleDir } from './helpers';

/**
 * The extension's totals against the ones each tool gives when its own command is run by hand: they must be equal.
 * The code has what used to make them differ: generated code, async methods, iterators, lambdas and several
 * functions on one line, some with the same name.
 */
prepareDotnetEnv();

const FIXTURE = path.join(__dirname, '..', 'fixtures', 'native', 'project');
const C8 = path.resolve(__dirname, '..', '..', 'node_modules', 'c8', 'bin', 'c8.js');
const temp = realpathSync(mkdtempSync(path.join(os.tmpdir(), 'coverage-tools-parity-')));
afterAll(() => rmSync(temp, { recursive: true, force: true }));

const CALLS = 'pick(1, 2); pick2(3); obj.a(); other[1](); sw(2); sw(5); const c = new C(); await c.w(1); c.v;';
const NAMES = 'pick, pick2, obj, other, sw, C';

/** A project in a temp directory with the fixture's sources, one test, and the dependencies of a sample. */
function nodeProject(name: string, script: string, runner: string, sample?: string, esm = false): string {
  const dir = path.join(temp, name);
  mkdirSync(path.join(dir, 'src'), { recursive: true });
  for (const [file, names] of [['m.js', NAMES], ['unused.js', 'nope']]) {
    const source = readFileSync(path.join(FIXTURE, file), 'utf8');
    writeFileSync(path.join(dir, 'src', file), source + (esm ? `export { ${names} };\n` : `module.exports = { ${names} };\n`));
  }
  const load = esm ? `import { ${NAMES} } from './m'; import './unused';` : `const { ${NAMES} } = require('./m'); require('./unused');`;
  writeFileSync(path.join(dir, 'src', 'm.test.js'), `${runner} ${load}\ntest('t', async () => { ${CALLS} });\n`);
  writeFileSync(path.join(dir, 'package.json'), JSON.stringify({ name, ...(esm ? { type: 'module' } : {}), scripts: { test: script } }));
  if (sample !== undefined) symlinkSync(path.join(sampleDir(sample), 'node_modules'), path.join(dir, 'node_modules'));
  return dir;
}

const native = (command: string, args: string[], cwd: string): string =>
  execFileSync(command, args, { cwd, encoding: 'utf8', env: { ...process.env, CI: 'true', NODE_V8_COVERAGE: undefined }, stdio: ['ignore', 'pipe', 'pipe'] });

async function extension(adapter: Adapter, file: string, settings = {}): Promise<FileSummary> {
  const real = createRealDeps([path.dirname(file)], settings, [adapter]);
  try {
    const project = await adapter.detect(file, nodeFsReader());
    if (project === undefined) throw new Error(`${file} is not detected`);
    const outcome = await runProject(project, { kind: 'full' }, real.deps, new AbortController().signal);
    if (outcome.status !== 'ok') throw new Error(`${outcome.status}: ${outcome.message ?? outcome.hint ?? ''}\n${real.output.join('')}`);
    return real.store.summary();
  } finally {
    await real.dispose();
  }
}

function istanbulSummary(dir: string): FileSummary {
  const { total } = JSON.parse(readFileSync(path.join(dir, 'coverage-summary.json'), 'utf8')) as { total: Record<string, Count> };
  const pick = (k: string): Count => ({ covered: total[k].covered, total: total[k].total });
  return { statements: pick('statements'), branches: pick('branches'), declarations: pick('functions') };
}

test('Jest', async () => {
  const dir = nodeProject('jest', 'jest', '', 'node-jest');
  const out = path.join(temp, 'jest-native');
  native('npx', ['--no-install', 'jest', '--coverage', '--coverageReporters=json-summary', `--coverageDirectory=${out}`], dir);
  expect(await extension(jestAdapter, path.join(dir, 'package.json'))).toEqual(istanbulSummary(out));
});

test('Vitest', async () => {
  const dir = nodeProject('vitest', 'vitest run', "import { test } from 'vitest';", 'node-vitest', true);
  const out = path.join(temp, 'vitest-native');
  native('npx', ['--no-install', 'vitest', 'run', '--coverage', '--coverage.reporter=json-summary', `--coverage.reportsDirectory=${out}`], dir);
  expect(await extension(vitestAdapter, path.join(dir, 'package.json'))).toEqual(istanbulSummary(out));
});

test('Mocha under c8', async () => {
  const dir = nodeProject('mocha', 'mocha --ui tdd "src/*.test.js"', '', 'node-mocha');
  const out = path.join(temp, 'mocha-native');
  native('node', [C8, '--reporter=json-summary', `--reports-dir=${out}`, `--temp-directory=${path.join(temp, 'v8')}`, 'npm', 'test'], dir);
  const got = await extension(nodeGenericAdapter, path.join(dir, 'package.json'));
  expect(got).toEqual(istanbulSummary(out));
  expect(got.declarations.total).toBeGreaterThan(0);
});

// With and without a file name after `--test`, where appended options would not reach Node.
test.each(['node --test', 'node --test src/m.test.js'])('%s', async (script) => {
  const dir = nodeProject(script.replace(/\W/g, '-'), script, "const { test } = require('node:test');");
  const table = native('node', [...script.split(' ').slice(1, 2), '--experimental-test-coverage', '--test-reporter=tap', ...script.split(' ').slice(2)], dir);
  const [, lines, branches, functions] = /all files\s*\|\s*([\d.]+) \|\s*([\d.]+) \|\s*([\d.]+)/.exec(table)!;
  const got = await extension(nodeGenericAdapter, path.join(dir, 'package.json'));
  const percent = (c: Count) => ((c.covered / c.total) * 100).toFixed(2);
  expect([got.statements, got.branches, got.declarations].map(percent)).toEqual([lines, branches, functions]);
});

test.each(['XPlat Code Coverage', 'Code Coverage;Format=cobertura'])('dotnet test --collect "%s"', async (collector) => {
  const csproj = path.join(sampleDir('dotnet-parity'), 'App.Tests', 'App.Tests.csproj');
  const out = path.join(temp, collector.replace(/\W/g, '-'));
  native('dotnet', ['test', csproj, '--collect', collector, '--results-directory', out], path.dirname(csproj));
  const report = readdirSync(out, { recursive: true, encoding: 'utf8' }).find(f => f.endsWith('.cobertura.xml'))!;
  const root = /<coverage [^>]*>/.exec(readFileSync(path.join(out, report), 'utf8'))![0];
  const attribute = (name: string) => Number(new RegExp(` ${name}="(\\d+)"`).exec(root)![1]);
  const got = await extension(dotnetVstestAdapter, csproj, { dotnetCollector: collector });
  expect(got.statements).toEqual({ covered: attribute('lines-covered'), total: attribute('lines-valid') });
  expect(got.branches).toEqual({ covered: attribute('branches-covered'), total: attribute('branches-valid') });
  expect(got.statements.total).toBeGreaterThan(200); // The generated regular expression is in.
});
