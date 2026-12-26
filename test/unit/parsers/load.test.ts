import { mkdirSync, mkdtempSync, realpathSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { afterEach, beforeEach, expect, test } from 'vitest';
import { formatOf, loadReport } from '../../../src/parsers/load';
import { FORMAT_PRIORITY, NotCoverageReportError, ReportParseError } from '../../../src/parsers/types';
import { lines } from '../helpers';

let root: string;

beforeEach(() => {
  root = realpathSync.native(mkdtempSync(path.join(tmpdir(), 'ct-load-')));
  mkdirSync(path.join(root, 'src'));
  mkdirSync(path.join(root, 'coverage'));
  writeFileSync(path.join(root, 'src/a.js'), 'a();\nb();\n');
});

afterEach(() => rmSync(root, { recursive: true, force: true }));

function write(rel: string, content: string): string {
  const p = path.join(root, rel);
  writeFileSync(p, content);
  return p;
}

const LCOV = 'TN:\nSF:src/a.js\nDA:1,3\nDA:2,0\nend_of_record\n';

test.each([
  ['coverage/coverage-final.json', 'istanbul'], ['out/custom.json', 'istanbul'],
  ['coverage/lcov.info', 'lcov'], ['coverage.lcov', 'lcov'],
  ['TestResults/g/coverage.cobertura.xml', 'cobertura'], ['coverage.xml', 'cobertura'],
  ['.coverage', 'coveragepy'], ['notes.txt', undefined],
])('formatOf(%s) is %s', (p, f) => expect(formatOf(p)).toBe(f));

test('formatOf looks only at the file name, in either separator style and any case', () => {
  expect(formatOf('C:\\w\\Coverage\\LCOV.INFO')).toBe('lcov');
  expect(formatOf('/w/.coverage/notes.txt')).toBeUndefined();
  expect(formatOf('/w/py/.coverage')).toBe('coveragepy');
});

test('FORMAT_PRIORITY is istanbul, cobertura, lcov, coveragepy', () => {
  expect(FORMAT_PRIORITY).toEqual(['istanbul', 'cobertura', 'lcov', 'coveragepy']);
});

test('loadReport reads a real file from disk and resolves against roots', () => {
  const report = loadReport(write('coverage/lcov.info', LCOV), [root]);
  expect(report.files.map(f => f.path)).toEqual([path.join(root, 'src/a.js')]);
  expect(lines(report.files[0])).toEqual([[1, 3], [2, 0]]);
  expect(report.dropped).toBe(0);
});

test('a folder that was opened through a link has the files that the report names by where they really are', () => {
  const link = path.join(root, 'link');
  symlinkSync(path.join(root, 'src'), link, 'junction');
  const report = loadReport(write('coverage/lcov.info', ['a.js', 'gone.js'].map(name => `SF:${path.join(root, 'src', name)}\nDA:1,1\nend_of_record\n`).join('')), [link]);
  expect(report.files.map(f => f.path)).toEqual([path.join(link, 'a.js'), path.join(link, 'gone.js')]);
  expect(report.dropped).toBe(1);
});

test('loadReport strips a UTF-8 BOM', () => {
  const report = loadReport(write('coverage.xml', '\ufeff<?xml version="1.0"?>\n<coverage><sources><source>' + root +
    '</source></sources><packages><package name="p"><classes><class filename="src/a.js"><lines>' +
    '<line number="1" hits="2"/></lines></class></classes></package></packages></coverage>'), [root]);
  expect(report.files.map(f => f.path)).toEqual([path.join(root, 'src/a.js')]);
  expect(report.signature).not.toBe('');
});

test('loadReport decodes UTF-16 reports with a byte order mark', () => {
  const xml = '<?xml version="1.0"?>\n<coverage><sources><source>' + root +
    '</source></sources><packages><package name="p"><classes><class filename="src/a.js"><lines>' +
    '<line number="1" hits="2"/></lines></class></classes></package></packages></coverage>';
  const le = Buffer.concat([Buffer.from([0xff, 0xfe]), Buffer.from(xml, 'utf16le')]);
  const be = Buffer.concat([Buffer.from([0xfe, 0xff]), Buffer.from(xml, 'utf16le').swap16()]);
  for (const bytes of [le, be]) {
    writeFileSync(path.join(root, 'coverage.xml'), bytes);
    expect(loadReport(path.join(root, 'coverage.xml'), [root]).files.map(f => f.path)).toEqual([path.join(root, 'src/a.js')]);
  }
});

test('loadReport on a .coverage file throws ReportParseError: conversion happens before loading', () => {
  expect(() => loadReport(write('.coverage', 'SQLite format 3\0'), [root])).toThrow(ReportParseError);
});

test('a coverage.xml whose root element is not <coverage> throws NotCoverageReportError', () => {
  expect(() => loadReport(write('coverage.xml', '<?xml version="1.0"?>\n<!-- c -->\n<project/>'), [root]))
    .toThrow(NotCoverageReportError);
  expect(() => loadReport(write('coverage.xml', 'not xml at all'), [root])).toThrow(NotCoverageReportError);
});

test.each([
  'SYSTEM "a>b.dtd"',
  "[ <!-- it's here --> <!ELEMENT coverage ANY> ]",
  '[ <!-- a[1]]> --> <?tool ]>?> ]',
])('a coverage.xml is found to be a report behind any document type: %s', type => {
  const xml = `<?xml version="1.0"?>\n<!DOCTYPE coverage ${type}>\n<coverage><packages><package name="p"><classes><class filename="src/a.js"><lines>` +
    '<line number="1" hits="2"/></lines></class></classes></package></packages></coverage>';
  expect(loadReport(write('coverage.xml', xml), [root]).files.map(lines)).toEqual([[[1, 2]]]);
  // Cut in its document type, it is still being written.
  expect(() => loadReport(write('coverage.xml', xml.slice(0, 45)), [root])).toThrow(ReportParseError);
});

test('a .json that is not an Istanbul coverage map throws NotCoverageReportError', () => {
  expect(() => loadReport(write('coverage/coverage-summary.json', '{"total":{"lines":{"pct":50}}}'), [root]))
    .toThrow(NotCoverageReportError);
  expect(() => loadReport(write('coverage/x.json', '{"src/a.js":{"path":"src/a.js"}}'), [root]))
    .toThrow(NotCoverageReportError);
});

test('a .info or .lcov file that is not a tracefile throws NotCoverageReportError', () => {
  expect(() => loadReport(write('coverage.lcov', 'hello world\n'), [root])).toThrow(NotCoverageReportError);
});

test.each([
  ['coverage/coverage-final.json', ''],
  ['coverage/coverage-final.json', '{"src/a.js":{"statementMap":'],
  ['coverage.xml', '  \n'],
  ['coverage.xml', '<?xml version="1.0"?><cover'],
  ['coverage.xml', '<coverage><packages>'],
  ['coverage/lcov.info', ''],
  ['coverage/lcov.info', ' \n\n'],
  ['coverage/lcov.info', 'TN:\nSF:src/a.js\nDA:1,3\n'],
])('empty or truncated %s (%j) throws ReportParseError', (rel, content) => {
  expect(() => loadReport(write(rel, content), [root])).toThrow(ReportParseError);
});

test('an LCOV tracefile with content but no records is a valid empty report', () => {
  expect(loadReport(write('coverage/lcov.info', 'TN:\n'), [root])).toEqual({ files: [], signature: '', dropped: 0 });
  expect(loadReport(write('coverage.lcov', 'TN:test'), [root]).files).toEqual([]);
});

test('an LCOV tracefile whose last record has no end_of_record is truncated even after complete records', () => {
  expect(() => loadReport(write('coverage/lcov.info', LCOV + 'SF:src/a.js\nDA:1,1\n'), [root])).toThrow(ReportParseError);
});

test('a file that disappeared before it was read throws ReportParseError', () => {
  expect(() => loadReport(path.join(root, 'coverage/lcov.info'), [root])).toThrow(ReportParseError);
});

test('a file that cannot even be looked for is a missing one, not the end of the report', () => {
  // A path in a folder of somebody else's, as `/root/app/a.py` from a container, fails the same way.
  const report = loadReport(write('coverage/lcov.info', LCOV + 'SF:src/b\0.js\nDA:1,1\nend_of_record\n'), [root]);
  expect(report.files.map(f => f.path)).toEqual([path.join(root, 'src/a.js'), path.join(root, 'src/b\0.js')]);
  expect(report.dropped).toBe(1);
});

test('other read failures are plain errors', () => {
  mkdirSync(path.join(root, 'dir.json'));
  let error: unknown;
  try {
    loadReport(path.join(root, 'dir.json'), [root]);
  } catch (e) {
    error = e;
  }
  expect(error).toBeInstanceOf(Error);
  expect(error).not.toBeInstanceOf(ReportParseError);
  expect(error).not.toBeInstanceOf(NotCoverageReportError);
});

test('a file with an unknown format throws NotCoverageReportError', () => {
  expect(() => loadReport(write('notes.txt', 'x'), [root])).toThrow(NotCoverageReportError);
});
