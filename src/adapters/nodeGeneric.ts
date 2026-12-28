import path from 'node:path';
import { jestAdapter } from './jest';
import {
  localBin, nodeTestLine, packageManagerOf, readPackageJson, scriptCommand, scriptCommandWords, scriptInvokes, scriptLine, shellQuote, toolName, workspaceFolderOf,
  type PackageJson,
} from './nodeShared';
import type { Adapter, CommandSpec, FsReader, PlanContext, Project } from './types';
import { vitestAdapter } from './vitest';

/** The `test` script `npm init` writes, which runs no tests. */
const NPM_INIT_PLACEHOLDER = 'echo "Error: no test specified" && exit 1';
const MOCHARC_FILES = ['js', 'cjs', 'mjs', 'json', 'jsonc', 'yaml', 'yml'].map(ext => `.mocharc.${ext}`);
const OWN_COVERAGE_TOOLS = ['nyc', 'c8'];
const HINT = 'No coverage report was produced. Coverage for this project is collected with c8, which needs Node.js 18 or later.';
const NODE_TEST_HINT = 'Node.js wrote no coverage report. Check that the test script runs with "--experimental-test-coverage".';
const WATCH_HINT = 'The test script runs in watch mode, so it never finishes. Remove the watch flag or set a command for this project in "coverageTools.commands".';
const OWN_TOOL_HINT = 'The test script runs its own coverage tool but wrote no report the extension can read. Add an "lcov" or "json" reporter.';

/** The extensions in @istanbuljs/schema's default-extension, as its default-exclude spells them. */
const EXTENSIONS = 'js,cjs,mjs,ts,tsx,jsx';

/**
 * What c8 leaves out under Yarn. c8 runs with its own defaults and the project's own configuration, so
 * that its numbers are the ones `npx c8` gives. Only Yarn Berry needs more: its in-project files
 * (`.yarn/releases/*.cjs`, `.pnp.cjs`, `.pnp.loader.mjs`) run inside the wrapped `yarn run test` and are no part of the
 * project. c8's `--exclude` replaces its defaults, so @istanbuljs/schema 0.1.6's default-exclude is
 * passed again (a unit test compares this copy with the installed package).
 */
export const C8_YARN_EXCLUDES: readonly string[] = [
  'coverage/**',
  'packages/*/test{,s}/**',
  '**/*.d.ts',
  'test{,s}/**',
  `test{,-*}.{${EXTENSIONS}}`,
  `**/*{.,-}test.{${EXTENSIONS}}`,
  '**/__tests__/**',
  '**/{ava,babel,nyc}.config.{js,cjs,mjs}',
  '**/jest.config.{js,cjs,mjs,ts}',
  '**/{karma,rollup,webpack}.config.js',
  '**/.{eslint,mocha}rc.{js,cjs}',
  '.yarn/**',
  '.pnp.*',
];

/** The configuration files c8 reads in the project directory; it also reads the `c8` key of package.json. */
const C8_CONFIG_FILES = ['.c8rc', '.c8rc.json', '.nycrc', '.nycrc.json'];

async function hasC8Config(dir: string, pkg: PackageJson, fs: FsReader): Promise<boolean> {
  if (pkg.c8 !== undefined) return true;
  for (const name of C8_CONFIG_FILES) if (await fs.exists(path.join(dir, name))) return true;
  return false;
}

/** Prints whether this Node writes its own coverage as LCOV (20.11 and later). */
const LCOV_PROBE = "process.stdout.write(typeof require('node:test/reporters').lcov)";

/**
 * Node's own coverage of `node --test`, so that the numbers are the ones Node prints: its LCOV reporter
 * writes into `file`, next to the reporters the script has. Every reporter needs a destination once
 * there are several, so the one that had none, or Node's usual one, is sent to the standard output.
 */
function nodeCoverageFlags(words: readonly string[], file: string): string {
  const has = (option: string) => words.filter(w => w === option || w.startsWith(`${option}=`)).length;
  const reporters = has('--test-reporter');
  const flags = ['--experimental-test-coverage', '--test-reporter=lcov', shellQuote(`--test-reporter-destination=${file}`)];
  if (reporters === 0) flags.push('--test-reporter=spec');
  if (reporters <= 1 && has('--test-reporter-destination') === 0) flags.push('--test-reporter-destination=stdout');
  return flags.join(' ');
}

/** `PATH` as a package script has it: the `node_modules/.bin` of the project and of every directory above it first. */
function scriptPath(dir: string): string {
  const bins: string[] = [];
  for (let d = dir; ; d = path.dirname(d)) {
    bins.push(path.join(d, 'node_modules', '.bin'));
    if (path.dirname(d) === d) break;
  }
  return [...bins, process.env.PATH ?? ''].join(path.delimiter);
}

/** A watch flag in any command of the test script: `--watch` (Mocha, `node --test`), `--watch-path`, Mocha's `-w`. */
function watches(pkg: PackageJson): boolean {
  return scriptCommandWords(pkg).some(words =>
    words.some(w => w === '--watch' || w === '--watch=true' || w.startsWith('--watch-path'))
    || (words.includes('-w') && words.some(w => ['mocha', '_mocha'].includes(toolName(w)))));
}

/**
 * Tools that watch unless told otherwise, with the flag that makes them run once. Unlike `--watch`
 * above, nothing in the script says so.
 */
const WATCHING_BY_DEFAULT: ReadonlyArray<{ tool: string; subcommand?: string; flag: string; off: readonly string[] }> = [
  { tool: 'karma', flag: '--single-run', off: ['--single-run', '--singleRun', '--no-auto-watch', '--auto-watch=false'] },
  { tool: 'ng', subcommand: 'test', flag: '--watch=false', off: ['--watch=false', '--no-watch'] },
];

/**
 * What a script that watches by default needs: nothing (`'ok'`), the flag that turns watching off (it
 * reaches the script's last command, so the tool must be that one), or `'watch'` when it cannot be added.
 */
function watchingByDefault(pkg: PackageJson): { flag: string } | 'watch' | 'ok' {
  const commands = scriptCommandWords(pkg);
  for (const [i, words] of commands.entries()) {
    for (const entry of WATCHING_BY_DEFAULT) {
      const at = words.findIndex(w => toolName(w) === entry.tool);
      if (at < 0 || (entry.subcommand !== undefined && words[at + 1] !== entry.subcommand)) continue;
      if (words.some(w => entry.off.includes(w))) continue;
      return i === commands.length - 1 ? { flag: entry.flag } : 'watch';
    }
  }
  return 'ok';
}

/** The c8 entry point shipped inside the extension. */
export function c8BinPath(extensionRoot: string): string {
  return path.join(extensionRoot, 'node_modules', 'c8', 'bin', 'c8.js');
}

async function nodeWritesLcov(ctx: PlanContext, cwd: string): Promise<boolean> {
  try {
    const { code, stdout } = await ctx.probe({ command: 'node', args: ['-e', LCOV_PROBE], cwd });
    return code === 0 && /^(?:function|object)$/.test(stdout.trim());
  } catch {
    return false;
  }
}

function hasTestScript(pkg: PackageJson): boolean {
  const test = pkg.scripts?.test;
  return typeof test === 'string' && test.trim() !== '' && test.trim() !== NPM_INIT_PLACEHOLDER;
}

async function hasMocharc(dir: string, fs: FsReader): Promise<boolean> {
  for (const name of MOCHARC_FILES) {
    if (await fs.exists(path.join(dir, name))) return true;
  }
  return false;
}

/**
 * Any other Node project with tests: a real `test` script or a Mocha config. `node --test` runs with
 * Node's own coverage; any other test command runs whole under the c8 bundled with the extension, which collects coverage from V8 whatever the runner.
 */
export const nodeGenericAdapter: Adapter = {
  id: 'node-generic',
  ecosystem: 'node',

  async detect(candidate, fs) {
    const pkgFile = path.basename(candidate) === 'package.json' ? candidate : path.join(candidate, 'package.json');
    const pkg = await readPackageJson(pkgFile, fs);
    if (pkg === undefined) return undefined;
    const dir = path.dirname(pkgFile);
    if (!hasTestScript(pkg) && !(await hasMocharc(dir, fs))) return undefined;
    if ((await jestAdapter.detect(pkgFile, fs)) !== undefined || (await vitestAdapter.detect(pkgFile, fs)) !== undefined) return undefined;
    return {
      key: `project:${pkgFile}`,
      adapter: 'node-generic',
      ecosystem: 'node',
      dir,
      definingFile: pkgFile,
      name: typeof pkg.name === 'string' && pkg.name !== '' ? pkg.name : path.basename(dir) || dir,
      supportsPartial: false,
      meta: {},
    } satisfies Project;
  },

  async isTestFile() {
    return false; // Full runs only: no file is runnable on its own.
  },

  async plan(project, _target, ctx) {
    const pkg = (await readPackageJson(path.join(project.dir, 'package.json'), ctx.fs)) ?? {};
    const pm = await packageManagerOf(project.dir, ctx.fs, workspaceFolderOf(project));
    let extra = ctx.settings.nodeExtraArgs;
    if (hasTestScript(pkg) && watches(pkg)) return { steps: [], reportSearchDir: ctx.tmpDir, hint: WATCH_HINT };
    const implicit = hasTestScript(pkg) ? watchingByDefault(pkg) : 'ok';
    if (implicit === 'watch') return { steps: [], reportSearchDir: ctx.tmpDir, hint: WATCH_HINT };
    if (implicit !== 'ok') extra = [...extra, implicit.flag];
    if (hasTestScript(pkg) && scriptInvokes(pkg, OWN_COVERAGE_TOOLS)) {
      // Wrapping nyc or c8 in c8 again would measure the wrong process; the script's own report is used.
      const { command, args } = scriptCommand(pm, 'test', extra);
      return { steps: [{ command, args, cwd: project.dir }], reportSearchDir: project.dir, hint: OWN_TOOL_HINT };
    }
    const native = nodeTestLine(pkg, words => nodeCoverageFlags(words, path.join(ctx.tmpDir, 'lcov.info')), extra);
    if (native !== undefined && (await nodeWritesLcov(ctx, project.dir))) {
      // The line runs through the shell as the package manager would run it, with its pre and post scripts.
      const hooks = (prefix: string): CommandSpec[] => native.scripts
        .map(name => prefix + name)
        .filter(name => pm !== 'pnpm' && scriptLine(pkg, name) !== undefined)
        .map(name => ({ ...scriptCommand(pm, name, []), cwd: project.dir }));
      return {
        steps: [
          ...hooks('pre'),
          { command: native.line, args: [], cwd: project.dir, shell: true, env: { ...native.env, PATH: scriptPath(project.dir) } },
          ...hooks('post').reverse(),
        ],
        reportSearchDir: ctx.tmpDir,
        hint: NODE_TEST_HINT,
      };
    }
    const excludes = pm === 'yarn' && !(await hasC8Config(project.dir, pkg, ctx.fs)) ? C8_YARN_EXCLUDES : [];
    const test = hasTestScript(pkg) ? scriptCommand(pm, 'test', extra) : localBin(pm, 'mocha', extra);
    const c8Args = [
      ctx.c8Bin,
      '--reporter=json',
      `--reports-dir=${ctx.tmpDir}`,
      // c8's raw V8 output; kept apart from the report, which the run searches for in tmpDir.
      `--temp-directory=${path.join(ctx.tmpDir, 'v8')}`,
      ...excludes.map(glob => `--exclude=${glob}`),
    ];
    return {
      steps: [{ command: 'node', args: [...c8Args, test.command, ...test.args], cwd: project.dir }],
      reportSearchDir: ctx.tmpDir,
      hint: HINT,
    };
  },
};
