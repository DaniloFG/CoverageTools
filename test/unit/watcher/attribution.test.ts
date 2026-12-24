import nodePath from 'node:path';
import { expect, test } from 'vitest';
import type { Project } from '../../../src/adapters/types';
import { isWithin, ownerOf, ownersOf, resultsRootOf, unownedKey } from '../../../src/watcher/attribution';

function p(dir: string): Project {
  return { key: `project:${dir}`, adapter: 'custom', ecosystem: 'custom', dir, name: nodePath.basename(dir), supportsPartial: false, meta: {} };
}

test('a report belongs to the nearest project above it', () => {
  expect(ownerOf('/w/api/Tests/TestResults/g1/coverage.cobertura.xml', [p('/w/api/Tests'), p('/w/api')])!.dir).toBe('/w/api/Tests');
  expect(ownerOf('/w/api/coverage/lcov.info', [p('/w/api/Tests'), p('/w/api')])!.dir).toBe('/w/api');
});

test('a report with no project above has no owner', () => {
  expect(ownerOf('/w/web/coverage/lcov.info', [p('/w/api')])).toBeUndefined();
  expect(ownerOf('/w/api2/coverage/lcov.info', [p('/w/api')])).toBeUndefined();
  expect(ownerOf('/w/coverage/lcov.info', [])).toBeUndefined();
});

test('Windows paths are attributed case-insensitively', () => {
  const win = nodePath.win32;
  const projects = [p('C:\\Work\\Api'), p('C:\\Work\\Api\\Tests')];
  expect(ownerOf('c:\\work\\api\\tests\\TestResults\\g\\coverage.cobertura.xml', projects, win)!.dir).toBe('C:\\Work\\Api\\Tests');
  expect(ownerOf('C:/Work/API/coverage/lcov.info', projects, win)!.dir).toBe('C:\\Work\\Api');
  expect(ownerOf('C:\\Work\\Api2\\coverage\\lcov.info', projects, win)).toBeUndefined();
  // POSIX paths stay case-sensitive.
  expect(ownerOf('/w/API/coverage/lcov.info', [p('/w/api')], nodePath.posix)).toBeUndefined();
});

test('isWithin accepts the directory itself and its descendants only', () => {
  expect(isWithin('/w', '/w')).toBe(true);
  expect(isWithin('/w/', '/w/a/b')).toBe(true);
  expect(isWithin('/w', '/wx/a')).toBe(false);
  expect(isWithin('/', '/w/a')).toBe(true);
  expect(isWithin('C:\\', 'c:\\w', nodePath.win32)).toBe(true);
  expect(isWithin('C:\\W', 'D:\\W\\a', nodePath.win32)).toBe(false);
});

test('resultsRootOf strips the GUID folder under TestResults, otherwise uses the report directory', () => {
  expect(resultsRootOf('/w/TestResults/3f2a9c1e-0b7d-4c55-9a1e-2f3b4c5d6e7f/coverage.cobertura.xml')).toBe('/w/TestResults');
  expect(resultsRootOf('/w/TestResults/coverage.cobertura.xml')).toBe('/w/TestResults');
  expect(resultsRootOf('/w/coverage/lcov.info')).toBe('/w/coverage');
  expect(resultsRootOf('C:\\w\\testresults\\g\\coverage.cobertura.xml', nodePath.win32)).toBe('C:\\w\\testresults');
});

test('unownedKey combines results root and signature', () => {
  expect(unownedKey('/w/TestResults/g/coverage.cobertura.xml', 'A|B')).toBe('unowned:/w/TestResults#A|B');
  expect(unownedKey('/w/coverage/lcov.info', '')).toBe('unowned:/w/coverage#');
});

function pe(dir: string, ecosystem: Project['ecosystem'], file: string): Project {
  return { ...p(dir), key: `project:${dir}/${file}`, ecosystem };
}

const THREE = [pe('/w', 'python', 'pyproject.toml'), pe('/w', 'node', 'package.json'), pe('/w', 'dotnet', 'Api.csproj')];

test.each([
  ['TestResults/g1/coverage.cobertura.xml', 'cobertura', 'dotnet'],
  ['TestResults/g1/ana_PC_2026-12-24.03_29_15.cobertura.xml', 'cobertura', 'dotnet'],
  ['TestResults/g1/coverage.info', 'lcov', 'dotnet'],
  ['coverage/coverage-final.json', 'istanbul', 'node'],
  ['coverage/lcov.info', 'lcov', 'node'],
  ['coverage/cobertura-coverage.xml', 'cobertura', 'node'],
  ['coverage.xml', 'cobertura', 'python'],
  ['coverage.lcov', 'lcov', 'python'],
  ['.coverage', 'coveragepy', 'python'],
] as const)('among projects sharing a directory, %s (%s) is of the %s one: its tools give a report that name', (file, format, ecosystem) => {
  for (const projects of [THREE, [...THREE].reverse()]) {
    expect(ownersOf(`/w/${file}`, projects, nodePath.posix, format).map(o => o.ecosystem)).toEqual([ecosystem]);
    const onWindows = projects.map(o => ({ ...o, dir: 'C:\\w' }));
    expect(ownersOf(`C:\\w\\${file.replaceAll('/', '\\').toUpperCase()}`, onWindows, nodePath.win32, format).map(o => o.ecosystem)).toEqual([ecosystem]);
  }
});

test('a report with a name of its own is told by its format, when that is one of a single ecosystem', () => {
  const projects = [pe('/w', 'python', 'pyproject.toml'), pe('/w', 'node', 'package.json')];
  expect(ownerOf('/w/out/unit.info', projects, nodePath, 'lcov')!.ecosystem).toBe('node');
  expect(ownerOf('/w/out/unit.json', projects, nodePath, 'istanbul')!.ecosystem).toBe('node');
  expect(ownersOf('/w/out/unit.xml', projects, nodePath, 'cobertura')).toHaveLength(2);
  expect(ownersOf('/w/out/x-cobertura.xml', THREE, nodePath, 'cobertura')).toHaveLength(3);
});

test('a name of an ecosystem that has no project there says nothing', () => {
  const projects = [pe('/w', 'dotnet', 'Api.csproj'), pe('/w', 'node', 'package.json')];
  expect(ownersOf('/w/coverage.xml', projects, nodePath, 'cobertura')).toHaveLength(2);
  expect(ownersOf('/w/coverage.lcov', projects, nodePath, 'lcov').map(o => o.ecosystem)).toEqual(['node']);
  expect(ownersOf('/w/coverage/lcov.info', [THREE[0], THREE[2]], nodePath, 'lcov')).toHaveLength(2);
});

test('two .NET projects sharing a directory share its reports, but not with the Node project there', () => {
  const [a, b] = [pe('/w', 'dotnet', 'A.csproj'), pe('/w', 'dotnet', 'B.csproj')];
  expect(ownersOf('/w/TestResults/g1/coverage.cobertura.xml', [a, b], nodePath, 'cobertura')).toEqual([a, b]);
  expect(ownersOf('/w/TestResults/g1/coverage.cobertura.xml', [a, THREE[1], b], nodePath, 'cobertura')).toEqual([a, b]);
});

test('the name does not move a report away from the nearest project', () => {
  expect(ownerOf('/w/web/coverage.xml', [...THREE, pe('/w/web', 'node', 'package.json')], nodePath, 'cobertura')!.dir).toBe('/w/web');
  expect(ownersOf('/w/x/lcov.info', [p('/w/a')], nodePath, 'lcov')).toHaveLength(0);
});
