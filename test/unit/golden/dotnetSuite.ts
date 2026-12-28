import type { DotnetTestFramework, TestType } from '../../../src/adapters/dotnetShared';
import { ATTRIBUTES, FACTS, PROJECT, SELECTIONS, SOLUTIONS, SOURCES, TREE } from './dotnetCases';
import { onBoth, portable, type Engines } from './engine';
import { MemoryFs } from './fs';
import { filesJson, textJson } from './text';

const FRAMEWORKS: ReadonlyArray<DotnetTestFramework | undefined> = ['mstest', 'nunit', 'xunit3', 'tunit', 'xunit', undefined];

const type = (name: string, generic = false): TestType => ({ name, generic });
const FILTERS: ReadonlyArray<{ name: string; types: readonly TestType[] }> = [
  { name: 'one class', types: [type('A.B.CalcTests')] },
  { name: 'two classes of one namespace', types: [type('A.B.C'), type('A.B.D')] },
  { name: 'classes of two namespaces', types: [type('A.B.C'), type('A.D'), type('A.B.E')] },
  { name: 'a nested class', types: [type('A.B.C+Inner'), type('A.B.C+Inner+Deep')] },
  { name: 'a class without a namespace', types: [type('Global')] },
  { name: 'a class without a namespace next to another', types: [type('Global'), type('A.B.C')] },
  { name: 'a generic class', types: [type('A.G', true)] },
  { name: 'a class nested in a generic one, next to a plain one', types: [type('A.G+Inner', true), type('A.C')] },
  { name: 'names that are not ASCII', types: [type('C\u00e1lculo.Testes.C\u00e1lculoTests')] },
];

export async function dotnetSuite(engines: Engines): Promise<object> {
  const { posix } = engines;
  const facts = [];
  for (const { name, files } of FACTS) {
    facts.push({
      name,
      files: filesJson(files),
      ...(await onBoth(engines, async engine => {
        const fs = new MemoryFs(engine, files);
        const found = await engine.dotnetShared.readProjectFacts(fs.at(PROJECT), fs);
        return {
          isTest: found.isTest, usesMtp: found.usesMtp, sdk: found.sdk, targetFrameworks: found.targetFrameworks,
          framework: found.framework ?? null, packages: [...found.packages].sort(),
        };
      })),
    });
  }

  const testFiles = [];
  for (const file of TREE.asked) {
    testFiles.push({
      name: file,
      ...(await onBoth(engines, engine => {
        const fs = new MemoryFs(engine, TREE.files);
        return engine.dotnetShared.isTestSourceFile(fs.at(TREE.projectDir), fs.at(file), fs);
      })),
    });
  }
  const selections = [];
  for (const { name, paths, exclude } of SELECTIONS) {
    selections.push({
      name, paths, exclude,
      ...(await onBoth(engines, engine => {
        const fs = new MemoryFs(engine, TREE.files);
        return engine.dotnetShared.testTypesOf(paths.map(p => fs.at(p)), exclude, fs);
      })),
    });
  }
  const solutions = [];
  for (const { name, path, text } of SOLUTIONS) {
    solutions.push({
      name, path, text: textJson(text),
      ...(await onBoth(engines, engine => portable(engine.dotnetShared.projectsInSolution(text, engine.path.join(engine.places.root, ...path.split('/'))), engine))),
    });
  }

  return {
    about: 'What is read from .NET projects, C# sources and solutions, as text. facts: the project is `project`, `files` are all the files there are. testFiles and selections are about the files of `tree`.',
    project: PROJECT,
    facts,
    testTypes: SOURCES.map(({ name, framework, source }) =>
      ({ name, framework, source: textJson(source), expected: posix.dotnetShared.testTypesIn(source, framework) })),
    hasTestAttributes: ATTRIBUTES.map(source => ({ name: source, expected: posix.dotnetShared.hasTestAttributes(source) })),
    tree: { projectDir: TREE.projectDir, files: filesJson(TREE.files) },
    testFiles,
    selections,
    filters: FILTERS.map(({ name, types }) => ({
      name, types,
      expected: {
        vstest: posix.dotnetShared.fullyQualifiedNameFilter(types),
        mtp: Object.fromEntries(FRAMEWORKS.map(f => [f ?? 'none', posix.dotnetMtp.mtpFilterArgs(f, types) ?? null])),
      },
    })),
    solutions,
  };
}
