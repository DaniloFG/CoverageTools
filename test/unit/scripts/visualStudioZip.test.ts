import { describe, expect, test } from 'vitest';
import { readZip } from '../../../scripts/visualstudio-zip.mjs';
import { zip } from './zip';

const FILES = [
  { name: 'a.txt', data: 'hello '.repeat(100) },
  { name: 'dir/b.json', data: '{}', method: 0 },
  { name: 'empty', data: '' },
  { name: 'n\u00e3o.txt', data: 'x', flags: 0x800 },
];

/** Reads the whole zip, the way the package check does. */
function readAll(buffer: Buffer): Record<string, string> {
  return Object.fromEntries(readZip(buffer).map((entry) => [entry.name, entry.read().toString('utf8')]));
}

test('reads stored, compressed and empty files, with their sizes', () => {
  expect(readAll(zip(FILES))).toEqual({ 'a.txt': 'hello '.repeat(100), 'dir/b.json': '{}', empty: '', 'n\u00e3o.txt': 'x' });
  const [a, b] = readZip(zip(FILES));
  expect(a.size).toBe(600);
  expect(a.compressedSize).toBeLessThan(100);
  expect(b).toMatchObject({ size: 2, compressedSize: 2 });
});

test('folders are not files', () => {
  expect(readAll(zip([{ name: 'dir/', data: '', method: 0 }, { name: 'dir/a', data: '1' }]))).toEqual({ 'dir/a': '1' });
});

test('a comment at the end is allowed, even one that looks like the end record', () => {
  expect(readAll(zip([FILES[0]], { comment: 'made by hand' }))).toHaveProperty(['a.txt']);
  expect(readAll(zip([FILES[0]], { comment: 'PK\u0005\u0006 and more text, long enough for a record' }))).toHaveProperty(['a.txt']);
});

test('a zip with nothing in it has no files', () => {
  expect(readZip(zip([]))).toEqual([]);
});

describe('what is wrong is an error that says so, never a wrong answer', () => {
  const one = FILES[0];

  test.each<[string, Buffer, RegExp]>([
    ['an empty file', Buffer.alloc(0), /not a zip/i],
    ['text', Buffer.from('this is not a zip file, only a line of text'), /not a zip/i],
    ['the end cut off', zip(FILES).subarray(0, -10), /not a zip/i],
    ['the start cut off', zip(FILES).subarray(40), /malformed/i],
    ['more files than there are', zip([one], { count: 3 }), /malformed/i],
    ['fewer files than there are', zip(FILES, { count: 1 }), /malformed/i],
    ['a directory outside the file', zip([one], { directoryOffset: 0x7fffffff }), /malformed/i],
    ['a directory bigger than the file', zip([one], { directorySize: 0x7fffffff }), /malformed/i],
    ['a ZIP64 marker in the end record', zip([one], { count: 0xffff }), /zip64/i],
    ['a ZIP64 marker in a file', zip([{ ...one, size: 0xffffffff }]), /zip64/i],
    ['more than one disk', zip([one], { disk: 1 }), /disk/i],
    ['an encrypted file', zip([{ ...one, flags: 1 }]), /encrypted/i],
    ['another compression method', zip([{ ...one, method: 12 }]), /method/i],
    ['a file that starts outside', zip([{ ...one, localOffset: 0x7ffffff0 }]), /malformed/i],
    ['a file that starts where there is none', zip([{ ...one, localOffset: 7 }]), /malformed/i],
    ['a file longer than the zip', zip([{ ...one, compressedSize: 0x7fffffff }]), /malformed/i],
    ['two names for one file', zip([{ ...one, localName: 'b.txt' }]), /name/i],
  ])('%s', (_name, buffer, message) => {
    expect(() => readZip(buffer)).toThrow(message);
  });

  test.each<[string, Buffer, RegExp]>([
    ['content that is not the one packed', zip([{ ...one, crc: 1 }]), /a\.txt.*corrupted/i],
    ['a size below the real one', zip([{ ...one, size: 10 }]), /a\.txt.*corrupted/i],
    ['a size above the real one', zip([{ ...one, size: 5000 }]), /a\.txt.*corrupted/i],
    // The data starts after the header (30), the name (5) and the extra field (8).
    ['compressed data that is damaged', zip([one]).fill(0xff, 43, 50), /a\.txt.*corrupted/i],
    ['a stored file with two sizes', zip([{ name: 'a.txt', data: 'abc', method: 0, size: 2 }]), /a\.txt.*corrupted/i],
  ])('%s', (_name, buffer, message) => {
    expect(() => readAll(buffer)).toThrow(message);
  });

  test('a small file that says it unpacks to a huge one is refused before unpacking anything', () => {
    const bomb = zip(Array.from({ length: 50 }, (_, i) => ({ name: `f${i}`, data: 'x', size: 0x10000000 })));
    expect(() => readZip(bomb)).toThrow(/unpacks to/i);
  });

  test('too many files are refused', () => {
    const many = zip(Array.from({ length: 10_001 }, (_, i) => ({ name: `f${i}`, data: '', method: 0 })));
    expect(() => readZip(many)).toThrow(/files/i);
  });
});

test('whatever byte is damaged, and wherever the file is cut, it ends with an answer or an Error', () => {
  const good = zip(FILES);
  // A fixed sequence: the same damage on every run.
  let seed = 12345;
  const random = (limit: number) => {
    seed = (Math.imul(seed, 1103515245) + 12345) >>> 0;
    return (seed >>> 8) % limit;
  };
  for (let i = 0; i < 3000; i++) {
    const damaged = Buffer.from(good.subarray(0, i % 3 === 0 ? random(good.length) : good.length));
    for (let n = 0; n <= i % 4 && damaged.length > 0; n++) damaged[random(damaged.length)] = random(256);
    try {
      readAll(damaged);
    } catch (error) {
      expect((error as Error).message).toMatch(/zip|malformed|corrupted|unpacks|method|encrypted|disk|name/i);
    }
  }
});
