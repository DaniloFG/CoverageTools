import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { beforeAll, describe, expect, test } from 'vitest';
import { commandLineSuite } from './golden/commandLineSuite';
import { discoverySuite } from './golden/discoverySuite';
import { dotnetSuite } from './golden/dotnetSuite';
import { loadEngines, type Engines } from './golden/engine';
import { formatSuite } from './golden/formatSuite';
import { globSuite } from './golden/globSuite';
import { toJson } from './golden/json';
import { mergeSuite } from './golden/mergeSuite';
import { modelSuite } from './golden/modelSuite';
import { parsersSuite } from './golden/parsersSuite';
import { pickerSuite } from './golden/pickerSuite';
import { plansSuite } from './golden/plansSuite';
import { settingsSuite } from './golden/settingsSuite';
import { watcherSuite } from './golden/watcherSuite';

/**
 * The reference files that tie this engine to its C# port, the engine of the Visual Studio extension: the C# tests
 * give the same inputs to the port and expect the same results. What each file holds is in the README next to them.
 */
const DIRECTORY = path.join(__dirname, '../../visualstudio/tests/golden');
const UPDATE = process.env.UPDATE_GOLDEN === '1';
const HOW = 'The engine no longer gives what visualstudio/tests/golden says. If that is meant, run ' +
  '"UPDATE_GOLDEN=1 npx vitest run --project unit test/unit/golden.test.ts" and bring the C# port in line.';

const SUITES: Readonly<Record<string, (engines: Engines) => object | Promise<object>>> = {
  'command-line.json': commandLineSuite,
  'discovery.json': discoverySuite,
  'dotnet.json': dotnetSuite,
  'format.json': formatSuite,
  'glob.json': globSuite,
  'merge.json': mergeSuite,
  'model.json': modelSuite,
  'parsers.json': parsersSuite,
  'picker.json': pickerSuite,
  'plans.json': plansSuite,
  'settings.json': settingsSuite,
  'watcher.json': watcherSuite,
};

type Section = ReadonlyArray<{ name: string }>;

/** The sections of a reference file that hold cases: lists of objects with a name. */
function sections(content: object): Map<string, Section> {
  const isCase = (v: unknown): boolean => typeof v === 'object' && v !== null && 'name' in v;
  return new Map(Object.entries(content).filter(([, v]) => Array.isArray(v) && v.length > 0 && v.every(isCase)));
}

/** Fails case by case, by name: the whole text would tell where a file differs, not which case does. */
function compare(expected: object, actual: object): void {
  const written = sections(expected);
  for (const [section, cases] of sections(actual)) {
    const byName = new Map((written.get(section) ?? []).map(c => [c.name, c]));
    for (const c of cases) expect.soft(c, `${section}: ${c.name}. ${HOW}`).toEqual(byName.get(c.name));
  }
}

const skipped = process.platform === 'linux' ? '' : ' (skipped: only on Linux, the files hold what Linux gives and paths and command shims differ here)';

describe.skipIf(skipped !== '')(`golden files of the C# engine${skipped}`, () => {
  let engines: Engines;
  beforeAll(async () => { engines = await loadEngines(); }, 60_000);

  test.each(Object.keys(SUITES))('%s', async file => {
    const actual = await SUITES[file](engines);
    for (const [section, cases] of sections(actual)) {
      const names = cases.map(c => c.name);
      expect(names.filter((name, i) => names.indexOf(name) !== i), `names used twice in ${section}`).toEqual([]);
    }
    const text = toJson(actual);
    const target = path.join(DIRECTORY, file);
    if (UPDATE) {
      mkdirSync(DIRECTORY, { recursive: true });
      writeFileSync(target, text);
      return;
    }
    const written = readFileSync(target, 'utf8');
    if (written !== text) compare(JSON.parse(written), JSON.parse(text));
    expect(written === text, HOW).toBe(true);
  }, 60_000);

  test('every file here is one this test writes', () => {
    expect(readdirSync(DIRECTORY).filter(f => f.endsWith('.json')).sort()).toEqual(Object.keys(SUITES).sort());
  });
});
