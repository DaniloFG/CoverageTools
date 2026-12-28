import { expect, test } from 'vitest';
import { ReportParseError } from '../../../src/parsers/types';
import { decodeEntities, scanXml } from '../../../src/parsers/xml';

function events(xml: string): unknown[] {
  const out: unknown[] = [];
  scanXml(xml, {
    open: (name, attrs) => out.push(['open', name, { ...attrs }]),
    text: t => out.push(['text', t]),
    close: name => out.push(['close', name]),
  });
  return out;
}

test('reports elements, attributes, text and entities; skips prolog, DOCTYPE, comments and CDATA markers', () => {
  expect(events('<?xml version="1.0"?><!DOCTYPE coverage SYSTEM "x"><a b="1 &amp; 2"><!-- c --><d>t&lt;</d></a>')).toEqual([
    ['open', 'a', { b: '1 & 2' }],
    ['open', 'd', {}],
    ['text', 't<'],
    ['close', 'd'],
    ['close', 'a'],
  ]);
  expect(events('<a><![CDATA[x<&y]]></a>')).toEqual([['open', 'a', {}], ['text', 'x<&y'], ['close', 'a']]);
});

test('handles a BOM, single quotes, self-closing tags, numeric references and whitespace', () => {
  const xml = '﻿<?xml version="1.0"?>\n<a  x = \'1\' y="&quot;&apos;&gt;&#65;&#x42;&#10;">\n  <b/>\n  <c z="2" />\n</a >\n';
  expect(events(xml)).toEqual([
    ['open', 'a', { x: '1', y: '"\'>AB\n' }],
    ['open', 'b', {}],
    ['close', 'b'],
    ['open', 'c', { z: '2' }],
    ['close', 'c'],
    ['close', 'a'],
  ]);
});

test('a DOCTYPE with an internal subset is skipped', () => {
  expect(events('<!DOCTYPE a [ <!ENTITY e "v>"> ]><a/>')).toEqual([['open', 'a', {}], ['close', 'a']]);
});

test.each([
  '<!DOCTYPE a [ <!-- it\'s here --> <!ELEMENT a ANY> ]>',
  '<!DOCTYPE a [ <!-- a[1]]> --> ]>',
  '<!DOCTYPE a [ <?tool it\'s ]> here?> ]>',
  '<!DOCTYPE a SYSTEM "a>b">',
  '<!DOCTYPE a PUBLIC \'-//x//["\' "it\'s.dtd" [ <!ATTLIST a b CDATA "<!-- ]> <?"> ]>',
])('what a DOCTYPE has in comments, instructions and quotes does not end it: %s', type => {
  expect(events(`${type}<a/>`)).toEqual([['open', 'a', {}], ['close', 'a']]);
});

test('decoding a long run of ampersands stays linear', () => {
  // Quadratic decoding takes tens of seconds at this size; linear decoding takes milliseconds.
  const s = '&'.repeat(2_000_000);
  const t = performance.now();
  expect(decodeEntities(s)).toBe(s);
  expect(decodeEntities(`${s};&amp;`)).toBe(`${s};&`);
  expect(performance.now() - t).toBeLessThan(2_000);
});

test('a reference too long to be valid stays as written', () => {
  expect(decodeEntities('&averyveryverylongname; &lt;')).toBe('&averyveryverylongname; <');
  expect(decodeEntities('a & b &#x10FFFF; &#1114112;')).toBe('a & b \u{10FFFF} &#1114112;');
});

test('throws ReportParseError on truncated input', () => {
  const types = ['<!DOCTYPE a [ <!-- c ]><a/>', '<!DOCTYPE a [ <?x ]><a/>', '<!DOCTYPE a SYSTEM "x><a/>', '<!DOCTYPE a [ ><a/>', '<!DOCTYPE a [ <!ELEMENT a ANY> '];
  for (const xml of ['<a><b', '<a><b>', '<a x="1', '<a><!-- c', '', '<?xml version="1.0"?>', '<a></b>', ...types]) {
    expect(() => events(xml), xml).toThrow(ReportParseError);
  }
});
