import type { Adapter, CommandSpec, Project, RunTarget } from '../../../src/adapters/types';
import { discoverIn, trackedFiles } from './discoverySuite';
import { named, onBoth, type Engine, type Engines } from './engine';
import { MemoryFs, type Files } from './fs';
import { Row } from './json';
import { CUSTOM, DOTNET, NODE, PYTHON, SCRIPT_PROBES, SCRIPTS, type PlanCase, type Probes, type Run } from './planCases';
import { filesJson } from './text';

/** The arguments of the two questions the plans ask before they are made, by the ecosystem that asks. */
type ProbeArgs = Record<string, readonly string[]>;

async function planOf(engine: Engine, { files, folder = '.', settings }: PlanCase, run: Run, probes: Probes, asked: ProbeArgs): Promise<{ adapter: string; plan: object }> {
  const fs = new MemoryFs(engine, files);
  const { projects } = await discoverIn(engine, fs, [{ path: folder, settings }]);
  if (projects.length !== 1) throw new Error(`Not one project but ${projects.length}`);
  const project: Project = projects[0];
  const adapter: Adapter = [...engine.adapters.ADAPTERS, engine.custom.customAdapter].find(a => a.id === project.adapter)!;
  const target: RunTarget = run.target === undefined ? { kind: 'full' } : { kind: 'partial', paths: run.target.map(p => fs.at(p)) };
  const probed: string[] = [];
  const plan = await adapter.plan(project, target, {
    tmpDir: engine.places.tmp, c8Bin: engine.places.c8, fs, commandLineLimit: run.commandLineLimit,
    settings: { ...engine.settings.DEFAULT_SETTINGS, ...settings, ...run.settings },
    probe: async ({ command, args, cwd }: CommandSpec) => {
      asked[project.ecosystem] ??= args;
      if (cwd !== project.dir || args.join('\n') !== asked[project.ecosystem].join('\n')) throw new Error('A probe the golden files do not describe');
      probed.push(command);
      const answer = probes[named(command, engine)];
      if (answer === undefined) throw new Error(`spawn ${command} ENOENT`);
      return answer;
    },
  });
  const { steps, reportSearchDir, unionReports, hint } = named(plan, engine);
  return {
    adapter: project.adapter,
    plan: {
      steps: steps.map(({ command, args, cwd, env, shell, ignoreFailure }) => ({ command, args: new Row(args), cwd, env, shell, ignoreFailure })),
      reportSearchDir, unionReports, hint, ...(probed.length > 0 ? { probed: named(probed, engine) } : {}),
    },
  };
}

async function planJson(engines: Engines, given: PlanCase, shown: object, asked: ProbeArgs): Promise<object> {
  const { name, rules, folder, settings, probes } = given;
  let adapter: string | undefined;
  const runs = [];
  for (const run of given.runs) {
    const make = async (engine: Engine): Promise<object> => {
      const { adapter: found, plan } = await planOf(engine, given, run, run.probes ?? probes ?? {}, asked);
      adapter ??= found;
      if (found !== adapter) throw new Error('Different adapters');
      return plan;
    };
    const { target = 'full', ...rest } = run;
    runs.push({ target, ...rest, ...(rules === 'posix' ? { expected: await engines.posix.run(() => make(engines.posix)) } : await onBoth(engines, make)) });
  }
  return { name, rules, folder, ...shown, settings, probes, adapter, runs };
}

const PYTHON_TOOLS = (pytest: boolean, pytest_cov: boolean, coverage: boolean): Probes => {
  const answer = { code: 0, stdout: `${JSON.stringify({ pytest, pytest_cov, coverage })}\n` };
  return { python3: answer, py: answer };
};
/** What the environments of the samples answer. */
const SAMPLE_PROBES: Readonly<Record<string, Probes>> = {
  'node-test': SCRIPT_PROBES,
  'python-pytest': PYTHON_TOOLS(true, true, true),
  'python-pytest-configured': PYTHON_TOOLS(true, true, true),
  'python-pytest-plain': PYTHON_TOOLS(true, false, true),
  'python-unittest': PYTHON_TOOLS(false, false, true),
};

/** Runs of a sample: whole, by each test file, by each directory with some and by all the files at once. */
async function sampleRuns(engine: Engine, files: Files): Promise<Run[]> {
  const fs = new MemoryFs(engine, files);
  const { projects: [project], testFiles } = await engine.run(() => discoverIn(engine, fs));
  const tests = (testFiles.get(project.key) ?? []).map(f => engine.path.relative(fs.root, f));
  const directories = [...new Set(tests.map(f => engine.path.dirname(f)))].filter(d => fs.at(d) !== project.dir);
  return [{}, ...tests.map(f => ({ target: [f] })), ...directories.map(d => ({ target: [d] })), ...(tests.length > 1 ? [{ target: tests }] : [])];
}

export async function plansSuite(engines: Engines): Promise<object> {
  const asked: ProbeArgs = {};
  const names = [...new Set(Object.keys(trackedFiles('samples')).filter(f => f.includes('/')).map(f => f.slice(0, f.indexOf('/'))))];
  const samples = [];
  for (const name of names) {
    const directory = `samples/${name}`;
    const files = trackedFiles(directory);
    const given = { name, files, runs: await sampleRuns(engines.posix, files), ...(name in SAMPLE_PROBES ? { probes: SAMPLE_PROBES[name] } : {}) };
    samples.push(await planJson(engines, given, { directory, files: Object.keys(files) }, asked));
  }

  const section = async (cases: readonly PlanCase[]): Promise<object[]> => {
    const out = [];
    for (const given of cases) out.push(await planJson(engines, given, { files: filesJson(given.files) }, asked));
    return out;
  };
  const scripts = SCRIPTS.map(({ test, ...others }): PlanCase => ({
    name: [test, ...Object.entries(others).map(([name, line]) => `${name}: ${line}`)].join(' | '),
    files: { 'package.json': JSON.stringify({ scripts: { test, ...others } }) }, probes: SCRIPT_PROBES, runs: [{}],
  }));

  const sections = { node: await section(NODE), scripts: await section(scripts), python: await section(PYTHON), dotnet: await section(DOTNET), custom: await section(CUSTOM) };
  return {
    about: 'How the one project there is in `folder` is run: every step, where its report is searched for and what is said without one. probes: what a command answers; one that is not listed cannot be started, and every one is asked with the arguments of probeArgs.',
    probeArgs: asked, samples, ...sections,
  };
}
