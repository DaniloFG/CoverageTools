import { readFileSync, statSync } from 'node:fs';
import path from 'node:path';
import { expect, test } from 'vitest';

const ROOT = path.resolve(__dirname, '../../..');

// The two files that check-size.mjs adds up. `npm test` builds them first.
test('the README says how big the bundled code is, to within a tenth', () => {
  const [, stated] = /bundled code is about (\d+) KB/.exec(readFileSync(path.join(ROOT, 'README.md'), 'utf8')) ?? [];
  const size = ['extension.js', 'worker.js'].reduce((total, file) => total + statSync(path.join(ROOT, 'dist', file)).size, 0) / 1000;
  expect(Number(stated)).toBeGreaterThan(size * 0.9);
  expect(Number(stated)).toBeLessThan(size * 1.1);
});
