import path from 'node:path';
import { distinctPaths, pathKey } from '../paths';
import { cmdCommandLine, quoteForCmd } from '../runner/exec';
import type { FsReader, PlanContext, Project } from './types';

/** The parts of a package.json the Node adapters read. */
export interface PackageJson {
  name?: string;
  scripts?: Record<string, string>;
  dependencies?: Record<string, string>;
  devDependencies?: Record<string, string>;
  [key: string]: unknown;
}

export type PackageManager = 'yarn' | 'pnpm' | 'npm';

/** Default test file patterns of Jest and Vitest: files under `__tests__`, and `*.test.*` / `*.spec.*`. */
export const NODE_TEST_FILE = /(?:^|[\\/])__tests__[\\/](?:[^\\/]+[\\/])*[^\\/]+\.[mc]?[jt]sx?$|(?:^|[\\/.])(?:spec|test)\.[mc]?[jt]sx?$/;

const LOCKFILES: ReadonlyArray<[string, PackageManager]> = [
  ['yarn.lock', 'yarn'],
  ['pnpm-lock.yaml', 'pnpm'],
  ['package-lock.json', 'npm'],
];

/**
 * The package manager of the nearest lockfile in `dir` or above it, up to `stopAt` (included) or the
 * file system root; npm when there is none.
 */
export async function packageManagerOf(dir: string, fs: FsReader, stopAt?: string): Promise<PackageManager> {
  const stop = stopAt === undefined ? undefined : pathKey(path.resolve(stopAt));
  let current = path.resolve(dir);
  for (;;) {
    for (const [file, pm] of LOCKFILES) {
      if (await fs.exists(path.join(current, file))) return pm;
    }
    const parent = path.dirname(current);
    if (pathKey(current) === stop || parent === current) return 'npm';
    current = parent;
  }
}

/** Reads and parses a package.json; undefined when it is missing or not a JSON object. */
export async function readPackageJson(file: string, fs: FsReader): Promise<PackageJson | undefined> {
  const text = await fs.readText(file);
  if (text === undefined) return undefined;
  try {
    const value: unknown = JSON.parse(text);
    return typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as PackageJson) : undefined;
  } catch {
    return undefined;
  }
}

/** The line of a script of the package; undefined when there is no such script or it is not a text. */
export function scriptLine(pkg: PackageJson, name: string): string | undefined {
  const scripts = pkg.scripts ?? {};
  const line: unknown = Object.hasOwn(scripts, name) ? scripts[name] : undefined;
  return typeof line === 'string' ? line : undefined;
}

/** A word of a script line without its quotes, and where it is written in the line. */
interface Word { text: string; start: number; end: number }
/** A command of a script line, and where it is written in the line. */
interface Command { words: Word[]; start: number; end: number }

/**
 * Splits a script line into its commands at `&&`, `||`, `;`, `|`, `&`, `>` and `<` outside quotes, and
 * these into words. Two operators in a row have an empty command between them.
 */
function splitLine(line: string): Command[] {
  const commands: Command[] = [{ words: [], start: 0, end: line.length }];
  let word: Word | undefined;
  let quote: string | undefined;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    const command = commands[commands.length - 1];
    if (quote === undefined && ';|&<>'.includes(c)) {
      command.end = i;
      commands.push({ words: [], start: i + 1, end: line.length });
      word = undefined;
    } else if (quote === undefined && /\s/.test(c)) {
      word = undefined;
    } else {
      if (word === undefined) command.words.push(word = { text: '', start: i, end: i });
      word.end = i + 1;
      if (quote === undefined && (c === '"' || c === "'")) quote = c;
      else if (c === quote) quote = undefined;
      else word.text += c;
    }
  }
  return commands;
}

const textsOf = (command: Command): string[] => command.words.map(word => word.text);

/** The commands of a script, without the empty ones; none for a script that is not there. */
const commandsOf = (pkg: PackageJson, name: string): Command[] => splitLine(scriptLine(pkg, name) ?? '').filter(c => c.words.length > 0);

/**
 * More characters than the commands of any script have (Linux takes 131,072 in one argument, cmd.exe 8,191 in
 * a line). When `test` leads to another script many times over, what they run together is otherwise as
 * long as the product of the two.
 */
const MAX_COMMANDS_LENGTH = 200_000;

const ENV_ASSIGNMENT = /^[A-Za-z_][A-Za-z0-9_]*=/;
/** Node options that take their value as the next word. */
const NODE_OPTIONS_WITH_VALUE = new Set(['-r', '--require', '--import', '--loader', '--experimental-loader', '-C', '--conditions']);

/** The tool name of a binary path: `node_modules/.bin/jest` → jest, `node_modules/jest/bin/jest.js` → jest. */
export function toolName(word: string): string {
  const parts = word.split(/[\\/]/);
  const nm = parts.lastIndexOf('node_modules');
  if (nm >= 0 && nm + 1 < parts.length && parts[nm + 1] !== '.bin') {
    const pkg = parts[nm + 1].startsWith('@') ? parts[nm + 2] : parts[nm + 1];
    if (pkg !== undefined) return pkg;
  }
  return parts[parts.length - 1].replace(/\.(?:c?m?js|cmd|exe)$/i, '');
}

type Parsed =
  /** `line`: the tool name and its arguments; `bin`: the command word as written. */
  | { kind: 'tool'; line: string; bin: string }
  /**
   * Another script of the package. `forwards`: arguments appended to this line reach the target script
   * (yarn and pnpm always forward them; npm only after `--`). `args`: the arguments the line passes on.
   * `env`: the `VAR=value` assignments in front of the command.
   */
  | { kind: 'script'; name: string; forwards: boolean; args: string[]; env: Record<string, string> };

/** What follows `npm run <name>`: forwarded when there is a `--`, else only npm's own options are allowed. */
function npmRedirection(name: string | undefined, rest: string[], env: Record<string, string>): Parsed | undefined {
  if (name === undefined) return undefined;
  const dashes = rest.indexOf('--');
  if (dashes >= 0) return { kind: 'script', name, forwards: true, args: rest.slice(dashes + 1), env };
  // Words that are not npm options would be passed on positionally and lost when the target is run directly.
  if (rest.some(w => !w.startsWith('-'))) return undefined;
  return { kind: 'script', name, forwards: false, args: [], env };
}

/**
 * What a command runs: either another script of the package (`npm run x`, `yarn x`, `pnpm x`...)
 * or a tool, given as its name and arguments with env-var prefixes and wrappers removed.
 */
function parseCommand(command: Command, pkg: PackageJson): Parsed | undefined {
  const words = textsOf(command);
  const env: Record<string, string> = {};
  let i = 0;
  for (;;) {
    const w = words[i];
    if (w === undefined) return undefined;
    if (ENV_ASSIGNMENT.test(w)) {
      const eq = w.indexOf('=');
      env[w.slice(0, eq)] = w.slice(eq + 1);
      i++;
    } else if (w === 'env' || w === 'cross-env') {
      i++;
    } else if (w === 'npx' || w === 'pnpx') {
      i++;
      while (words[i]?.startsWith('-')) i++;
    } else if ((w === 'yarn' || w === 'pnpm' || w === 'npm') && words[i + 1] === 'exec') {
      i += 2;
      while (words[i]?.startsWith('-')) i++;
      if (words[i] === '--') i++;
    } else if (w === 'npm' && (words[i + 1] === 'run' || words[i + 1] === 'run-script')) {
      let j = i + 2;
      while (words[j]?.startsWith('-') && words[j] !== '--') j++; // npm's own options
      return npmRedirection(words[j], words.slice(j + 1), env);
    } else if ((w === 'yarn' || w === 'pnpm') && words[i + 1] === 'run') {
      const name = words[i + 2];
      return name === undefined ? undefined : { kind: 'script', name, forwards: true, args: words.slice(i + 3), env };
    } else if ((w === 'yarn' || w === 'pnpm') && words[i + 1] !== undefined && !words[i + 1].startsWith('-')) {
      // `yarn x` runs the script x when there is one, and the binary x otherwise.
      if (scriptLine(pkg, words[i + 1]) !== undefined) {
        return { kind: 'script', name: words[i + 1], forwards: true, args: words.slice(i + 2), env };
      }
      i++;
    } else if (toolName(w) === 'node' && words[i + 1] !== undefined) {
      i++;
      while (words[i]?.startsWith('-')) {
        const option = words[i];
        i += NODE_OPTIONS_WITH_VALUE.has(option) ? 2 : 1;
      }
    } else {
      return { kind: 'tool', line: [toolName(w), ...words.slice(i + 1)].join(' '), bin: w };
    }
  }
}

/** What a script runs when that is one command and nothing else, not even a redirection of its output. */
function onlyCommandOf(pkg: PackageJson, name: string): Parsed | undefined {
  const line = scriptLine(pkg, name);
  const commands = line === undefined ? [] : splitLine(line);
  return commands.length === 1 ? parseCommand(commands[0], pkg) : undefined;
}

/** The script to run and the env it needs; see `scriptTailCalls`. */
export interface ScriptCall {
  script: string;
  env: Record<string, string>;
}

/**
 * How to run the `test` script so that arguments appended to it reach `tool` as its whole command.
 * `tool` is matched against the command with env-var prefixes, wrappers (`npx`, `yarn`, `pnpm exec`,
 * `node <flags>`) and the binary's directory removed, e.g. `jest --ci`. One redirection is followed:
 * when it forwards appended arguments (`yarn x`, `pnpm run x`, `npm run x -- --ci`) the `test` script
 * itself is run, keeping its env and arguments; a bare `npm run x` would take appended options for npm,
 * so `x` is run with the `VAR=value` assignments of the `test` line in `env`. Undefined when a line
 * chains several commands, runs something else, or the command matches `watch` (it would never end).
 */
export function scriptTailCalls(pkg: PackageJson, tool: RegExp, watch?: RegExp): ScriptCall | undefined {
  const usable = (toolLine: string): boolean => tool.test(toolLine) && !(watch?.test(toolLine) ?? false);

  const outer = onlyCommandOf(pkg, 'test');
  if (outer === undefined) return undefined;
  if (outer.kind === 'tool') return usable(outer.line) ? { script: 'test', env: {} } : undefined;

  const inner = onlyCommandOf(pkg, outer.name);
  if (inner?.kind !== 'tool') return undefined;
  if (!usable([inner.line, ...outer.args].join(' '))) return undefined;
  return outer.forwards ? { script: 'test', env: {} } : { script: outer.name, env: outer.env };
}

/**
 * Whether any command of the `test` script, or of the script it redirects to (one level), runs one
 * of `tools` (e.g. nyc or c8). A command is matched by its tool name after env-var prefixes and
 * wrappers are removed; a path only counts when it points into node_modules, so `my-nyc-thing` or
 * `node scripts/c8.js` do not.
 */
export function scriptInvokes(pkg: PackageJson, tools: readonly string[]): boolean {
  const parsedOf = (name: string): Array<Parsed | undefined> => commandsOf(pkg, name).map(command => parseCommand(command, pkg));
  const runsTool = (parsed: Parsed | undefined): boolean => {
    if (parsed?.kind !== 'tool') return false;
    const name = toolName(parsed.bin);
    return tools.includes(name) && (parsed.bin === name || parsed.bin.split(/[\\/]/).includes('node_modules'));
  };
  const own = parsedOf('test');
  // Each script once, however many times the line leads to it.
  const others = new Set(own.flatMap(parsed => (parsed?.kind === 'script' ? [parsed.name] : [])));
  return own.some(runsTool) || [...others].some(name => parsedOf(name).some(runsTool));
}

/**
 * The words of every command the `test` script runs (split at `&&`, `||`, `;`, `|`, `&`, `>`, `<`), and of
 * the script it redirects to (one level), with the arguments the redirection forwards appended to each
 * of the target's commands. For flag checks such as watch mode.
 */
export function scriptCommandWords(pkg: PackageJson): string[][] {
  const out: string[][] = [];
  const others = new Map<string, Command[]>();
  let length = 0;
  for (const command of commandsOf(pkg, 'test')) {
    out.push(textsOf(command));
    const parsed = parseCommand(command, pkg);
    if (parsed?.kind !== 'script') continue;
    const commands = others.get(parsed.name) ?? commandsOf(pkg, parsed.name);
    others.set(parsed.name, commands);
    const argsLength = parsed.args.reduce((sum, arg) => sum + arg.length + 1, 0);
    for (const inner of commands) {
      length += inner.end - inner.start + argsLength;
      if (length > MAX_COMMANDS_LENGTH) return out;
      out.push([...textsOf(inner), ...parsed.args]);
    }
  }
  return out;
}

/** The workspace folder discovery recorded on the project (`meta.workspaceFolder`), if any. */
export function workspaceFolderOf(project: Project): string | undefined {
  const folder = project.meta.workspaceFolder;
  return typeof folder === 'string' ? folder : undefined;
}

/**
 * The test files a partial run selects, sorted and without duplicates: each path that is a test file,
 * and the test files under each path that is a directory, skipping `exclude` (globs relative to it).
 * `isTestFile` gets the path relative to `dir` with forward slashes.
 */
export async function selectedTestFiles(
  dir: string, paths: readonly string[], fs: FsReader, exclude: readonly string[], isTestFile: (rel: string) => boolean,
): Promise<string[]> {
  const isSelected = (p: string): boolean => {
    const rel = relativePosix(dir, p);
    return !rel.startsWith('../') && !path.isAbsolute(rel) && !rel.split('/').includes('node_modules') && isTestFile(rel);
  };
  const found: string[][] = [];
  const alone: string[] = [];
  for (const p of paths) {
    const under = await fs.find(p, ['**/*'], exclude);
    if (under.length > 0) found.push(under);
    else alone.push(p);
  }
  // Those of a directory first: a file that is also selected by itself is then spelled as on the disk.
  return distinctPaths([...found.flat(), ...alone].filter(isSelected)).sort();
}

/** Shown when a partial run selects no test file. */
export const NO_TEST_FILES_HINT = 'No test files were found in the selected folder.';

/** Runs a package script with extra arguments: npm puts them after `--`, yarn and pnpm do not. */
export function scriptCommand(pm: PackageManager, script: string, extra: readonly string[]): { command: string; args: string[] } {
  if (pm === 'npm') return { command: 'npm', args: ['run', script, ...(extra.length > 0 ? ['--', ...extra] : [])] };
  return { command: pm, args: ['run', script, ...extra] };
}

/** Runs a binary installed in the project: `yarn <bin>`, `pnpm exec <bin>` or `npx --no-install <bin>`. */
export function localBin(pm: PackageManager, bin: string, extra: readonly string[]): { command: string; args: string[] } {
  if (pm === 'yarn') return { command: 'yarn', args: [bin, ...extra] };
  if (pm === 'pnpm') return { command: 'pnpm', args: ['exec', bin, ...extra] };
  return { command: 'npx', args: ['--no-install', bin, ...extra] };
}

/** `p` relative to `dir`, with forward slashes. */
export function relativePosix(dir: string, p: string): string {
  return path.relative(dir, p).split(path.sep).join('/');
}

/**
 * Longest command line a plan may build. On Windows the Node package managers run through
 * `cmd.exe /c`, whose limit is 8,191 characters; 6,000 leaves room for what the shell adds. Elsewhere
 * the limit (hundreds of kilobytes) is never reached by a selection of test files.
 */
export function commandLineLimit(ctx: Pick<PlanContext, 'commandLineLimit'>): number {
  return ctx.commandLineLimit ?? (process.platform === 'win32' ? 6000 : Number.POSITIVE_INFINITY);
}

/** The length one argument adds to a `cmd.exe` command line, worst case (quoting for a node_modules shim), with its space. */
export function argCost(arg: string): number {
  return quoteForCmd(arg, true).length + 1;
}

/** The length of the command line of `call` as cmd.exe gets it. */
export function lineLength(call: { command: string; args: readonly string[] }): number {
  return cmdCommandLine(call.command, call.args).length;
}

/**
 * Splits `items` in order into groups that each fit in `limit` characters next to `base` characters of
 * fixed command line; an item too long to fit gets a group of its own.
 */
export function splitByCost(items: readonly string[], base: number, limit: number): string[][] {
  const groups: string[][] = [];
  let used = Number.POSITIVE_INFINITY;
  for (const item of items) {
    const cost = argCost(item);
    if (groups.length === 0 || used + cost > limit) {
      groups.push([]);
      used = base;
    }
    groups[groups.length - 1].push(item);
    used += cost;
  }
  return groups;
}

/** Where chunk `n` (1-based) of a split run writes its report; the plain directory when it is not split. */
export function chunkDir(tmpDir: string, n: number, chunks: number): string {
  return chunks === 1 ? tmpDir : path.join(tmpDir, `part-${n}`);
}

/** Quotes one argument for the platform's shell (`sh`, or `cmd.exe` on Windows). */
export function shellQuote(arg: string, windows = process.platform === 'win32'): string {
  if (/^[\w@%+=:,./-]+$/.test(arg) && !(windows && arg.includes('%'))) return arg;
  return windows ? `"${arg.replace(/"/g, '""')}"` : `'${arg.replace(/'/g, `'\\''`)}'`;
}

/** The script line that runs Node's own test runner; see `nodeTestLine`. */
export interface NodeTestLine {
  /** The script whose line it is: `test`, or the one it redirects to. */
  scripts: string[];
  /** The line with `flags` given to `node --test`. */
  line: string;
  env: Record<string, string>;
}

/** The `--test` of `node … --test …`, with at most env assignments in front; undefined when the command runs anything else. */
function testOption({ words }: Command): Word | undefined {
  let i = 0;
  while (words[i] !== undefined && (ENV_ASSIGNMENT.test(words[i].text) || words[i].text === 'env' || words[i].text === 'cross-env')) i++;
  if (words[i] === undefined || toolName(words[i].text) !== 'node') return undefined;
  for (i++; words[i]?.text.startsWith('-'); i++) {
    if (words[i].text === '--test') return words[i];
    if (NODE_OPTIONS_WITH_VALUE.has(words[i].text)) i++;
  }
  return undefined;
}

/**
 * The `test` script's line (or that of the script it redirects to, one level) with Node's coverage flags
 * put right after its `--test`, where Node still reads options whatever follows (appended at the end,
 * after a file name, they would go to the test file). `flags` gets the words of the command, to fit in with the
 * reporters it already has; `extra` is appended to the command. Undefined unless exactly one command
 * of the line runs `node --test`, and when the redirection passes arguments on.
 */
export function nodeTestLine(pkg: PackageJson, flags: (words: readonly string[]) => string, extra: readonly string[]): NodeTestLine | undefined {
  let line = scriptLine(pkg, 'test');
  if (line === undefined) return undefined;
  const names = ['test'];
  let env: Record<string, string> = {};
  const outer = onlyCommandOf(pkg, 'test');
  if (outer?.kind === 'script') {
    if (outer.args.length > 0) return undefined;
    line = scriptLine(pkg, outer.name);
    if (line === undefined) return undefined;
    names.push(outer.name);
    env = outer.env;
  }
  const matches = splitLine(line).flatMap(command => {
    const option = testOption(command);
    return option === undefined ? [] : [{ command, option }];
  });
  if (matches.length !== 1) return undefined;
  const { command, option } = matches[0];
  // Written with quotes, it is not a word the flags can simply follow.
  if (option.end - option.start !== option.text.length) return undefined;
  const tail = [line.slice(option.end, command.end).trimEnd(), ...extra.map(a => shellQuote(a))].filter(s => s !== '').join(' ');
  const rest = line.slice(command.end);
  return {
    scripts: names, env,
    line: `${line.slice(0, option.end)} ${flags(textsOf(command))}${tail === '' || tail.startsWith(' ') ? '' : ' '}${tail}${rest === '' ? '' : ` ${rest}`}`,
  };
}
