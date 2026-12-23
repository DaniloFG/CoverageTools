import path from 'node:path';
import { expect, test } from 'vitest';
import { relativeWithin } from '../../src/paths';

test.each([
  ['/w', '/w', ''],
  ['/w', '/w/a/b.ts', 'a/b.ts'],
  ['/w', '/w/..x/b.ts', '..x/b.ts'],
  ['/w/a', '/w/a/../a/b.ts', 'b.ts'],
  ['/w/a', '/w', undefined],
  ['/w/a', '/w/ab', undefined],
  ['/w/a', '/w/..x', undefined],
])('relativeWithin(%s, %s) is %s', (dir, p, expected) => {
  expect(relativeWithin(dir, p, path.posix)).toBe(expected);
});

test.each([
  ['C:\\w', 'c:\\W\\a\\b.ts', 'a\\b.ts'],
  ['C:\\w', 'C:\\w\\..x\\b.ts', '..x\\b.ts'],
  ['C:\\w\\a', 'C:\\w', undefined],
  ['C:\\w', 'D:\\w\\a', undefined],
])('on Windows, relativeWithin(%s, %s) is %s', (dir, p, expected) => {
  expect(relativeWithin(dir, p, path.win32)).toBe(expected);
});
