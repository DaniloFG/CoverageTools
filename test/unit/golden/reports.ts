/** A report to parse, in one of the contexts of the parsers suite. */
export type ReportCase = { name: string; context: string } & ({ report: string } | { text: string } | { json: unknown });

const COBERTURA = 'dotnet';

const doc = (classes: string, sources: readonly string[] = ['/w'], attributes = ''): string =>
  `<coverage${attributes}><sources>${sources.map(s => `<source>${s}</source>`).join('')}</sources>` +
  `<packages><package name="P"><classes>${classes}</classes></package></packages></coverage>`;
const cls = (filename: string, lines: string, attributes = '', methods = ''): string =>
  `<class name="C" filename="${filename}"${attributes}>${methods === '' ? '' : `<methods>${methods}</methods>`}<lines>${lines}</lines></class>`;
const method = (name: string, lines: string): string => `<method name="${name}" signature="()"><lines>${lines}</lines></method>`;
const line = (number: number | string, hits: number | string, rest = ''): string => `<line number="${number}" hits="${hits}"${rest}/>`;
const branch = (coverage: string, flag = 'True'): string => ` branch="${flag}" condition-coverage="${coverage}"`;

/** Two classes whose rates stand for branches that are on no line, and what the report says it counts in all. */
const unplaced = (covered: number | string, total: number | string, rates: readonly [string, string] = ['0.5', '0.6666']): string => doc(
  cls('src/Calc.cs', line(1, 1), ` branch-rate="${rates[0]}"`) + cls('Lib/Greeter.cs', line(2, 1), ` branch-rate="${rates[1]}"`),
  ['/w'], ` branches-covered="${covered}" branches-valid="${total}"`,
);

export function coberturaCases(): ReportCase[] {
  const text = (name: string, xml: string, context = COBERTURA): ReportCase => ({ name, context, text: xml });
  const broken = [
    '<coverage', '<coverage>', '<coverage lines-valid="1', '<coverage lines-valid', '<coverage lines-valid=1>', '<coverage><!-- c', '<coverage><![CDATA[x', '<coverage></packages>', '<coverage><sources></coverage>',
    '<?xml version="1.0"?>', '<?xml version="1.0"', '<!DOCTYPE coverage [ <!ENTITY a "b"> ', '',
  ];
  return [
    { name: 'coverage.py', context: COBERTURA, report: 'test/fixtures/reports/cobertura-coveragepy.xml' },
    { name: 'coverlet', context: COBERTURA, report: 'test/fixtures/reports/cobertura-coverlet.xml' },
    { name: 'Istanbul\'s Cobertura', context: COBERTURA, report: 'test/fixtures/reports/cobertura-istanbul.xml' },
    { name: 'Microsoft\'s collector', context: COBERTURA, report: 'test/fixtures/reports/cobertura-mscoverage.xml' },
    { name: 'coverlet, async methods, iterators, lambdas and a generated file', context: 'native coverlet', report: 'test/fixtures/native/coverlet.cobertura.xml' },
    { name: 'Microsoft\'s collector, the same code', context: 'native mscoverage', report: 'test/fixtures/native/mscoverage.cobertura.xml' },
    text('a branch line keeps its arms', doc(cls('src/Calc.cs', line(3, 5, branch('50% (1/2)')) + line(4, 0, branch('0% (0/3)')) + line(5, 1, branch('100% (2/2)', 'true')) + line(6, 1, branch('50% (1/2)', 'TRUE'))))),
    text('conditions that say nothing, or too much', doc(cls('src/Calc.cs', [
      line(1, 1, branch('150% (3/2)')), line(2, 1, branch('0% (1/0)')), line(3, 1, branch('50%')), line(4, 1, branch('50% ( 1 / 2 )')), line(5, 1, branch('(a/2)')), line(6, 1, branch('(-1/2)')),
      line(7, 1, branch('')), line(8, 1, ' branch="true"'), line(9, 1, branch('50% (1/2)', 'false')), line(10, 1, branch('50% (1/2)', '1')), line(11, 1, ' condition-coverage="50% (1/2)"'), line(12, 1, branch('(1/2) (3/4)')),
      line(13, 1, branch('(1/2')), line(14, 1, branch('1/2)')),
    ].join('')))),
    text('one file in two classes', doc(cls('src/Calc.cs', line(1, 1) + line(2, 0)) + cls('src/Calc.cs', line(2, 3) + line(7, 0)))),
    text('one file under two spellings', doc(cls('src/Calc.cs', line(1, 1)) + cls('/w/src/Calc.cs', line(1, 2)) + cls('src/../src/Calc.cs', line(2, 0)))),
    text('the signature is the packages, once each, by code unit order', ['Zeta', 'Alpha', 'Zeta', 'alpha', '\u00c1gua', 'B']
      .reduce((xml, p) => xml.replace('</packages>', `<package name="${p}"><classes/></package></packages>`), doc(cls('src/Calc.cs', line(1, 1))))),
    text('a package without a name', doc(cls('src/Calc.cs', line(1, 1))).replace(' name="P"', '')),
    text('lines of the class and of its methods: the class counts', doc(cls('src/Calc.cs', line(1, 1) + line(2, 0), '', method('Add', line(1, 1)) + method('Sub', line(2, 0))))),
    text('the methods count when the total of the report is theirs', doc(
      cls('src/Calc.cs', line(1, 1), '', method('&lt;A&gt;b__0', line(1, 1, branch('50% (1/2)'))) + method('&lt;A&gt;b__1', line(1, 0)) + method('A', line(1, 1))), ['/w'], ' lines-valid="3"')),
    text('the class counts when both totals are the report\'s', doc(cls('src/Calc.cs', line(1, 1) + line(2, 1), '', method('A', line(1, 0) + line(3, 0))), ['/w'], ' lines-valid="2"')),
    text('the class counts when neither total is the report\'s', doc(cls('src/Calc.cs', line(1, 1), '', method('A', line(1, 0) + line(3, 0))), ['/w'], ' lines-valid="7"')),
    ...['0', ''].map(total => text(`the class counts when the total is "${total}" and no method has a line`,
      doc(cls('src/Calc.cs', line(1, 1) + line(2, 0), '', method('A', '')), ['/w'], ` lines-valid="${total}"`))),
    text('methods: the first line, the hits of the lowest line that ran', doc(cls('src/Calc.cs', '', '', [
      method('Down', line(9, 4) + line(7, 0) + line(8, 2)), method('Up', line(3, 0) + line(4, 5) + line(5, 6)), method('Never', line(20, 0)), method('Twice', line(11, 1)), method('Twice', line(12, 0)),
      method('Same', line(13, 1)), method('Same', line(13, 2)), method('Empty', ''), method('Nowhere', line(0, 1)), method('.ctor', line(1, 1)), method('Ran later', line(31, 0) + line(30, 0) + line(32, 7)),
    ].join('')))),
    text('a method without a name', doc(cls('src/Calc.cs', '', '', '<method signature="()"><lines>' + line(1, 1) + '</lines></method>'))),
    text('line numbers that are odd', doc(cls('src/Calc.cs', line('12abc', 1) + line(' 8', 1) + line('+7', 1) + line('1.9', 1) + line(0, 1) + line(-3, 1) + line('', 1) + line('x', 1) + '<line hits="1"/>' + line('00011', 1) + line('99999999999999999999', 1)))),
    text('hits that are odd', doc(cls('src/Calc.cs', line(1, '') + '<line number="2"/>' + line(3, 'x') + line(4, -5) + line(5, '99999999999999') + line(6, 4294967295) + line(7, 4294967296) + line(8, ' 5 ') + line(9, '2.9') + line(10, '0.5') + line(11, '99999999999999999999999')))),
    text('lines that are not where lines are', doc(`<class name="C" filename="src/Calc.cs">${line(1, 1)}<lines>${line(2, 1)}<group>${line(3, 1)}</group></lines><other><lines>${line(4, 1)}</lines></other></class><lines>${line(5, 1)}</lines>`)),
    text('a class without a file name, or with an empty one', doc(`<class name="C"><lines>${line(1, 1)}</lines></class>` + cls('', line(2, 1)) + cls('src/Calc.cs', line(3, 1)))),
    text('the first source that has the file', doc(cls('src/Calc.cs', line(1, 1)), ['/nowhere', '/w', '/elsewhere'])),
    text('a source is trimmed, relative to the report, and may be empty', doc(cls('Calc.cs', line(1, 1)), ['', ' \n ', '\n  ../../src\n '])),
    text('the first hundred sources are looked in, blank ones aside', doc(
      cls('Greeter.cs', line(1, 1)) + cls('GreeterTests.cs', line(2, 1)), [...Array.from({ length: 99 }, (_, i) => `/${i}`), ' ', '/w/Lib', '/w/Lib.Tests'])),
    text('a source in CDATA, with entities', doc(cls('src/Calc.cs', line(1, 1)), ['<![CDATA[/]]>w'])),
    text('a file that is missing keeps its place in the totals', doc(cls('src/Calc.cs', line(1, 1)) + cls('gone/A.cs', line(1, 1) + line(2, 0)) + cls('gone/A.cs', line(3, 1)) + cls('/abs/B.cs', line(1, 0)))),
    text('no file exists', doc(cls('gone/A.cs', line(1, 1)) + cls('gone/B.cs', line(1, 1)))),
    text('files come out by code unit order', doc(['b.cs', 'B.cs', '\u00e1.cs', 'a/b.cs', 'a-b.cs', 'ab.cs', '_.cs', 'Calc.cs', 'i.cs', 'I.cs'].map(name => cls(`src/${name}`, line(1, 1))).join(''))),
    text('an absolute path outside the roots', doc(cls('/elsewhere/Shared.cs', line(1, 1)))),
    text('a deterministic build', doc(cls('/_/src/Calc.cs', line(1, 1)) + cls('/_1/Lib/Greeter.cs', line(2, 1)), [])),
    text('Windows separators and drive', doc(cls('src\\Calc.cs', line(1, 1)) + cls('c:\\w\\Lib\\Greeter.cs', line(2, 0)) + cls('gone\\A.cs', line(3, 1)), ['c:\\w\\']), 'dotnet on Windows'),
    text('Windows, a deterministic build', doc(cls('/_/src/Calc.cs', line(1, 1)) + cls('\\_2\\Lib\\Greeter.cs', line(2, 0)), []), 'dotnet on Windows'),
    text('names with entities', doc(cls('src/Calc.cs', line(1, 1), '', method('Map&lt;T&gt;(&quot;a&quot;, &apos;b&apos;) &amp;&#233;&#x1F600;', line(1, 1)))).replace('name="P"', 'name="A&amp;B"')),
    text('a prolog, a document type, comments and a byte order mark', '\ufeff<?xml version="1.0" encoding="utf-8"?>\n<!-- <coverage> -->\n<!DOCTYPE coverage SYSTEM "http://cobertura.sourceforge.net/xml/coverage-04.dtd" [\n' +
      `  <!ELEMENT coverage (sources?,packages)> <!-- ]> -->\n]>\n${doc(cls('src/Calc.cs', `<!-- ${line(1, 1)} -->${line(2, 1)}<?x y?>`))}\n<!-- end -->\n`),
    text('a document type with quotes and brackets in its comments', `<!DOCTYPE coverage [ <!-- it's "here -->\n <!-- a[1]]> --> <?tool it's ]> here?> ]>${doc(cls('src/Calc.cs', line(1, 1)))}`),
    text('a document type with brackets in its quotes', `<!DOCTYPE coverage PUBLIC '-//x//[' "it's>.dtd" [ <!ATTLIST coverage a CDATA "<!-- ]> <?"> ]>${doc(cls('src/Calc.cs', line(1, 1)))}`),
    text('attributes in single quotes and over several lines', "<coverage\n  lines-valid = '1'\n><packages><package name='P'><classes><class name='C'\n\tfilename='/w/src/Calc.cs' ><lines ><line number='1' hits='2' /></lines ></class></classes></package></packages></coverage>"),
    text('branches on no line, told by the rates of the classes', unplaced(3, 5)),
    text('branches on no line, when the totals do not match the rates', unplaced(9, 11)),
    text('branches on no line, when the totals say nothing', unplaced('', '')),
    text('branches on no line, more covered than counted', unplaced(6, 5)),
    text('branches on no line, fewer covered than the lines show', doc(cls('src/Calc.cs', line(1, 1, branch('100% (2/2)')), ' branch-rate="0.3333"'), ['/w'], ' branches-covered="1" branches-valid="3"')),
    text('branches on no line, one class', doc(cls('src/Calc.cs', line(1, 1, branch('50% (1/2)')), ' branch-rate="0.6"'), ['/w'], ' branches-covered="3" branches-valid="5"')),
    text('branches on no line, one class whose rate says otherwise', doc(cls('src/Calc.cs', line(1, 1, branch('50% (1/2)')), ' branch-rate="0.9"'), ['/w'], ' branches-covered="3" branches-valid="5"')),
    text('branches on no line, a class whose rate matches its lines is left alone', doc(
      cls('src/Calc.cs', line(1, 1, branch('50% (1/2)')), ' branch-rate="0.5"') + cls('Lib/Greeter.cs', line(2, 1), ' branch-rate="0.3333"'), ['/w'], ' branches-covered="2" branches-valid="5"')),
    text('branches on no line, and no class whose rate tells where', doc(
      cls('src/Calc.cs', line(1, 1, branch('50% (1/2)')), ' branch-rate="0.5"') + cls('Lib/Greeter.cs', line(2, 1)), ['/w'], ' branches-covered="3" branches-valid="4"')),
    text('branches on no line, more of one class than are looked for', unplaced(2, 219, ['0.5', '0.0045'])),
    ...['5000001', 'Infinity'].map(total => text(`branches on no line, ${total} of them`, doc(cls('src/Calc.cs', line(1, 1), ' branch-rate="0"'), ['/w'], ` branches-covered="0" branches-valid="${total}"`))),
    ...['5000001', '99999999999999999999'].map(total => text(`a line with ${total} branches`, doc(cls('src/Calc.cs', line(1, 1, branch(`0% (0/${total})`)))))),
    text('no class', '<coverage lines-valid="0"><packages/></coverage>'),
    text('an empty root', '<coverage/>'),
    text('another root', '<Project Sdk="Microsoft.NET.Sdk"></Project>'),
    text('another root, with a report inside', `<report>${doc(cls('src/Calc.cs', line(1, 1)))}</report>`),
    ...broken.map((xml, i) => text(`broken ${i + 1}`, xml)),
    text('cut in the middle of a class', doc(cls('src/Calc.cs', line(1, 1) + line(2, 0))).slice(0, 190)),
  ];
}

const at = (startLine: unknown, startColumn: unknown, endLine: unknown, endColumn: unknown): object =>
  ({ start: { line: startLine, column: startColumn }, end: { line: endLine, column: endColumn } });
const entry = (parts: object, path: string | undefined = '/w/src/a.ts'): object => ({ '/w/src/a.ts': { path, statementMap: {}, fnMap: {}, branchMap: {}, s: {}, f: {}, b: {}, ...parts } });

export function istanbulCases(): ReportCase[] {
  const json = (name: string, value: unknown, context = 'node'): ReportCase => ({ name, context, json: value });
  const text = (name: string, content: string): ReportCase => ({ name, context: 'node', text: content });
  const helpers = ['__export', '__toCommonJS', '__copyProps', '__name', '__defProp', '__getOwnPropDesc', '__getOwnPropNames', '__hasOwnProp', 'get', 'add', '__exportStar_like', '__EXPORT'];
  const same = at(3, 4, 3, 18);
  return [
    { name: 'coverage-final.json', context: 'node', report: 'test/fixtures/reports/coverage-final.json' },
    { name: 'a file that is missing keeps its place in the totals', context: 'only b', report: 'test/fixtures/reports/coverage-final.json' },
    { name: 'Jest, async functions, generators and several functions on a line', context: 'native jest', report: 'test/fixtures/native/jest-final.json' },
    json('branch entries at one position keep their arms apart', entry({
      branchMap: { 0: { loc: same, type: 'cond-expr', locations: [same, same] }, 1: { loc: same, type: 'binary-expr', locations: [same, same] }, 2: { loc: at(3, 5, 3, 6), locations: [] } }, b: { 0: [1, 0], 1: [0, 1], 2: [7] },
    })),
    text('entries are taken in ascending order when their keys are whole numbers', '{"/w/src/a.ts":{"statementMap":{},"s":{"b":3,"10":10,"2":2,"a":1},"branchMap":{},"b":{"10":[10],"9":[9,90],"x":[5],"1":[1]},"fnMap":{"10":{"name":"f"},"2":{"name":"f"}},"f":{"10":10,"2":2}}}'),
    json('the key is the path when the entry has none', { 'src/a.ts': { statementMap: { 0: at(2, 0, 2, 5) }, s: { 0: 1 } } }),
    json('the key is the path when the entry\'s is empty or no text', { 'src/a.ts': { path: '', statementMap: {} }, 'src/b.ts': { path: 5, statementMap: {} } }),
    json('two entries of one file are joined', {
      one: { path: 'src/a.ts', statementMap: { 0: at(1, 0, 1, 5), 1: at(2, 0, 2, 5) }, s: { 0: 1, 1: 0 } }, two: { path: '/w/src/a.ts', statementMap: { 0: at(2, 0, 2, 5), 1: at(3, 0, 3, 5) }, s: { 0: 4, 1: 0 } },
      three: { path: 'src/a.ts', statementMap: { 0: at(1, 0, 1, 5) }, s: { 0: 10 } },
    }),
    json('no file exists', { '/gone/a.ts': { path: '/gone/a.ts', statementMap: { 0: at(1, 0, 1, 5) }, s: { 0: 1 } } }),
    json('esbuild\'s helper functions are counted but have no place, by name only', entry({
      fnMap: Object.fromEntries([...helpers, '__export'].map((name, i) => [i, { name, decl: at(1, 0, 1, 1), loc: at(i === helpers.length ? 7 : 1, 0, 9, 1) }])), f: Object.fromEntries([...helpers, 0].map((_, i) => [i, i % 3])),
    })),
    json('functions of one name on a line are counted one by one', entry({ fnMap: { 0: { name: 'f', loc: at(3, 0, 3, 5) }, 1: { name: 'f', loc: at(3, 10, 3, 15) } }, f: { 0: 1, 1: 0 } })),
    json('functions without a name, a place or an entry', entry({ fnMap: { 0: { name: '', loc: at(1, 0, 2, 1) }, 1: { loc: at(3, 0, 4, 1) }, 2: { name: 'decl', decl: at(5, 9, 5, 12) }, 3: { name: 'none' }, 5: { name: 7, loc: at(6, 0, 6, 1) } }, f: { 0: 1, 1: 2, 2: 3, 3: 4, 4: 5, 5: 6 } })),
    json('a branch is placed at its location, else at its first arm, else at its line', entry({
      branchMap: { 0: { loc: at(1, 2, 1, 9), locations: [at(5, 5, 5, 6)], line: 9 }, 1: { loc: { start: {} }, locations: [at(2, 3, 2, 4)], line: 9 }, 2: { locations: [{ start: {} }], line: 3 }, 3: { line: 0 }, 4: {} },
      b: { 0: [1, 0], 1: [1, 0], 2: [0, 0], 3: [1], 4: [1, 1], 5: [2] },
    })),
    json('a branch placed at its first arm, on the first line', entry({ branchMap: { 0: { locations: [at(1, 5, 1, 9)], line: 9 } }, b: { 0: [1, 0] } })),
    json('counters that are not lists, and an entry without counters', entry({ branchMap: { 0: { loc: at(1, 0, 1, 1) }, 1: { loc: at(2, 0, 2, 1) } }, b: { 0: 1, 1: [], 2: null }, statementMap: { 0: at(1, 0, 1, 5) } })),
    json('places that are odd', entry({
      statementMap: {
        0: at(1, 0, 1, null), 1: at(2.9, 1.9, 3.9, 4.9), 2: at('4', 0, 4, 1), 3: at(0, 0, 1, 1), 4: at(5, -1, 5, -1), 5: at(6, 5, 2, 3), 6: at(7, 99999999999, 7, 99999999999), 7: at(8, 0, 8, 4294967295), 8: at(9, 0, 9, 4294967294),
        9: at(null, null, null, null), 10: { start: { line: 10 } }, 11: [], 12: 'x',
      },
      s: Object.fromEntries(Array.from({ length: 14 }, (_, i) => [i, i + 1])),
    })),
    json('counts that are odd', entry({ statementMap: Object.fromEntries(Array.from({ length: 10 }, (_, i) => [i, at(i + 1, 0, i + 1, 1)])), s: { 0: null, 1: '3', 2: -1, 3: 99999999999, 4: 2.9, 5: true, 6: 4294967295, 7: 0, 8: 1e20, 9: 1e21 } })),
    json('names that read as dates', entry({ path: '2020-01-01T00:00:00Z', fnMap: { 0: { name: '2020-01-01T00:00:00Z', loc: at(1, 0, 2, 1) }, 1: { name: '/Date(1)/', loc: at(3, 0, 4, 1) } }, f: { 0: 1, 1: 0 } })),
    text('a key given twice: the last value, in the first place', '{"/w/src/b.ts":{"statementMap":{}},"/w/src/a.ts":{"statementMap":{}},"/w/src/b.ts":{"statementMap":{"0":{"start":{"line":1,"column":0},"end":{"line":1,"column":3}}},"s":{"0":1}}}'),
    json('sections that are not objects', { '/w/src/a.ts': { path: '/w/src/a.ts', statementMap: {}, s: [1, 2], f: 'x', fnMap: null, b: 5, branchMap: [] } }),
    json('sections that are lists where numbers are the keys', {
      a: { path: 'src/a.ts', statementMap: {}, fnMap: [{ name: 'f', loc: at(1, 0, 1, 5) }], f: { 0: 1 }, branchMap: [{ loc: at(2, 0, 2, 5) }], b: { 0: [1, 0] } },
      b: { path: 'src/b.ts', statementMap: { 0: at(1, 0, 1, 5) }, s: [1], fnMap: { 0: { name: 'f', loc: at(1, 0, 1, 5) } }, f: [1], branchMap: { 0: { loc: at(2, 0, 2, 5) } }, b: [[1, 0]] },
    }),
    text('a byte order mark', '\ufeff{"src/a.ts":{"statementMap":{"0":{"start":{"line":1,"column":0},"end":{"line":1,"column":3}}},"s":{"0":1}}}'),
    json('an empty report', {}),
    json('a list', [1, 2]),
    json('a text', 'coverage'),
    json('null', null),
    json('a package.json', { name: 'pkg', version: '1.0.0' }),
    json('a coverage summary', { total: { lines: { pct: 50 } } }),
    json('an entry whose statementMap is a list', { '/w/src/a.ts': { path: '/w/src/a.ts', statementMap: [] } }),
    text('cut short', '{"/w/a.ts":{"path":'),
    text('a comma too many', '{"/w/src/a.ts":{"path":"/w/src/a.ts","statementMap":{},}}'),
    text('a comment', '{} // done'),
    text('single quotes', "{'/w/src/a.ts':{'statementMap':{}}}"),
    text('a name without quotes', '{a:{"statementMap":{}}}'),
    text('a line end inside a text', '{"/w/src/\na.ts":{"statementMap":{}}}'),
    text('a number with a zero in front', '{"/w/src/a.ts":{"statementMap":{},"s":{"0":01}}}'),
    text('a number JSON does not have', '{"/w/src/a.ts":{"statementMap":{},"s":{"0":NaN}}}'),
    text('something after the end', '{}{}'),
    text('nothing', ''),
  ];
}

const record = (...lines: string[]): string => ['SF:src/a.js', ...lines, 'end_of_record', ''].join('\n');

export function lcovCases(): ReportCase[] {
  const text = (name: string, content: string, context = 'node'): ReportCase => ({ name, context, text: content });
  const sample = ['TN:', 'SF:src/a.js', 'FN:1,add', 'FN:5,9,divide', 'FNDA:2,add', 'FNDA:0,divide', 'DA:2,2', 'DA:6,0', 'BRDA:6,0,0,-', 'BRDA:6,0,1,3', 'end_of_record', ''];
  return [
    { name: 'Node\'s test runner', context: 'native node', report: 'test/fixtures/native/node-test.info' },
    text('lines, branches and functions', sample.join('\n')),
    text('Windows line ends', sample.join('\r\n')),
    text('a byte order mark', `\ufeff${sample.slice(1).join('\n')}`),
    text('names with commas', record('FN:1,a(b,c)', 'FN:3,4,d(e,f)', 'FNDA:5,a(b,c)', 'FNDA:1,d(e,f)', 'FN:7,8', 'FNDA:2,8', 'FN:9,10,', 'FNDA:1,10,', 'FN:11,1x,y')),
    text('a function on one line, and an end line with a zero', record('FN:3,3,one', 'FN:5,10,two', 'FNDA:1,one', 'FNDA:0,two')),
    text('functions without a line or without a name do not count', record('FN:0,f', 'FN:4', 'FN:3,f', 'FN:9,f', 'FNDA:2,f', 'FNDA:0,f', 'FNF:2')),
    text('two records of one file are joined', record('DA:1,1', 'DA:2,0', 'BRDA:1,0,0,1', 'FN:1,f', 'FNDA:1,f') + record('DA:2,3', 'DA:4,0', 'BRDA:1,0,0,2', 'FN:1,f', 'FNDA:2,f')),
    text('several blocks on one line keep their arms apart', record('BRDA:5,0,0,1', 'BRDA:5,0,1,0', 'BRDA:5,1,0,-', 'BRDA:5,1,1,4', 'BRDA:6,2,0,1')),
    text('the function tags of lcov 2.2', record('FNL:0,3,8', 'FNA:0,4,add', 'FNL:1,10', 'FNA:1,0,map(a,b)', 'FNA:0,1,add_alias', 'FNA:2,1,no_line', 'FNL:3,20', 'FNL:,5', 'FNA:4,1', 'FNL:5,0', 'FNA:6,2,late', 'FNL:6,30,29')),
    text('branches that are expressions', record('BRDA:7,e0,(a,b) == 1,4', 'BRDA:7,e0,(a,b) != 1,-', 'BRDA:8,0,1', 'BRDA:9', 'BRDA:0,0,0,1', 'BRDA:10,0,0,x', 'BRDA:11,0,0,')),
    text('of two functions of one name the first counts', record('FN:1,f', 'FN:5,f', 'FNDA:3,f')),
    text('of two functions of one name each counts when the record counts both', record('FN:1,f', 'FN:5,f', 'FNDA:3,f', 'FNDA:0,f', 'FNF:2', 'FNH:1')),
    text('the first of two functions of one name, with the hits of both, when the record counts one', record('FN:1,f', 'FN:5,f', 'FNDA:3,f', 'FNDA:4,f', 'FNF:1')),
    text('each function of a name counts, with fewer hits than functions', record('FN:1,f', 'FN:5,f', 'FN:6,g', 'FNDA:3,f', 'FNF:3')),
    text('more hits than functions of a name are summed on the first', record('FN:1,f', 'FN:5,f', 'FNDA:3,f', 'FNDA:4,f', 'FNDA:5,f', 'FNF:2')),
    text('the hits before the function', record('FNDA:3,f', 'FN:1,f', 'FNF:1')),
    text('hits of a function that is not there', record('FNDA:3,f', 'DA:1,1')),
    text('a line given twice, with a checksum, and odd ones', record('DA:1,1', 'DA:1,2', 'DA:2,1,8gB2vnZ7Vl0', 'DA:abc', 'DA:0,1', 'DA:3', 'DA:4,-1', 'DA:5,x', 'DA:6,99999999999', 'DA: 7, 2', 'DA:8,1.9', 'DA:-9,1', 'DA:99999999999999999999,1', 'DA:7,99999999999999999999999')),
    text('lines come out by number whatever their order', record('DA:10,1', 'DA:9,0', 'DA:100,1', 'DA:2,1')),
    text('a last record without its end', 'SF:src/b.js\nFN:1,f\nFNDA:1,f\nDA:1,7'),
    text('a record ended by the next file', 'SF:src/b.js\nDA:1,7\nSF:src/a.js\nDA:1,0\nend_of_record\n'),
    text('lines outside a record', 'DA:1,1\nTN:x\nend_of_record\nFN:1,f\nSF:src/a.js\nDA:2,1\nend_of_record\nDA:3,1\nhello\n\n'),
    text('tags that are not known, or not quite', record('VER:1', 'LF:9', 'LH:9', 'da:1,1', ' DA:2,1', 'DA :3,1', 'DA:4,1 ', 'BRF:2', 'comment', ':', 'FN:5,f ', 'FNDA:1,f ')),
    text('files that are missing', 'SF:src/a.js\nDA:1,1\nend_of_record\nSF:gone.js\nDA:1,1\nend_of_record\nSF:gone.js\nDA:2,0\nend_of_record\nSF:gone2.js\nDA:1,1\nend_of_record\n'),
    text('no file exists', 'SF:gone.js\nDA:1,1\nend_of_record\n'),
    text('the roots in their order', 'SF:src/calc.js\nDA:1,1\nend_of_record\nSF:src/only.js\nDA:1,1\nend_of_record\n', 'two projects'),
    text('a file name with a colon, a comma and spaces', 'SF:src/a.js\nDA:1,1\nend_of_record\nSF:webpack://app/./src/x, y.js\nDA:1,1\nend_of_record\n'),
    text('an empty record', 'SF:src/a.js\nend_of_record\n'),
    text('nothing', ''),
  ];
}

export interface LoadCase { name: string; file: string; text?: string; encoding?: 'utf-8-bom' | 'utf-16le' | 'utf-16be' }

export function loadCases(): LoadCase[] {
  const lcov = 'TN:\nSF:src/a.js\nDA:1,3\nend_of_record\n';
  const xml = `<?xml version="1.0" encoding="utf-16"?>\n${doc(cls('src/a.js', line(1, 1)), ['.'])}`;
  const withType = (declaration: string): string => xml.replace('utf-16', 'utf-8').replace('\n', `\n<!DOCTYPE coverage${declaration}>\n`);
  const json = '{"src/a.js":{"statementMap":{"0":{"start":{"line":1,"column":0},"end":{"line":1,"column":3}}},"s":{"0":1}}}';
  const cobertura = 'TestResults/x/coverage.cobertura.xml';
  const istanbul = 'coverage/coverage-final.json';
  const tracefile = 'coverage/lcov.info';
  return [
    { name: 'LCOV', file: tracefile, text: lcov },
    { name: 'LCOV, a byte order mark', file: tracefile, text: lcov, encoding: 'utf-8-bom' },
    { name: 'LCOV, UTF-16', file: tracefile, text: lcov, encoding: 'utf-16le' },
    { name: 'Cobertura, a byte order mark', file: cobertura, text: xml.replace('utf-16', 'utf-8'), encoding: 'utf-8-bom' },
    { name: 'Cobertura, UTF-16 little endian', file: cobertura, text: xml, encoding: 'utf-16le' },
    { name: 'Cobertura, UTF-16 big endian', file: cobertura, text: xml, encoding: 'utf-16be' },
    { name: 'Cobertura that says it is UTF-16 and is not', file: cobertura, text: xml },
    { name: 'Cobertura with a document type', file: cobertura, text: withType(' SYSTEM "http://cobertura.sourceforge.net/xml/coverage-04.dtd"') },
    { name: 'Cobertura with a document type that declares its elements', file: cobertura, text: withType(' [\n  <!ELEMENT coverage ANY>\n]') },
    { name: 'Cobertura with a document type whose comments have quotes and brackets', file: cobertura, text: withType(" [\n  <!-- it's a[1]]> -->\n  <?tool it's ]> here?>\n]") },
    { name: 'Cobertura with a document type whose quotes have brackets', file: cobertura, text: withType(' SYSTEM "a[1>b.dtd"') },
    { name: 'Istanbul', file: istanbul, text: json },
    { name: 'Istanbul, UTF-16', file: istanbul, text: json, encoding: 'utf-16le' },
    { name: 'a coverage.py data file', file: '.coverage', text: 'SQLite format 3\0' },
    { name: 'a name that is no report', file: 'notes.txt', text: lcov },
    { name: 'a report that is gone', file: tracefile },
    { name: 'empty JSON', file: istanbul, text: '' },
    { name: 'blank JSON', file: istanbul, text: ' \r\n\t' },
    { name: 'JSON cut short', file: istanbul, text: json.slice(0, 40) },
    { name: 'a coverage summary', file: 'coverage/coverage-summary.json', text: '{"total":{"lines":{"total":1,"covered":1,"skipped":0,"pct":100}}}' },
    { name: 'an entry without a statementMap', file: istanbul, text: '{"src/a.js":{"path":"src/a.js"}}' },
    { name: 'empty XML', file: cobertura, text: '' },
    { name: 'only a byte order mark', file: cobertura, text: '', encoding: 'utf-8-bom' },
    { name: 'XML cut in the prolog', file: cobertura, text: '<?xml version="1.0"' },
    { name: 'XML cut in the name of the root', file: cobertura, text: '<?xml version="1.0"?><cover' },
    { name: 'XML cut in a comment', file: cobertura, text: '<!-- a report' },
    { name: 'XML cut in the document type', file: cobertura, text: '<!DOCTYPE coverage [ <!ELEMENT x (y)> ' },
    { name: 'XML cut in a comment of the document type', file: cobertura, text: '<!DOCTYPE coverage [ <!-- x ]><coverage>' },
    { name: 'XML cut in the quotes of the document type', file: cobertura, text: '<!DOCTYPE coverage SYSTEM "x.dtd><coverage>' },
    { name: 'XML cut after the document type', file: cobertura, text: '<!DOCTYPE coverage SYSTEM "x.dtd">\n' },
    { name: 'XML cut inside the root', file: cobertura, text: '<coverage><packages>' },
    { name: 'another XML', file: 'coverage.xml', text: '<?xml version="1.0"?>\n<!-- c -->\n<project name="x"/>' },
    { name: 'another XML, cut', file: 'coverage.xml', text: '<project name="x"' },
    { name: 'a root that starts like ours', file: 'coverage.xml', text: '<coverages/>' },
    { name: 'not XML at all', file: 'coverage.xml', text: 'not xml at all' },
    { name: 'empty LCOV', file: tracefile, text: '' },
    { name: 'blank LCOV', file: tracefile, text: ' \n\n' },
    { name: 'LCOV cut in its record', file: tracefile, text: 'TN:\nSF:src/a.js\nDA:1,3\n' },
    { name: 'LCOV cut in its second record', file: tracefile, text: `${lcov}SF:src/b.js\nDA:1` },
    { name: 'LCOV without a file', file: tracefile, text: 'TN:\n' },
    { name: 'LCOV that starts with the end of a record', file: tracefile, text: 'end_of_record\n' },
    { name: 'LCOV after blank lines', file: 'coverage.lcov', text: '\n\n  SF:src/a.js\nDA:1,1\nend_of_record' },
    { name: 'LCOV with a file that cannot be looked for', file: tracefile, text: `${lcov}SF:src/b\0.js\nDA:1,1\nend_of_record\n` },
    { name: 'not LCOV', file: tracefile, text: 'hello world\nSF:src/a.js\n' },
    { name: 'not LCOV, with a tag inside the first line', file: tracefile, text: 'See TN: below\nSF:src/a.js\nDA:1,1\nend_of_record\n' },
    { name: 'a tag in small letters', file: tracefile, text: 'sf:src/a.js\nend_of_record\n' },
  ];
}

export interface ResolveCase {
  name: string; rules: 'posix' | 'windows'; raw: string; sources: readonly string[]; reportDir: string; roots: readonly string[]; exists: readonly string[];
  /** Where each of `roots` really is, when a case tells. */
  realRoots?: readonly string[];
}

export function resolveCases(): ResolveCase[] {
  type Where = Pick<ResolveCase, 'reportDir' | 'roots' | 'exists' | 'realRoots'>;
  const posix = (name: string, raw: string, sources: readonly string[], where: Where): ResolveCase => ({ name, rules: 'posix', raw, sources, ...where });
  const windows = (name: string, raw: string, sources: readonly string[], where: Where): ResolveCase => ({ name: `Windows: ${name}`, rules: 'windows', raw, sources, ...where });
  const plain: Where = { reportDir: '/w/TestResults/x', roots: ['/w'], exists: ['/w/src/a.cs', '/w/TestResults/x/a.cs', '/w/meu c\u00f3digo/a.cs'] };
  const outside: Where = { reportDir: '/r', roots: ['/w'], exists: ['/w/src/a.cs', '/w/lib/b.cs', '/w/proj/src/a.cs'] };
  const nested: Where = { reportDir: '/w/packages/app/coverage', roots: ['/w'], exists: ['/w/src/a.js', '/w/packages/app/src/a.js', '/w/packages/app/only-here.js', '/w/top.js'] };
  const temporary: Where = { reportDir: '/tmp/run-1/cov', roots: ['/w'], exists: ['/tmp/src/a.js', '/w/src/a.js', '/tmp/run-1/only-up.js'] };
  const deep: Where = { reportDir: '/1/2/3/4/5/6/7/8/9/10', roots: ['/a'], exists: ['/1/x.js', '/1/2/y.js', '/z.js'] };
  const drives: Where = { reportDir: 'd:\\b\\coverage', roots: ['C:\\a', 'D:\\b'], exists: ['C:\\a\\src\\calc.js', 'D:\\b\\src\\calc.js', 'D:\\b\\pkg\\src\\calc.js'] };
  const drive: Where = { reportDir: 'C:\\w\\TestResults', roots: ['C:\\w'], exists: ['C:\\w\\src\\a.cs', 'C:\\w\\lib\\b.cs'] };
  const linked: Where = { reportDir: '/tmp/run-1', roots: ['/home/w'], realRoots: ['/data/w'], exists: ['/home/w/src/a.js', '/data/w/src/a.js', '/data/w2/src/a.js'] };
  const mapped: Where = { reportDir: 'C:\\tmp\\run-1', roots: ['Z:\\repo'], realRoots: ['\\\\server\\share\\repo'], exists: ['Z:\\repo\\pkg\\a.py', '\\\\server\\share\\repo\\pkg\\a.py', '\\\\server\\share\\repo2\\a.py'] };
  return [
    posix('an absolute path', '/w/src/a.cs', [], plain),
    posix('an absolute path that is not clean', '/w/src/../src//./a.cs', [], plain),
    posix('relative to a source', 'src/a.cs', ['/w'], plain),
    posix('relative to the report', 'a.cs', [], plain),
    posix('relative to a root', 'src/a.cs', [], plain),
    posix('a deterministic path', '/_/src/a.cs', [], plain),
    posix('spaces and accents', 'meu c\u00f3digo/a.cs', ['/w'], plain),
    posix('a relative path that goes up', '../x/a.cs', [], plain),
    posix('names are compared exactly', 'SRC/a.cs', [], plain),
    posix('nowhere, relative', 'src/missing.cs', ['/w/sub', '/w'], plain),
    posix('nowhere, relative, without a source', 'src/missing.cs', [], plain),
    posix('nowhere, absolute', '/elsewhere//missing.cs', ['/w'], plain),
    posix('nowhere, deterministic', '/_/missing.cs', [], plain),
    posix('the sources in their order, before the report and the roots', 'a.cs', ['/missing', '/s'], { ...plain, exists: ['/s/a.cs', '/w/TestResults/x/a.cs', '/w/a.cs'] }),
    posix('a relative source is relative to the report', 'a.cs', ['../../s'], { ...plain, exists: ['/w/s/a.cs', '/w/a.cs'] }),
    posix('a deterministic source', 'src/a.cs', ['/_/proj/'], outside),
    posix('a deterministic source that is only the prefix', 'src/a.cs', ['/_/'], outside),
    posix('a deterministic source without its last separator', 'src/a.cs', ['/_'], outside),
    posix('a numbered deterministic source', 'lib/b.cs', ['/_3/'], outside),
    posix('a numbered deterministic path', '/_1/src/a.cs', [], outside),
    posix('a deterministic path with two digits', '/_12/lib/b.cs', [], outside),
    posix('almost a deterministic path', '/_x/src/a.cs', [], outside),
    posix('almost a deterministic path, with a number', '/_1x/src/a.cs', [], outside),
    posix('the root that holds the report, of two that have the file', 'src/calc.js', [], { reportDir: '/b/coverage', roots: ['/a', '/b'], exists: ['/a/src/calc.js', '/b/src/calc.js'] }),
    posix('the nearest directory above the report', 'src/a.js', [], nested),
    posix('a file only the project has', 'only-here.js', [], nested),
    posix('a file only the root has', 'top.js', [], nested),
    posix('the way up ends at the innermost root', 'x.js', [], { reportDir: '/w/inner/coverage', roots: ['/other', '/w/inner', '/w'], exists: ['/w/x.js', '/other/x.js'] }),
    posix('a report outside the roots: the roots in their order', 'src/calc.js', [], { reportDir: '/tmp/run-1/coverage', roots: ['/b', '/a'], exists: ['/a/src/calc.js', '/b/src/calc.js'] }),
    posix('a report outside the roots: the roots before what is above it', 'src/a.js', [], temporary),
    posix('a report outside the roots: what is above it, last', 'only-up.js', [], temporary),
    posix('a report outside the roots: eight directories up', 'y.js', [], deep),
    posix('a report outside the roots: not nine', 'x.js', [], deep),
    posix('no root', 'a.js', [], { reportDir: '/p/coverage', roots: [], exists: ['/p/a.js'] }),
    posix('no root and nowhere', 'b.js', [], { reportDir: '/p/coverage', roots: [], exists: ['/p/a.js'] }),
    posix('a deterministic path is tried upwards before the roots', '/_/src/a.cs', [], { reportDir: '/b/proj/TestResults/x', roots: ['/a', '/b'], exists: ['/a/src/a.cs', '/b/proj/src/a.cs'] }),
    posix('a root whose name starts like another', 'a.js', [], { reportDir: '/w/app2/coverage', roots: ['/w/app', '/w/app2'], exists: ['/w/app/a.js', '/w/a.js'] }),
    posix('a report in a directory whose name begins with two dots is in the root', 'src/a.js', [], { reportDir: '/w/..x/coverage', roots: ['/w'], exists: ['/w/src/a.js', '/w/..x/src/a.js'] }),
    posix('a report above the root is outside', 'src/a.js', [], { reportDir: '/w', roots: ['/w/app'], exists: ['/src/a.js', '/w/app/src/a.js'] }),
    posix('a report next to the root is outside', 'src/a.js', [], { reportDir: '/w/x', roots: ['/w/app'], exists: ['/w/src/a.js', '/w/app/src/a.js'] }),
    windows('backslashes and the case of the drive', 'c:\\w\\src\\a.cs', ['C:\\w'], drive),
    windows('slashes, with a source', 'src/a.cs', ['c:\\w'], drive),
    windows('a deterministic path', '/_/src/a.cs', [], drive),
    windows('a deterministic path with backslashes', '\\_2\\lib\\b.cs', [], { ...drive, reportDir: 'C:\\r' }),
    windows('a deterministic source', 'lib\\b.cs', ['/_1/'], { ...drive, reportDir: 'C:\\r' }),
    windows('the root that holds the report', 'src/calc.js', [], drives),
    windows('the nearest directory above the report', 'src\\calc.js', [], { ...drives, reportDir: 'D:\\b\\pkg\\coverage' }),
    windows('a report in a directory whose name begins with two dots is in the root', 'src/a.js', [], { reportDir: 'C:\\w\\..x\\coverage', roots: ['C:\\w'], exists: ['C:\\w\\src\\a.js', 'C:\\w\\..x\\src\\a.js'] }),
    windows('a report above the root is outside', 'src/a.js', [], { reportDir: 'C:\\w', roots: ['C:\\w\\app'], exists: ['C:\\src\\a.js', 'C:\\w\\app\\src\\a.js'] }),
    windows('a report next to the root is outside', 'src/a.js', [], { reportDir: 'C:\\w\\x', roots: ['C:\\w\\app'], exists: ['C:\\w\\src\\a.js', 'C:\\w\\app\\src\\a.js'] }),
    windows('nowhere, relative', 'src/missing.cs', [], drive),
    windows('nowhere, absolute', 'd:/x/../missing.cs', [], drive),
    windows('an absolute path without a drive is on the drive of the report', '/src/a.cs', ['C:\\w'], { reportDir: 'D:\\w\\TestResults', roots: ['D:\\w'], exists: ['C:\\src\\a.cs', 'D:\\src\\a.cs', 'D:\\w\\src\\a.cs'] }),
    windows('a share', '\\\\server\\share\\src\\a.cs', [], { ...drive, exists: ['\\\\server\\share\\src\\a.cs'] }),
    posix('where a root that was opened through a link really is', '/data/w/src/a.js', [], linked),
    posix('where a root really is, by a source', 'a.js', ['/data/w/src'], linked),
    posix('where a root really is, the file is nowhere', '/data/w/src/gone.js', [], linked),
    posix('where a root really is, by a source, the file is nowhere', 'gone.js', ['/data/w/src'], linked),
    posix('next to where a root really is', '/data/w2/src/a.js', [], linked),
    posix('a root as it was opened comes before where another one really is', '/data/w/src/a.js', [], { ...linked, roots: ['/home/w', '/data/w'], realRoots: ['/data/w', '/data/w'] }),
    posix('two roots that really are in one place', '/data/w/src/a.js', [], { ...linked, roots: ['/x', '/home/w', '/y'], realRoots: ['/x', '/data/w', '/data/w'] }),
    windows('the share of a mapped drive', '//SERVER/share/repo/pkg/a.py', [], mapped),
    windows('the share of a mapped drive, by a source', 'a.py', ['\\\\server\\share\\repo\\pkg'], mapped),
    windows('the share of a mapped drive, the file is nowhere', '\\\\server\\share\\repo\\gone.py', [], mapped),
    windows('the share of a mapped drive that was opened whole', '\\\\server\\share\\repo\\pkg\\a.py', [], { ...mapped, roots: ['z:\\'], realRoots: ['\\\\server\\share\\'] }),
    windows('next to the folder on the share of a mapped drive', '\\\\server\\share\\repo2\\a.py', [], mapped),
    windows('a path on the mapped drive', 'z:\\repo\\pkg\\a.py', [], mapped),
    windows('the long form of a path on a drive', '\\\\?\\c:\\w\\src\\..\\src\\a.cs', [], drive),
    windows('the long form of a path on a drive, by a source', 'a.cs', ['\\\\?\\C:\\w\\src'], drive),
    windows('the long form of a path on a share', '\\\\?\\UNC\\server\\share\\src\\a.cs', [], { ...drive, exists: ['\\\\server\\share\\src\\a.cs'] }),
    windows('the long form of the share of a mapped drive', '\\\\?\\unc\\server\\share\\repo\\pkg\\a.py', [], mapped),
    windows('the long form of a path, the file is nowhere', '\\\\?\\c:\\w\\gone.cs', [], drive),
    windows('a root in the long form: a relative path', 'src/a.cs', [], { reportDir: '\\\\?\\C:\\w\\TestResults', roots: ['\\\\?\\C:\\w'], realRoots: ['C:\\w'], exists: ['\\\\?\\C:\\w\\src\\a.cs'] }),
    windows('a root in the long form: an absolute path', 'C:\\w\\src\\a.cs', [], { reportDir: '\\\\?\\C:\\w\\TestResults', roots: ['\\\\?\\C:\\w'], realRoots: ['C:\\w'], exists: ['\\\\?\\C:\\w\\src\\a.cs'] }),
    windows('a device, which has no short form', '\\\\.\\C:\\w\\src\\a.cs', [], drive),
    windows('a volume, which has no short form', '\\\\?\\Volume{1}\\w\\src\\a.cs', [], drive),
  ];
}
