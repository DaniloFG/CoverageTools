import type { Engines } from './engine';

const ARGS = [
  '', 'plain', 'a b', 'c"d', '"', '""', 'x\\', 'x\\\\', 'a\\"b', 'a\\\\"b', '\\', 'a\\b', 'C:\\Program Files\\x\\', 'a\\\n', 'a&b', 'a|b', 'a<b>c', 'a^b', '(a)', 'a;b,c', '%PATH%', 'a%b', 'wow!',
  '`x`', 'a*b?', '[slug]', '$HOME', "it's", '--reporter=json', '-p:Include="[Calc]*"', 'caf\u00e9.js', '\u5185\u90e8', 'a\tb', 'a\nb', 'a\n', '~/x', 'a@b', 'a%+=:,./-_b', 'src/[id]/page (1).test.ts',
];

const COMMANDS: ReadonlyArray<readonly [string, readonly string[]]> = [
  ['node_modules/.bin/jest.cmd', ['--coverage', 'a b']], ['node_modules\\.bin\\vitest.CMD', ['a&b']], ['..\\node_modules\\.bin\\jest.cmd', ['a"b']], ['C:/w/node_modules/.bin/c8.cmd', ['%A%', '']],
  ['node_modules/.bin/sub/x.cmd', ['a b']], ['node_modules/.bin/jest', ['a b']], ['C:/Program Files/nodejs/npm.cmd', ['test']], ['C:\\Program Files (x86)\\t&t\\run.bat', ['x', 'y z']],
  ['yarn', ['jest', 'x&y']], ['npm', ['run', 'test:unit', '--', '--coverageDirectory=C:\\my tmp\\', '--ci']], ['npx', ['--no-install', 'jest', '^a$']],
  ['./jest.cmd', []], ['.\\tools/run.bat', ['x']], ['./node_modules/.bin/jest.cmd', []], ['../up.cmd', []], ['./.tools.cmd', []], ['./../up.cmd', []], ['./a/../b.cmd', []], ['.cmd', []],
  ['a/../b.cmd', []], ['a//b/./c.cmd', []], ['C:/x/./y/../z.bat', ['']], ['//server/share/a/../x.cmd', ['1']], ['tools/', []],
];

const SPLITS: ReadonlyArray<{ name: string; items: readonly string[]; base: number; limit: number }> = [
  { name: 'everything fits', items: ['a.ts', 'b.ts', 'c.ts'], base: 10, limit: 100 },
  { name: 'exactly at the limit', items: ['aaaa', 'bbbb', 'cccc'], base: 10, limit: 32 },
  { name: 'one over the limit', items: ['aaaa', 'bbbb', 'cccc'], base: 10, limit: 31 },
  { name: 'quoting counts', items: ['a b', 'a&b', '(x)', 'plain', '"q"'], base: 0, limit: 40 },
  { name: 'an item too long for the limit is alone', items: ['a', 'x'.repeat(60), 'b', 'c'], base: 5, limit: 40 },
  { name: 'a base over the limit leaves one item in each', items: ['a', 'b'], base: 50, limit: 40 },
  { name: 'nothing', items: [], base: 5, limit: 40 },
];

export function commandLineSuite({ posix, windows }: Engines): object {
  const { quoteForCmd, cmdCommandLine } = posix.exec;
  const { shellQuote, argCost, splitByCost } = posix.nodeShared;
  if (COMMANDS.some(([command, args]) => cmdCommandLine(command, args) !== windows.exec.cmdCommandLine(command, args))) throw new Error('cmdCommandLine depends on the platform');
  return {
    about: 'Pure functions, the same on every platform. quoteForCmd: `doubled` is with the second layer of carets. shellQuote: for `sh` and for cmd.exe. splitByCost: `items` in groups that fit in `limit` next to `base`.',
    quoteForCmd: ARGS.map(arg => ({ name: arg, expected: quoteForCmd(arg, false), doubled: quoteForCmd(arg, true), cost: argCost(arg) })),
    cmdCommandLine: COMMANDS.map(([command, args]) => ({ name: [command, ...args].join(' '), command, args, expected: cmdCommandLine(command, args) })),
    shellQuote: ARGS.map(arg => ({ name: arg, expected: shellQuote(arg, false), windows: shellQuote(arg, true) })),
    splitByCost: SPLITS.map(({ name, items, base, limit }) => ({ name, items, base, limit, expected: splitByCost(items, base, limit) })),
  };
}
