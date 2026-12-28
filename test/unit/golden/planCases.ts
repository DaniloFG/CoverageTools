import type { Settings } from '../../../src/settings';
import type { Files } from './fs';

/** What each command answers when it is probed; one that is not here cannot be started. */
export type Probes = Readonly<Record<string, { code: number | null; stdout: string }>>;

export interface Run {
  /** The whole project when omitted. */
  target?: readonly string[];
  settings?: Partial<Settings>;
  commandLineLimit?: number;
  probes?: Probes;
}

export interface PlanCase {
  name: string;
  /** Only on Linux, for files that cannot be on Windows. */
  rules?: 'posix';
  /** With exactly one project in `folder`. */
  files: Files;
  /** The workspace folder; the root when omitted. */
  folder?: string;
  settings?: Partial<Settings>;
  probes?: Probes;
  runs: readonly Run[];
}

const FULL: readonly Run[] = [{}];
const pkg = (scripts: Record<string, string>, more: object = {}): string => JSON.stringify({ scripts, ...more });
const empty = (...paths: string[]): Files => Object.fromEntries(paths.map(p => [p, '']));

// Node

const NODE_OBJECT: Probes = { node: { code: 0, stdout: 'object' } };
const MODULES = Array.from({ length: 6 }, (_, i) => `src/module-number-${i}.test.ts`);
/** Longer together than what `cmd.exe` takes at once. */
const MANY = Array.from({ length: 100 }, (_, i) => `src/components/customer-registration/module-number-${String(i).padStart(3, '0')}.test.ts`);
const SPECIAL = ['app/[slug]/page.test.tsx', 'src/100%.test.ts', 'src/a b (1).test.ts', 'src/a&b.test.ts', 'src/caf\u00e9.test.ts', 'src/plain.test.ts'];

const JEST_FILES: Files = {
  'package.json': pkg({ test: 'jest --ci src' }), 'yarn.lock': '',
  ...empty('src/a.test.js', 'src/a.js', 'src/deep/b.test.js', 'src/deep/x/__tests__/c.js', 'src/deep/util.js', 'src/deep/node_modules/lib/d.test.js', 'app/[slug]/page.test.tsx', 'docs/readme.md'),
};
const VITEST_FILES: Files = {
  'package.json': pkg({ test: 'vitest' }),
  ...empty('src/calc.test.ts', 'extra/src/calc.test.ts', 'src/calc.test.tsx', 'lib/SRC/Calc.test.ts', 'src/other.test.ts', 'app/[slug]/src/calc.test.ts', 'app/(group)/@x!{a,b}+c/src/calc.test.ts', 'node_modules/x/src/calc.test.ts',
    'src/deep/b.test.ts', 'src/deep/c.ts', 'src/__tests__/x.ts', 'docs/a.md'),
};

export const NODE: readonly PlanCase[] = [
  {
    name: 'Jest: selections', files: JEST_FILES,
    runs: [
      {}, { settings: { nodeExtraArgs: ['--runInBand', '-t', 'a b'] } },
      { target: ['src/a.test.js'] }, { target: ['src/a.test.js', 'app/[slug]/page.test.tsx'], settings: { nodeExtraArgs: ['--silent'] } },
      { target: ['src/deep'] }, { target: ['src/deep', 'src/deep/b.test.js', 'src/a.test.js'] }, { target: ['src'], settings: { exclude: ['**/x/**', 'a.*'] } },
      { target: ['docs'] }, { target: ['src/deep/util.js'] }, { target: ['src/deleted.test.js'] },
    ],
  },
  { name: 'Jest: no usable script', files: { 'package.json': pkg({ test: 'jest && eslint .' }, { jest: {} }), 'pnpm-lock.yaml': '', 'a.test.js': '' }, runs: [{}, { settings: { nodeExtraArgs: ['--runInBand'] } }, { target: ['a.test.js'] }] },
  { name: 'Jest: no script', files: { 'package.json': pkg({}, { jest: {} }), 'a.test.js': '' }, runs: [{}, { target: ['a.test.js'] }] },
  { name: 'Jest: no script, Yarn', files: { 'package.json': pkg({}, { jest: {} }), 'yarn.lock': '' }, runs: FULL },
  { name: 'Jest: a script that passes arguments on, Yarn', files: { 'package.json': pkg({ test: 'TZ=UTC NODE_ENV=test yarn unit', unit: 'jest' }), 'yarn.lock': '' }, runs: FULL },
  { name: 'Jest: npm run in the script of a pnpm project', files: { 'package.json': pkg({ test: 'TZ=UTC npm run unit', unit: 'jest' }), 'pnpm-lock.yaml': '' }, runs: FULL },
  {
    name: 'Jest: a selection too long for one command line', files: { 'package.json': pkg({ test: 'jest' }), ...empty(...MODULES) },
    runs: [
      { target: ['src'], commandLineLimit: 250 }, { target: ['src'], commandLineLimit: 200 }, { target: ['src'], commandLineLimit: 10 }, { target: ['src'], commandLineLimit: 100_000 }, { commandLineLimit: 10 },
      { target: [MODULES[4], MODULES[1], MODULES[4]], commandLineLimit: 250 }, { target: ['src'], commandLineLimit: 250, settings: { nodeExtraArgs: ['--testTimeout=60000', '--silent'] } },
    ],
  },
  { name: 'Jest: a long selection, with names that need quotes', files: { 'package.json': pkg({}, { jest: {} }), ...empty(...SPECIAL) }, runs: [200, 220, 240, 260].map(commandLineLimit => ({ target: ['.'], commandLineLimit })) },
  { name: 'Jest: a selection that is too long on Windows only', files: { 'package.json': pkg({ test: 'jest' }), ...empty(...MANY) }, runs: [{ target: ['src'] }] },
  {
    name: 'Vitest: selections', files: VITEST_FILES,
    runs: [
      {}, { settings: { nodeExtraArgs: ['--silent'] } }, { target: ['src/calc.test.ts'] }, { target: ['src/calc.test.ts', 'src/deep'], settings: { nodeExtraArgs: ['--silent'] } }, { target: ['src/calc.test.ts', 'src/calc.test.tsx'] },
      { target: ['extra/src/calc.test.ts'] }, { target: ['src'] }, { target: ['app'] }, { target: ['src/__tests__'] }, { target: ['src/__tests__/x.ts'] }, { target: ['docs'] }, { target: ['src/deleted.test.ts'] },
    ],
  },
  {
    name: 'Vitest: names that differ in letter case only', rules: 'posix', files: { 'package.json': pkg({ test: 'vitest' }), ...empty('src/calc.test.ts', 'SRC/Calc.test.ts', 'src/Calc.test.ts') },
    runs: [{ target: ['src/calc.test.ts'] }, { target: ['src'] }, { target: ['SRC/Calc.test.ts', 'src/calc.test.ts'] }],
  },
  {
    name: 'Jest: a file in two spellings', files: { 'package.json': pkg({ test: 'jest' }), ...empty('src/a.test.js', 'src/b.test.js') },
    runs: [{ target: ['src/a.test.js', 'SRC/A.test.js'] }, { target: ['SRC/A.test.js', 'src/a.test.js'] }, { target: ['SRC/A.test.js', 'src'] }],
  },
  {
    name: 'Vitest: a file in another spelling than on the disk', files: { 'package.json': pkg({ test: 'vitest' }), ...empty('src/a.test.ts', 'src/a.test.tsx', 'lib/src/a.test.ts') },
    runs: [{ target: ['SRC/A.test.ts'] }, { target: ['SRC/A.test.ts', 'src/a.test.tsx'] }, { target: ['lib/src/a.test.ts', 'SRC/A.test.ts'], commandLineLimit: 10 }],
  },
  { name: 'Vitest: no usable script', files: { 'package.json': pkg({ test: 'vitest && eslint .' }), 'vitest.config.ts': '', 'a.test.ts': '' }, runs: [{}, { target: ['a.test.ts'], settings: { nodeExtraArgs: ['--silent'] } }] },
  { name: 'Vitest: no script, Yarn', files: { 'package.json': '{}', 'vitest.config.ts': '', 'yarn.lock': '' }, runs: FULL },
  { name: 'Vitest: no script, pnpm', files: { 'package.json': '{}', 'vite.config.ts': 'export default { test: {} };', 'pnpm-lock.yaml': '' }, runs: FULL },
  {
    name: 'Vitest: a selection too long for one command line',
    files: { 'package.json': pkg({ test: 'vitest' }), ...empty('src/a.test.ts', 'src/a.test.tsx', 'src/b.test.ts', 'src/c.test.ts', 'lib/src/a.test.ts', 'src/other.test.ts', 'lib/src/c.test.ts') },
    runs: [
      ...[180, 200, 210, 220, 230, 240, 260, 300, 100_000].map(commandLineLimit => ({ target: ['src/a.test.ts', 'src/b.test.ts', 'src/c.test.ts'], commandLineLimit })),
      { target: ['.'], commandLineLimit: 230 }, { target: ['lib', 'src/a.test.tsx'], commandLineLimit: 210 }, { target: ['src/a.test.ts', 'lib/src/a.test.ts'], commandLineLimit: 10 },
    ],
  },
  { name: 'Vitest: a long selection, with names that need quotes', files: { 'package.json': '{}', 'vitest.config.ts': '', ...empty(...SPECIAL) }, runs: [240, 280].map(commandLineLimit => ({ target: ['.'], commandLineLimit })) },
  { name: 'the nearest lockfile above the project', files: { 'yarn.lock': '', 'apps/pnpm-lock.yaml': '', 'apps/p/package.json': pkg({}, { jest: {} }) }, runs: FULL },
  { name: 'a lockfile in the workspace folder above the project', files: { 'yarn.lock': '', 'apps/p/package.json': pkg({}, { jest: {} }) }, runs: FULL },
  { name: 'a lockfile above the workspace folder does not count', files: { 'yarn.lock': '', 'apps/p/package.json': pkg({}, { jest: {} }) }, folder: 'apps', runs: FULL },
  { name: 'several lockfiles in one directory', files: { 'package-lock.json': '', 'pnpm-lock.yaml': '', 'package.json': pkg({}, { jest: {} }) }, runs: FULL },
  { name: 'every lockfile in one directory', files: { 'package-lock.json': '', 'pnpm-lock.yaml': '', 'yarn.lock': '', 'package.json': pkg({}, { jest: {} }) }, runs: FULL },
  { name: 'Mocha: a configuration without a script', files: { 'package.json': '{}', '.mocharc.yml': '' }, runs: [{}, { settings: { nodeExtraArgs: ['--bail'] } }] },
  { name: 'Mocha: a configuration and the script npm init writes, pnpm', files: { 'package.json': pkg({ test: 'echo "Error: no test specified" && exit 1' }), '.mocharc.json': '', 'pnpm-lock.yaml': '' }, runs: FULL },
  { name: 'c8 around npm', files: { 'package.json': pkg({ test: 'mocha' }), 'a.test.js': '' }, runs: [{}, { settings: { nodeExtraArgs: ['--bail', 'a b'] } }, { target: ['a.test.js'] }] },
  { name: 'c8 around pnpm', files: { 'package.json': pkg({ test: 'mocha' }), 'pnpm-lock.yaml': '' }, runs: [{}, { settings: { nodeExtraArgs: ['--bail'] } }] },
  { name: 'c8 around Yarn leaves the files of Yarn out', files: { 'package.json': pkg({ test: 'eslint . && mocha' }), 'yarn.lock': '' }, runs: [{}, { settings: { nodeExtraArgs: ['--bail'] } }] },
  ...['.c8rc', '.c8rc.json', '.nycrc', '.nycrc.json', '.nycrc.yml'].map(file => ({ name: `c8 around Yarn in a project with ${file}`, files: { 'package.json': pkg({ test: 'mocha' }), 'yarn.lock': '', [file]: '{}' }, runs: FULL })),
  { name: 'c8 around Yarn in a project with a c8 key', files: { 'package.json': pkg({ test: 'mocha' }, { c8: { exclude: ['x'] } }), 'yarn.lock': '' }, runs: FULL },
  { name: 'c8 around Yarn in a project with a nyc key', files: { 'package.json': pkg({ test: 'mocha' }, { nyc: {} }), 'yarn.lock': '' }, runs: FULL },
  { name: 'the project\'s own coverage tool', files: { 'package.json': pkg({ test: 'nyc mocha' }) }, runs: [{}, { settings: { nodeExtraArgs: ['--bail'] } }] },
  { name: 'the project\'s own coverage tool, Yarn', files: { 'package.json': pkg({ test: 'nyc mocha' }), 'yarn.lock': '' }, runs: [{ settings: { nodeExtraArgs: ['--bail'] } }] },
  {
    name: 'node --test: what the installed Node answers', files: { 'package.json': pkg({ test: 'node --test' }) },
    runs: [
      { probes: { node: { code: 0, stdout: 'object' } } }, { probes: { node: { code: 0, stdout: ' function\r\n' } } }, { probes: { node: { code: 0, stdout: 'undefined' } } }, { probes: { node: { code: 0, stdout: '' } } },
      { probes: { node: { code: 1, stdout: 'object' } } }, { probes: { node: { code: null, stdout: 'object' } } }, { probes: { node: { code: 0, stdout: 'object undefined' } } }, { probes: {} },
    ],
  },
  {
    name: 'node --test: scripts before and after, and more arguments',
    files: { 'package.json': pkg({ pretest: 'tsc', test: 'A=1 npm run unit', posttest: 'echo t', preunit: 'echo u', unit: 'node --test', postunit: 'echo' }) }, probes: NODE_OBJECT,
    runs: [{}, { settings: { nodeExtraArgs: ['a b.js', 'plain.js', "it's", '100%', 'a"b', 'x&y', ''] } }],
  },
  { name: 'node --test: scripts before and after that are no texts', files: { 'package.json': '{"scripts":{"pretest":["tsc"],"test":"node --test","posttest":1}}' }, probes: NODE_OBJECT, runs: FULL },
  { name: 'node --test: scripts before and after, Yarn', files: { 'package.json': pkg({ pretest: 'tsc', test: 'node --test', posttest: 'echo' }), 'yarn.lock': '' }, probes: NODE_OBJECT, runs: FULL },
  { name: 'node --test: pnpm runs no scripts before and after', files: { 'package.json': pkg({ pretest: 'tsc', test: 'node --test', posttest: 'echo' }), 'pnpm-lock.yaml': '' }, probes: NODE_OBJECT, runs: FULL },
  { name: 'node --test: the search path of a project in deeper directories', files: { 'packages/a b/package.json': pkg({ test: 'node --test' }) }, probes: NODE_OBJECT, runs: FULL },
];

/** Scripts of a package.json; how `test` is run shows how the lines were understood. */
export const SCRIPTS: ReadonlyArray<Readonly<Record<string, string>>> = [
  ...([
    ['jest'], ['jest --ci'], ['react-scripts test'], ['react-scripts start'], ['jest-runner-foo'], ['cross-env CI=1 jest --ci'], ['FOO=1 BAR="a b" jest'], ['env FOO=1 jest'], ['FOO=1'], ['node'],
    ['jest && eslint .'], ['eslint . ; jest'], ['jest | tee out.txt'], ['jest || true'], ['jest & eslint .'], ['jest > out.txt'], ['jest 2>&1'], ['jest < input.txt'], ['jest --testNamePattern "a && b"'], ['jest -t \'a > "b"\''], ['"jest" --ci'],
    ['npx jest'], ['npx --no-install jest --ci'], ['pnpx jest'], ['yarn jest'], ['yarn exec jest'], ['pnpm exec jest'], ['npm exec -- jest'], ['npm test'], ['yarn'], ['yarn --cwd x jest'],
    ['node_modules/.bin/jest'], ['./node_modules/.bin/jest --watchAll=false'], ['node_modules\\.bin\\jest.cmd --ci'], ['node --experimental-vm-modules node_modules/jest/bin/jest.js'],
    ['node -r ts-node/register --experimental-vm-modules ./node_modules/jest/bin/jest.js --ci'], ['node jest.js'], ['node node_modules/@jest/cli/bin/run.js'],
    ['yarn unit', 'jest'], ['TZ=UTC NODE_ENV=test yarn unit', 'jest'], ['yarn run unit --ci', 'FOO=1 jest'], ['pnpm unit', 'jest'], ['pnpm run unit', 'jest'], ['npm run unit -- --ci', 'jest'], ['npm run unit', 'jest'], ['npm run-script unit', 'npx jest'],
    ['npm run --silent unit', 'jest'], ['npm run unit --silent', 'jest'], ['npm run unit src', 'jest'], ['npm run unit', 'jest && eslint .'], ['npm run unit', 'npm run other', 'jest'], ['npm run unit'], ['yarn test'], ['npm run'], ['yarn run'],
    ['TZ=UTC NODE_ENV=test npm run unit', 'jest'], ['cross-env TZ=UTC BAR="a b" npm run unit', 'jest'], ['env A=x=y npm run unit', 'jest'], ['CI=false npm run unit', 'jest'],
    ['jest --watchAll'], ['jest --watch'], ['jest --watch=true'], ['jest --watch=false'], ['jest -w 2'], ['yarn unit --watch', 'jest'], ['npm run unit', 'jest --watchAll'],
    ['vitest'], ['vitest run'], ['cross-env TZ=UTC vitest run'], ['npm run unit', 'vitest --run'], ['yarn run unit', 'vitest run'], ['vitest watch'], ['vitest dev'], ['vitest --watch'], ['vitest -w'], ['yarn unit --watch', 'vitest'], ['vitest run watch'],
    ['vitest bench'], ['vitest bench --run'], ['vitest benchmark'], ['vitest-something'],
    ['mocha'], ['nyc mocha'], ['nyc --reporter=lcov mocha'], ['c8 node --test'], ['cross-env NODE_ENV=test nyc mocha'], ['npx --no-install c8 mocha'], ['yarn nyc mocha'], ['node_modules/.bin/nyc mocha'], ['node ./node_modules/c8/bin/c8.js mocha'],
    ['mocha && nyc report'], ['tsc ; c8 mocha | tee out'], ['npm run unit', 'nyc mocha'], ['yarn unit --bail', 'eslint . && c8 mocha'], ['nyc "mocha && echo done"'], ['npm run unit', 'npm run other', 'nyc mocha'],
    ['my-nyc-thing mocha'], ['mocha test/nyc'], ['mocha --reporter nyc-like'], ['node scripts/c8.js'], ['./bin/nyc mocha'], ['echo "nyc && c8"'],
    ['mocha --watch'], ['mocha -w'], ['_mocha -w'], ['mocha --watch=true'], ['mocha --watch=false'], ['node --test --watch'], ['node --watch-path=src --test'], ['npm run unit -- --watch', 'mocha'], ['yarn unit -w', 'mocha'], ['tsc && mocha --watch=true'],
    ['npm run unit', 'mocha && node x.js --watch'], ['npm run unit', 'npm run other', 'mocha --watch'], ['node scripts/gen.js -w && mocha'], ['echo "--watch"'], ['nyc mocha --watch'],
    ['karma start'], ['karma start karma.conf.js'], ['ng test'], ['npx ng test --code-coverage'], ['npm run unit', 'ng test'], ['karma start --single-run'], ['karma start --singleRun'], ['karma start --no-auto-watch'], ['karma start --auto-watch=false'], ['ng test --watch=false'],
    ['ng test --no-watch'], ['ng build'], ['ng'], ['tsc && karma start'], ['karma start && node report.js'], ['ng test && ng build'],
    ['node --test'], ['node --test '], ['node --test test/a.js'], ['node --test   "a b" c'], ['cross-env A=1 node --import tsx --test "test/**/*.ts"'], ['NODE_ENV=test node -r ts-node/register --test'], ['tsc && node --test dist && echo ok'], ['node --test > out.txt'], ['node --test | tee out.txt'],
    ['node --test --test-reporter=dot'], ['node --test --test-reporter dot --test-reporter-destination out.txt'], ['node --test --test-reporter=dot --test-reporter=tap --test-reporter-destination=a --test-reporter-destination=b'], ['node --test --test-reporter=dot --test-reporter=tap'],
    ['npm run unit', 'node --test'], ['A=1 npm run unit', 'tsc && node --test'], ['yarn unit', 'node --test'], ['npm run unit -- --test-only', 'node --test'], ['npm run unit', 'npm run other', 'node --test'],
    ['node --import "./a --test b.mjs" --test c'], ['A="x --test y" node --test'], ['node -r --test --test c'], ['node "--test" --test'], ["node --te'st' c"],
    ['node --test a && node --test b'], ['node run.js --test'], ['tsx --test'], ['node --test-only'], ['node "--test"'], ['npx node --test'],
  ] as string[][]).map(([test, unit, other]) => ({ test, ...(unit !== undefined ? { unit } : {}), ...(other !== undefined ? { other } : {}) })),
];
export const SCRIPT_PROBES = NODE_OBJECT;

// Python

const tools = (pytest: boolean, pytest_cov: boolean, coverage: boolean): string => `${JSON.stringify({ pytest, pytest_cov, coverage })}\n`;
const ALL = tools(true, true, true);
/** An interpreter found on both platforms. */
const VENV = empty('.venv/bin/python', '.venv/Scripts/python.exe');
const inVenv = (stdout: string, code: number | null = 0): Probes => ({ '${root}/.venv/bin/python': { code, stdout }, '${root}\\.venv\\Scripts\\python.exe': { code, stdout } });
const onPath = (stdout: string, ...commands: string[]): Probes => Object.fromEntries(commands.map(c => [c, { code: 0, stdout }]));
const PY_FILES: Files = { ...VENV, 'pyproject.toml': '', ...empty('tests/test_a.py', 'tests/test_b.py', 'tests/unit/test_c.py', 'other/test_d.py', 'a b/test_e.py', 'test_top.py') };
const selections = (settings?: Partial<Settings>): Run[] => [
  {}, { target: ['tests/test_a.py'] }, { target: ['tests/test_a.py', 'other/test_d.py'] }, { target: ['tests'] }, { target: ['tests', 'other/test_d.py', 'a b'] }, { target: ['.'] },
].map(run => ({ ...run, ...(settings !== undefined ? { settings } : {}) }));
/** A project whose pytest reads these files, asked for a full run with pytest-cov: `--cov` is there or not. */
const config = (name: string, files: Files, more: Partial<PlanCase> = {}): PlanCase =>
  ({ name: `pytest configuration: ${name}`, files: { 'test_a.py': '', ...files }, probes: onPath(ALL, 'python3', 'py'), runs: FULL, ...more });

export const PYTHON: readonly PlanCase[] = [
  { name: 'pytest with pytest-cov', files: PY_FILES, probes: inVenv(ALL), runs: [...selections(), ...selections({ pythonExtraArgs: ['-x', '-p', 'no:cacheprovider'] })] },
  { name: 'pytest with coverage.py', files: PY_FILES, probes: inVenv(tools(true, false, true)), runs: [...selections(), ...selections({ pythonExtraArgs: ['-x'] })] },
  {
    name: 'unittest with coverage.py', files: PY_FILES, probes: inVenv(tools(false, false, true)),
    runs: [
      ...selections(), ...selections({ pythonExtraArgs: ['-v'] }),
      { target: ['tests/test_a.py', 'tests', 'tests/unit', 'other/test_d.py', 'other/test_d.py', 'tests'] }, { target: ['a b', 'other/test_d.py', 'tests/unit'] }, { target: ['other/test_d.py', 'other/test_x.PY'] },
      { target: ['.', 'tests', 'test_top.py'] },
    ],
  },
  {
    name: 'unittest: a path in two spellings', files: PY_FILES, probes: inVenv(tools(false, false, true)),
    runs: [{ target: ['tests', 'Tests'] }, { target: ['tests/unit', 'Tests', 'tests/test_a.py'] }, { target: ['other/test_d.py', 'Other/TEST_D.py', 'tests/test_a.py'] }],
  },
  {
    name: 'what the interpreter answers', files: PY_FILES,
    runs: [
      tools(true, false, false), tools(false, false, false), tools(false, true, false), tools(false, true, true), `warning: {odd}\n${tools(true, false, true)}`, `${tools(true, false, true)}{"pytest": 1}\r\n{ broken\n[]\n`,
      `${tools(false, false, true)}${ALL}`, `  ${ALL.trim()}  \r\n\r\n`, 'Traceback: something\n', '', '{"pytest": true, "coverage": true}', 'null',
    ].map(stdout => ({ probes: inVenv(stdout) })).concat([{ probes: inVenv(ALL, 1) }, { probes: inVenv(ALL, null) }, { probes: {} }]),
  },
  {
    name: 'the interpreter of the settings', files: PY_FILES,
    runs: [{ settings: { pythonInterpreter: ' /opt/py/bin/python ' }, probes: onPath(ALL, '/opt/py/bin/python') }, { settings: { pythonInterpreter: '/missing/python' }, probes: { ...inVenv(ALL), ...onPath(ALL, 'python3', 'python', 'py') } }, { settings: { pythonInterpreter: '  ' }, probes: inVenv(ALL) }],
  },
  {
    name: 'the interpreter of a directory venv', files: { 'test_a.py': '', ...empty('venv/bin/python', 'venv/Scripts/python.exe') },
    probes: { '${root}/venv/bin/python': { code: 0, stdout: ALL }, '${root}\\venv\\Scripts\\python.exe': { code: 0, stdout: ALL } }, runs: FULL,
  },
  { name: 'both .venv and venv', files: { 'test_a.py': '', ...VENV, ...empty('venv/bin/python', 'venv/Scripts/python.exe') }, probes: inVenv(ALL), runs: FULL },
  { name: 'an interpreter of the project that cannot be run', files: { 'test_a.py': '', ...VENV }, probes: onPath(ALL, 'python3', 'python', 'py'), runs: FULL },
  {
    name: 'the usual interpreters, one after the other', files: { 'test_a.py': '' },
    runs: [['python3', 'python', 'py'], ['python'], ['python3'], ['py'], []].map(commands => ({ probes: onPath(ALL, ...commands) })).concat([{ probes: { ...onPath('no tools', 'python3', 'py'), ...onPath(ALL, 'python') } }, { settings: { pythonInterpreter: 'python3' }, probes: onPath(ALL, 'python') }] as Array<{ probes: Probes }>),
  },
  config('pytest.ini', { 'pytest.ini': '[pytest]\naddopts = --cov=pkg -q\n' }),
  config('--cov at the end', { 'pytest.ini': '[pytest]\naddopts = -q --cov\n' }),
  config('--cov in a comment', { 'pytest.ini': '[pytest]\n# addopts = --cov=pkg\n; --cov\naddopts = -q ; --cov\nx = 1 # --cov\n' }),
  config('a # that starts no comment', { 'pytest.ini': '[pytest]\naddopts = -k a#b --cov\n' }),
  config('options that only begin like it', { 'pytest.ini': '[pytest]\naddopts = --cov-report=term --no-cov-on-fail --no-cov --coverage --covx x--cov\n' }),
  config('a header with blanks and a comment, Windows line ends', { 'pytest.ini': '[ pytest ] # c\r\naddopts = --cov\r\n' }),
  config('the section after another one', { 'pytest.ini': '[other]\naddopts = --cov\n[pytest]\naddopts = -q\n[more]\nx = --cov\n' }),
  config('the section twice', { 'tox.ini': '[pytest]\naddopts = -q\n[tox]\n[pytest]\naddopts = --cov\n' }),
  config('a line that looks like a header', { 'pytest.ini': '[pytest]\naddopts =\n  [a] --cov\n' }),
  config('pyproject.toml, a text', { 'pyproject.toml': '[project]\nname = "x"\n\n[tool.pytest.ini_options]\naddopts = "--cov=pkg"\n' }),
  config('pyproject.toml, a list', { 'pyproject.toml': '[tool.pytest.ini_options]\naddopts = ["-q", "--cov=pkg"]\n' }),
  config('pyproject.toml, a list over several lines', { 'pyproject.toml': "[tool.pytest.ini_options]\naddopts = [\n  '-q', # --cov\n  '--cov',\n]\n" }),
  config('pyproject.toml, tool.pytest', { 'pyproject.toml': '[tool.pytest]\naddopts = ["--cov"]\n' }),
  config('pyproject.toml, a comment', { 'pyproject.toml': '[tool.pytest.ini_options]\naddopts = "-q"  # --cov=pkg\n' }),
  config('pyproject.toml, a semicolon starts no comment', { 'pyproject.toml': '[tool.pytest.ini_options]\naddopts = "-q ; --cov"\n' }),
  config('pyproject.toml, other tables', { 'pyproject.toml': '[tool.coverage.run]\n# run with --cov\nsource = ["pkg"]\n[tool.other]\nargs = "--cov"\n' }),
  config('setup.cfg', { 'setup.cfg': '[metadata]\nname = x\n\n[tool:pytest]\naddopts =\n    --cov=pkg\n    --cov-report=term\n' }),
  config('setup.cfg, the wrong section', { 'setup.cfg': '[flake8]\nignore = --cov\n[pytest]\naddopts = --cov\n[tool:pytest]\naddopts = -q\n' }),
  config('tox.ini', { 'tox.ini': '[testenv]\ncommands = pytest\n[pytest]\naddopts = --cov pkg\n' }),
  config('tox.ini, the wrong section', { 'tox.ini': '[testenv]\ncommands = pytest --cov\n[pytest]\naddopts = -q\n' }),
  config('pytest.ini wins over pyproject.toml', { 'pytest.ini': '[pytest]\naddopts = -q\n', 'pyproject.toml': '[tool.pytest.ini_options]\naddopts = "--cov=pkg"\n' }),
  config('pytest.ini wins without its section', { 'pytest.ini': '# empty\n', 'tox.ini': '[pytest]\naddopts = --cov=pkg\n' }),
  config('a header and a comment after a semicolon', { 'pytest.ini': '[pytest] ; ours\naddopts = --cov\n' }),
  config('pyproject.toml, a table of a list ends the one before', { 'pyproject.toml': '[tool.pytest.ini_options]\naddopts = "-q"\n[[tool.poe.tasks.check.sequence]]\ncmd = "pytest --cov"\n' }),
  config('pytest.toml', { 'pytest.toml': '[pytest]\naddopts = ["--cov"]\n' }),
  config('.pytest.toml', { '.pytest.toml': '[pytest]\naddopts = ["--cov"]\n' }),
  config('pytest.toml, the wrong table', { 'pytest.toml': '[tool.pytest]\naddopts = ["--cov"]\n' }),
  config('pytest.toml wins over .pytest.toml, without its table', { 'pytest.toml': '', '.pytest.toml': '[pytest]\naddopts = ["--cov"]\n' }),
  config('.pytest.toml wins over pytest.ini', { '.pytest.toml': '[pytest]\naddopts = ["-q"]\n', 'pytest.ini': '[pytest]\naddopts = --cov\n' }),
  config('.pytest.toml wins over pytest.ini, without its table', { '.pytest.toml': '[other]\nx = 1\n', 'pytest.ini': '[pytest]\naddopts = --cov\n' }),
  config('.pytest.ini', { '.pytest.ini': '[pytest]\naddopts = --cov=pkg\n' }),
  config('.pytest.ini wins over pyproject.toml', { '.pytest.ini': '[pytest]\n', 'pyproject.toml': '[tool.pytest]\naddopts = ["--cov"]\n' }),
  config('pyproject.toml without the table is passed over', { 'pyproject.toml': '[project]\nname = "x"\n', 'tox.ini': '[pytest]\naddopts = --cov=pkg\n' }),
  config('pyproject.toml wins over tox.ini', { 'pyproject.toml': '[tool.pytest.ini_options]\naddopts = "-q"\n', 'tox.ini': '[pytest]\naddopts = --cov=pkg\n' }),
  config('tox.ini wins over setup.cfg', { 'tox.ini': '[pytest]\naddopts = -q\n', 'setup.cfg': '[tool:pytest]\naddopts = --cov=pkg\n' }),
  config('tox.ini without the section is passed over', { 'tox.ini': '[tox]\nenvlist = py313\n', 'setup.cfg': '[tool:pytest]\naddopts = --cov=pkg\n' }),
  config('in the workspace folder above the project', { 'pytest.ini': '[pytest]\naddopts = --cov\n', 'libs/calc/setup.py': '', 'libs/calc/test_c.py': '' }, { files: { 'pytest.ini': '[pytest]\naddopts = --cov\n', 'libs/calc/setup.py': '', 'libs/calc/test_c.py': '' } }),
  config('above the workspace folder', {}, { files: { 'pytest.ini': '[pytest]\naddopts = --cov\n', 'libs/calc/setup.py': '', 'libs/calc/test_c.py': '' }, folder: 'libs' }),
  config('a nearer file ends the search', {}, { files: { 'pytest.ini': '[pytest]\naddopts = --cov\n', 'libs/tox.ini': '[pytest]\n', 'libs/calc/setup.py': '', 'libs/calc/test_c.py': '' } }),
];

// .NET

const csproj = (names: readonly string[], properties = '<TargetFramework>net8.0</TargetFramework>', sdk = 'Microsoft.NET.Sdk'): string =>
  `<Project Sdk="${sdk}"><PropertyGroup>${properties}</PropertyGroup><ItemGroup>${names.map(n => `<PackageReference Include="${n}" />`).join('')}</ItemGroup></Project>`;
const TEST_SDK = 'Microsoft.NET.Test.Sdk';
const SOURCES: Files = {
  'T/CalcTests.cs': 'using Xunit;\nnamespace Calc.Tests;\npublic class CalcTests { [Fact] public void Adds() {} }\n',
  'T/More/OtherTests.cs': 'namespace Calc.Tests { public class OtherTests { [Test] public void Divides() {} public class Inner { [Test] public void T() {} } } }',
  'T/More/GenericTests.cs': 'namespace N;\npublic class G<T> { [Test] public void T1() {} }\npublic class P { [TestMethod] public void T2() {} }\n',
  'T/GlobalTests.cs': 'public class GlobalTests { [Test] public void T() {} }',
  'T/Helper.cs': 'namespace Calc.Tests; public class Helper {}',
  'T/obj/Debug/Generated.cs': 'namespace Gen; public class Gen { [Fact] public void T() {} }',
};
const DOTNET_RUNS: readonly Run[] = [
  {}, { settings: { dotnetExtraArgs: ['-c', 'Release', '--timeout', '5m'] } }, { target: ['T/CalcTests.cs'] }, { target: ['T/More'], settings: { dotnetExtraArgs: ['--no-restore'] } }, { target: ['T/More/OtherTests.cs', 'T/CalcTests.cs', 'T/More/OtherTests.cs'] },
  { target: ['T/GlobalTests.cs', 'T/CalcTests.cs'] }, { target: ['T/More'], settings: { exclude: ['Generic*'] } }, { target: ['T/Helper.cs'] }, { target: ['T/Gone.cs'] },
];

export const DOTNET: readonly PlanCase[] = [
  { name: 'VSTest', files: { 'T/T.csproj': csproj([TEST_SDK, 'xunit', 'coverlet.collector']), ...SOURCES }, runs: DOTNET_RUNS },
  { name: 'VSTest: no coverage package', files: { 'T/T.csproj': csproj([TEST_SDK]) }, runs: [{}, ...['XPlat Code Coverage', '"XPlat Code Coverage"', '  XPlat Code Coverage ', '" x "', '""', '"', '   ', 'a "b" c'].map(dotnetCollector => ({ settings: { dotnetCollector } }))] },
  { name: 'VSTest: coverlet.msbuild', files: { 'T/T.csproj': csproj([TEST_SDK, 'coverlet.msbuild']) }, runs: [{}, { settings: { dotnetCollector: 'XPlat Code Coverage' } }] },
  { name: 'VSTest: both coverlet packages', files: { 'T/T.csproj': csproj([TEST_SDK, 'Coverlet.Collector', 'coverlet.msbuild']) }, runs: FULL },
  { name: 'VSTest: a coverage package in Directory.Build.props, several target frameworks', files: { 'T/T.csproj': csproj([TEST_SDK], '<TargetFrameworks>net8.0;net9.0</TargetFrameworks>'), 'Directory.Build.props': csproj(['coverlet.collector'], '') }, runs: FULL },
  { name: 'Microsoft.Testing.Platform: xUnit v3', files: { 'T/T.csproj': csproj(['xunit.v3'], '<TargetFramework>net8.0</TargetFramework><UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>'), ...SOURCES }, runs: DOTNET_RUNS },
  { name: 'Microsoft.Testing.Platform: MSTest', files: { 'T/T.csproj': csproj([], undefined, 'MSTest.Sdk/3.6.4'), ...SOURCES }, runs: DOTNET_RUNS },
  { name: 'Microsoft.Testing.Platform: NUnit', files: { 'T/T.csproj': csproj([TEST_SDK, 'NUnit', 'NUnit3TestAdapter'], '<EnableNUnitRunner>true</EnableNUnitRunner>'), ...SOURCES }, runs: DOTNET_RUNS },
  { name: 'Microsoft.Testing.Platform: TUnit', files: { 'T/T.csproj': csproj(['TUnit']), ...SOURCES }, runs: DOTNET_RUNS },
  { name: 'Microsoft.Testing.Platform: a framework without a filter', files: { 'T/T.csproj': csproj([TEST_SDK, 'xunit'], '<UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>'), ...SOURCES }, runs: [{}, { target: ['T/CalcTests.cs'] }, { target: ['T/Helper.cs'] }] },
  { name: 'Microsoft.Testing.Platform: several target frameworks', files: { 'T/T.csproj': csproj(['TUnit'], '<TargetFrameworks>net9.0;net8.0</TargetFrameworks>'), ...SOURCES }, runs: [{}, { target: ['T/CalcTests.cs'] }] },
];

// Commands of the settings

const custom = (name: string, command: string, target?: readonly string[]): PlanCase =>
  ({ name, files: { 'legacy app/x.txt': '' }, settings: { commands: { 'legacy app': command } }, runs: [{ ...(target !== undefined ? { target } : {}) }] });

export const CUSTOM: readonly PlanCase[] = [
  custom('a command that names the coverage directory twice', 'python -m coverage run -m unittest && python -m coverage xml -o "${coverageDir}/coverage.xml" # ${coverageDir}'),
  custom('a command that does not name it', 'make coverage'),
  custom('a command with blanks around it, and names that only look like it', '  make coverage DIR=$coverageDir ${CoverageDir} {coverageDir} '),
  custom('a selection runs the whole command', 'make coverage', ['legacy app/x.txt']),
];
