import { expect, test } from 'vitest';
import { EOL, FileBuilder, type FileCoverageData } from '../../src/model';
import { unionFileLists, unionFileListsInSlices, unionFiles } from '../../src/merge';
import { processorSeconds } from './adapters/processorTime';
import { declRanges, decls, file, lines } from './helpers';

test('union sums matching records and keeps unmatched ones from both sides', () => {
  const a = file('/w/a.ts', [[1, 1], [2, 0]]);
  const b = file('/w/a.ts', [[2, 4], [9, 1]]);
  expect(lines(unionFiles([a, b]))).toEqual([[1, 1], [2, 4], [9, 1]]);
});

test('a line record and a range record on the same line are different statements', () => {
  const a = file('/w/a.ts', [[1, 1]]);
  const rb = new FileBuilder('/w/a.ts');
  rb.addStatement(1, 0, 1, EOL, 2);
  const u = unionFiles([a, rb.build()]);
  expect(Array.from(u.statements)).toEqual([1, 0, 0, 0, 1, 1, 0, 1, EOL, 2]);
});

test('declarations match by name and start line; branches by line, col and arm', () => {
  const ab = new FileBuilder('/w/a.ts');
  ab.addBranch(1, 0, 0, 1); ab.addBranch(1, 0, 1, 0);
  ab.addDeclaration('f', 1, 0, 3, 1, 1);
  ab.addDeclaration('g', 5, 0, 6, 1, 0);
  const bb = new FileBuilder('/w/a.ts');
  bb.addBranch(1, 0, 1, 2); bb.addBranch(1, 4, 0, 1);
  bb.addDeclaration('f', 1, 0, 3, 1, 2);
  bb.addDeclaration('f', 9, 0, 9, EOL, 1);
  bb.addDeclaration('g', 5, 0, 6, 1, 3);
  bb.addDeclaration('h', 2, 0, 2, EOL, 0);
  const u = unionFiles([ab.build(), bb.build()]);
  expect(Array.from(u.branches)).toEqual([1, 0, 0, 1, 1, 0, 1, 2, 1, 4, 0, 1]);
  expect(decls(u)).toEqual([['f', 1, 3], ['f', 9, 1], ['g', 5, 3], ['h', 2, 0]]);
  expect(u.names).toEqual(['f', 'g', 'h']);
});

test('declarations with the same start line but different names stay separate', () => {
  const ab = new FileBuilder('/w/a.ts');
  ab.addDeclaration('f', 4, 0, 5, 1, 1);
  const bb = new FileBuilder('/w/a.ts');
  bb.addDeclaration('g', 4, 0, 5, 1, 2);
  expect(decls(unionFiles([ab.build(), bb.build()]))).toEqual([['f', 4, 1], ['g', 4, 2]]);
});

test('a matching declaration keeps the range of the first part', () => {
  const ab = new FileBuilder('/w/a.ts');
  ab.addDeclaration('f', 4, 2, 8, 1, 1);
  const bb = new FileBuilder('/w/a.ts');
  bb.addDeclaration('f', 4, 7, 9, EOL, 5);
  expect(declRanges(unionFiles([ab.build(), bb.build()]))).toEqual([['f', 4, 2, 8, 1, 6]]);
  expect(declRanges(unionFiles([bb.build(), ab.build()]))).toEqual([['f', 4, 7, 9, EOL, 6]]);
});

test('union of three parts sums all of them and saturates', () => {
  const u = unionFiles([
    file('/w/a.ts', [[1, 0xfffffff0]]), file('/w/a.ts', [[1, 0x20], [2, 1]]), file('/w/a.ts', [[2, 2]]),
  ]);
  expect(u.path).toBe('/w/a.ts');
  expect(lines(u)).toEqual([[1, 0xffffffff], [2, 3]]);
});

test.each([1, 2, 3, 4, 5, 6, 7, 8, 9])('however many parts are added up, here %i, the first one gives the range and none is lost', count => {
  const parts = Array.from({ length: count }, (_, i) => {
    const b = new FileBuilder('/w/a.ts');
    b.addLine(1, 1);
    b.addLine(100 - i, i);
    b.addBranch(1, 0, i % 2, 1);
    b.addDeclaration('f', 1, i, 9, i, 1);
    return b.build();
  });
  const u = unionFiles(parts);
  expect(lines(u)).toEqual([[1, count], ...parts.map((_, i) => [100 - i, i]).reverse()]);
  expect(Array.from(u.branches)).toEqual([1, 0, 0, Math.ceil(count / 2), ...(count > 1 ? [1, 0, 1, Math.floor(count / 2)] : [])]);
  expect(declRanges(u)).toEqual([['f', 1, 0, 9, 0, count]]);
  expect(unionFileLists(parts.slice(0, 4), parts.slice(4))).toEqual([u]);
});

test('unionFiles takes the parts of one file only', () => {
  expect(() => unionFiles([])).toThrow('unionFiles needs at least one part');
  const parts = ['/w/a.ts', '/w/a.ts', '/w/a.ts', '/w/b.ts', '/w/c.ts'].map(path => file(path, [[1, 1]]));
  expect(() => unionFiles(parts)).toThrow('unionFiles got different paths: /w/a.ts and /w/b.ts');
});

// As in a report with an entry for each class or function of a generated file.
test('a file that comes twenty thousand times costs what its lines do', async () => {
  const parts = Array.from({ length: 20_000 }, (_, i) => file('/w/a.ts', Array.from({ length: 5 }, (_, k) => [5 * i + k + 1, 1] as const)));
  // Not `toEqual`, which would take minutes to describe a difference among so many.
  const hasAll = (union: FileCoverageData): boolean =>
    union.statements.length === 100_000 * 5 && lines(union).every(([line, count], i) => line === i + 1 && count === 1);
  expect(await processorSeconds(() => expect(hasAll(unionFiles(parts))).toBe(true))).toBeLessThan(5);
  expect(await processorSeconds(() => expect(unionFileLists(parts, []).map(hasAll)).toEqual([true]))).toBeLessThan(5);
  expect(await processorSeconds(async () => expect((await unionFileListsInSlices([], parts)).map(hasAll)).toEqual([true]))).toBeLessThan(5);
}, 120_000);

test('one file with many parts is added up in slices, too', async () => {
  const parts = Array.from({ length: 10 }, (_, i) => file('/w/a.ts', [[i + 1, 1]]));
  let yields = 0;
  const yieldToLoop = (): Promise<void> => { yields++; return Promise.resolve(); };
  expect(await unionFileListsInSlices(parts, [], { sliceMs: 0, yieldToLoop })).toEqual([unionFiles(parts)]);
  expect(yields).toBe(9);
});

test('unionFileLists unions by path and keeps files present on one side only', () => {
  const left = [file('/w/a.ts', [[1, 1]]), file('/w/b.ts', [[1, 0], [2, 1]])];
  const right = [file('/w/b.ts', [[1, 2]]), file('/w/c.ts', [[4, 1]])];
  const u = unionFileLists(left, right);
  expect(u.map(f => [f.path, lines(f)])).toEqual([
    ['/w/a.ts', [[1, 1]]],
    ['/w/b.ts', [[1, 2], [2, 1]]],
    ['/w/c.ts', [[4, 1]]],
  ]);
});

test('unionFiles does not mutate its inputs', () => {
  const mk = (n: number) => {
    const b = new FileBuilder('/w/a.ts');
    b.addLine(1, n); b.addLine(n + 1, 1);
    b.addBranch(1, 0, 0, n);
    b.addDeclaration(`f${n}`, 1, 0, 2, 0, n);
    return b.build();
  };
  const parts = [mk(1), mk(2)];
  const snapshot = () => parts.map(p => ({
    statements: Array.from(p.statements), branches: Array.from(p.branches),
    declarations: Array.from(p.declarations), names: [...p.names],
  }));
  const before = snapshot();
  const u = unionFiles(parts);
  expect(snapshot()).toEqual(before);
  expect(u.statements).not.toBe(parts[0].statements);
  expect(lines(u)).toEqual([[1, 3], [2, 1], [3, 1]]);
});
