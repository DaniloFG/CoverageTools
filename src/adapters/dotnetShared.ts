import path from 'node:path';
import { relativeWithin } from '../paths';
import type { FsReader } from './types';

export type DotnetTestFramework = 'mstest' | 'nunit' | 'xunit' | 'xunit3' | 'tunit';

/** What the .NET adapters need to know about a project, read from its MSBuild files as text. */
export interface ProjectFacts {
  isTest: boolean;
  /** The tests run on Microsoft.Testing.Platform rather than VSTest. */
  usesMtp: boolean;
  /** Referenced package names, lower-cased. */
  packages: ReadonlySet<string>;
  /** The project SDK without its version (e.g. `Microsoft.NET.Sdk`), '' when none is declared. */
  sdk: string;
  targetFrameworks: string[];
  framework: DotnetTestFramework | undefined;
}

/** How far up from the project directory imported MSBuild files and global.json are looked for. */
const MAX_LEVELS = 20;
/** Imported by MSBuild before the project body, in this order. */
const PROPS_FILES = ['Directory.Build.props', 'Directory.Packages.props'];
/** Imported by MSBuild after the project body. */
const TARGETS_FILES = ['Directory.Build.targets'];

const MTP_RUNNER_PROPERTIES = [
  'enablemstestrunner',
  'enablenunitrunner',
  'usemicrosofttestingplatformrunner',
  'testingplatformdotnettestsupport',
];

const XML_COMMENT = /<!--[\s\S]*?-->/g;
/** An element with a Condition attribute, self-closing or up to its closing tag (MSBuild groups do not nest). */
const CONDITIONAL_ELEMENT = /<([A-Za-z_][\w.-]*)\b[^>]*?\sCondition\s*=\s*(?:"[^"]*"|'[^']*')[^>]*?(?:\/>|>[\s\S]*?<\/\1\s*>)/g;
/** An element with only text inside: an MSBuild property (or item metadata, which no fact depends on). */
const SIMPLE_ELEMENT = /<([A-Za-z_][\w.-]*)(?:\s[^>]*)?>([^<]*)<\/\1\s*>/g;
const PACKAGE_REFERENCE = /<(?:Global)?PackageReference\b[^>]*?\sInclude\s*=\s*(?:"([^"]*)"|'([^']*)')/gi;
const PROJECT_SDK = /<Project\b[^>]*?\sSdk\s*=\s*(?:"([^"]*)"|'([^']*)')/i;
const SDK_ELEMENT = /<Sdk\b[^>]*?\sName\s*=\s*(?:"([^"]*)"|'([^']*)')/gi;
const IMPORT_ELEMENT = /<Import\b[^>]*?\sProject\s*=\s*(?:"([^"]*)"|'([^']*)')/gi;
const GLOBAL_JSON_RUNNER = /"test"\s*:\s*\{[^{}]*?"runner"\s*:\s*"([^"]*)"/i;

/** File texts by path. */
type FileCache = Map<string, Promise<string | undefined>>;

/**
 * The imported MSBuild files and global.json read through each reader. Discovery uses one reader
 * object per pass, so the files above several projects are read once per pass and read again by the
 * next pass, which has a new reader.
 */
const fileCaches = new WeakMap<FsReader, FileCache>();

/**
 * Whether an MSBuild file imports the next file of the same name above it, the way MSBuild documents
 * it: `GetPathOfFileAbove('<name>', …)` or `GetDirectoryNameOfFileAbove(…, <name>)`.
 */
function importsFileAbove(text: string, name: string): boolean {
  const lower = name.toLowerCase();
  for (const m of text.replace(XML_COMMENT, '').matchAll(IMPORT_ELEMENT)) {
    const value = (m[1] ?? m[2]).toLowerCase();
    if (/getpathoffileabove|getdirectorynameoffileabove/.test(value) && value.includes(lower)) return true;
  }
  return false;
}

/**
 * Reads the facts of a project from its `.csproj`, the `Directory.Build.props`,
 * `Directory.Packages.props` and `Directory.Build.targets` MSBuild imports for it, and the nearest
 * `global.json`. Like MSBuild, only the nearest file of each name (at most MAX_LEVELS levels up)
 * applies; the next one above applies too only when that file imports it explicitly. Text-based:
 * MSBuild is not run, so conditions are not evaluated. Conditional elements of the imported files
 * are skipped (they usually target some projects only, e.g. `'$(IsTestProject)' == 'true'`); those
 * of the csproj are kept (they usually select a target framework). Properties of the csproj override
 * those of the props files, and those of the targets files override both. The imported files are
 * cached per `fs` object (see `fileCaches`); the csproj itself is always read.
 */
export async function readProjectFacts(csproj: string, fs: FsReader): Promise<ProjectFacts> {
  const dirs: string[] = [];
  for (let dir = path.dirname(path.resolve(csproj)); dirs.length < MAX_LEVELS; dir = path.dirname(dir)) {
    dirs.push(dir);
    if (path.dirname(dir) === dir) break;
  }
  let cache = fileCaches.get(fs);
  if (cache === undefined) {
    cache = new Map();
    fileCaches.set(fs, cache);
  }
  const readText = (file: string): Promise<string | undefined> => {
    let text = cache.get(file);
    if (text === undefined) {
      text = fs.readText(file);
      cache.set(file, text);
    }
    return text;
  };
  /** The files of `name` that apply, from the outermost to the nearest. */
  const applying = async (name: string, chained: boolean): Promise<string[]> => {
    const found: string[] = [];
    for (const dir of dirs) {
      const text = await readText(path.join(dir, name));
      if (text === undefined) continue;
      found.push(text);
      if (!chained || !importsFileAbove(text, name)) break;
    }
    return found.reverse();
  };
  const [projectText, props, targets, globalJsons] = await Promise.all([
    fs.readText(csproj),
    Promise.all(PROPS_FILES.map(name => applying(name, true))),
    Promise.all(TARGETS_FILES.map(name => applying(name, true))),
    applying('global.json', false),
  ]);

  const imported = (texts: readonly string[]) => texts.map(t => t.replace(XML_COMMENT, '').replace(CONDITIONAL_ELEMENT, ''));
  const project = (projectText ?? '').replace(XML_COMMENT, '');
  // From the lowest precedence to the highest.
  const documents = [...imported(props.flat()), project, ...imported(targets.flat())];

  const properties = new Map<string, string>();
  const packages = new Set<string>();
  for (const doc of documents) {
    for (const [, name, value] of doc.matchAll(SIMPLE_ELEMENT)) properties.set(name.toLowerCase(), value.trim());
    for (const m of doc.matchAll(PACKAGE_REFERENCE)) {
      for (const name of (m[1] ?? m[2]).split(';')) {
        const n = name.trim().toLowerCase();
        if (n !== '' && !n.includes('$(')) packages.add(n);
      }
    }
  }
  const valueOf = (name: string) => properties.get(name)?.toLowerCase();
  const isTrue = (name: string) => valueOf(name) === 'true';

  const sdks: string[] = [];
  const sdkMatch = PROJECT_SDK.exec(project);
  if (sdkMatch !== null) sdks.push(...(sdkMatch[1] ?? sdkMatch[2]).split(';'));
  for (const m of project.matchAll(SDK_ELEMENT)) sdks.push(m[1] ?? m[2]);
  const sdkNames = sdks.map(s => s.split('/')[0].trim()).filter(s => s !== '');
  const usesMSTestSdk = sdkNames.some(s => s.toLowerCase() === 'mstest.sdk');

  const globalJson = globalJsons[0];
  const runner = globalJson === undefined ? undefined : GLOBAL_JSON_RUNNER.exec(globalJson)?.[1];

  const usesMtp =
    (usesMSTestSdk && !isTrue('usevstest')) ||
    MTP_RUNNER_PROPERTIES.some(isTrue) ||
    packages.has('tunit') ||
    runner?.toLowerCase() === 'microsoft.testing.platform';

  const frameworks = properties.get('targetframeworks') ?? properties.get('targetframework') ?? '';
  const framework = frameworkOf(packages, usesMSTestSdk);
  const names = [...packages];
  // On Microsoft.Testing.Platform a test project is a test application. Framework packages alone do not
  // make one (helper libraries reference NUnit, MSTest.TestFramework or xunit.v3.assert, and the
  // runner is often selected for a whole repository), so only what produces the executable counts.
  const isTestApplication =
    valueOf('outputtype') !== 'library' &&
    (usesMSTestSdk ||
      packages.has('tunit') ||
      (usesMtp && names.some(n => /^xunit\.v3(?:\.core)?(?:\.mtp-[\w.-]+)?$/.test(n))) ||
      (isTrue('enablenunitrunner') && packages.has('nunit') && packages.has('nunit3testadapter')) ||
      (isTrue('enablemstestrunner') && (packages.has('mstest') || packages.has('mstest.testadapter'))));
  const declaresTest = packages.has('microsoft.net.test.sdk') || isTrue('istestproject') || isTestApplication;
  return {
    isTest: valueOf('istestproject') !== 'false' && declaresTest,
    usesMtp,
    packages,
    sdk: sdkNames[0] ?? '',
    targetFrameworks: frameworks.split(';').map(f => f.trim()).filter(f => f !== '' && !f.includes('$(')),
    framework,
  };
}

function frameworkOf(packages: ReadonlySet<string>, usesMSTestSdk: boolean): DotnetTestFramework | undefined {
  const names = [...packages];
  if (packages.has('tunit')) return 'tunit';
  if (usesMSTestSdk || names.some(n => n === 'mstest' || n.startsWith('mstest.'))) return 'mstest';
  if (packages.has('nunit')) return 'nunit';
  if (names.some(n => n === 'xunit.v3' || n.startsWith('xunit.v3.'))) return 'xunit3';
  if (packages.has('xunit') || packages.has('xunit.core')) return 'xunit';
  return undefined;
}

/** A test class: its qualified name, and whether it or a class it is nested in is generic. */
export interface TestType {
  name: string;
  generic: boolean;
}

/** Adds a test class to those found. Of two that have the same name, one can be generic: the filter has to select the tests of both. */
function addTestType(found: Map<string, TestType>, { name, generic }: TestType): void {
  found.set(name, { name, generic: generic || found.get(name)?.generic === true });
}

/** Whether the character ends a line of C#; the end of the source ('') does too. */
const isLineEnd = (c: string): boolean => '\n\r\u0085\u2028\u2029'.includes(c);

/** Where the line that `at` is on ends. */
function lineEnd(source: string, at: number): number {
  let end = at;
  while (!isLineEnd(source.charAt(end))) end++;
  return end;
}

/** How many times the character at `at` is there in a row. */
function runLength(source: string, at: number): number {
  let end = at + 1;
  while (source[end] === source[at]) end++;
  return end - at;
}

const ASCII_NAME_CHARACTER = /[0-9A-Za-z_]/;
/** The Unicode categories that the C# specification allows in a name. */
const NAME_CHARACTER = /[\p{L}\p{Nl}\p{Nd}\p{Mn}\p{Mc}\p{Pc}\p{Cf}]/u;
const isNameCharacter = (c: string): boolean => (c < '\u0080' ? ASCII_NAME_CHARACTER : NAME_CHARACTER).test(c);

const unescaped = (name: string): string =>
  name.replace(/\\(?:u|U0000)([0-9A-Fa-f]{4})/g, (_escape, code: string) => String.fromCharCode(parseInt(code, 16)));

/** The length of the character of a name (or of a number) at `at`, which can be an escape such as `\u0041`; 0 when none is there. */
function nameCharacterLength(source: string, at: number): number {
  const c = source.charAt(at);
  if (c !== '\\') return isNameCharacter(c) ? 1 : 0;
  const escape = /^\\(?:u|U0000)[0-9A-Fa-f]{4}/.exec(source.slice(at, at + 10))?.[0] ?? '';
  return isNameCharacter(unescaped(escape)) ? escape.length : 0;
}

/** The word of the directive that a line has, as `if` or `region`; '' when it has none. */
const directiveIn = (line: string): string => /^[ \t]*#[ \t]*([a-z]+)/.exec(line)?.[1] ?? '';

const CONDITIONS = new Set(['if', 'elif', 'else', 'endif']);

/** An `#if` or `#elif` that is never met, whatever symbols are defined. */
const NEVER_MET = /^#[ \t]*(?:if|elif)[ \t(]+false[ \t)]*(?:\/\/.*)?$/;

/** Where the text that such a condition leaves out ends: at the line of its `#elif`, `#else` or `#endif`. */
function leftOutEnd(source: string, from: number): number {
  let nested = 0;
  for (let at = from; at < source.length; at = lineEnd(source, at) + 1) {
    const word = directiveIn(source.slice(at, lineEnd(source, at)));
    if (nested === 0 && (word === 'elif' || word === 'else' || word === 'endif')) return at;
    if (word === 'if') nested++;
    else if (word === 'endif') nested--;
  }
  return source.length;
}

/** A piece of C# code: a name, a keyword or a number (`word`), a character of punctuation (`mark`), or the word of a condition (`directive`). */
interface Token {
  kind: 'word' | 'mark' | 'directive';
  text: string;
  /** Of a word: it can be a keyword, as it is written without an `@` and without escapes. */
  plain: boolean;
}

interface StringLiteral {
  /** It is between three quotes or more, as many on each side. */
  raw: boolean;
  /** It has no escapes, and two quotes in it are one. */
  verbatim: boolean;
  quotes: number;
  /** How many braces open a hole in it; 0 when it has no holes. */
  braces: number;
}

const OPENING = '([{';
const CLOSING = ')]}';

/**
 * The tokens of a C# source, one at a time. Comments, strings with the code in their holes, characters,
 * the text that an `#if false` leaves out and the directives that are no conditions are passed over.
 */
class CSharpTokens {
  private at = 0;
  /** The strings whose hole is being read, the innermost last, and the brackets that are open in each hole. */
  private readonly holes: Array<{ literal: StringLiteral; brackets: number }> = [];

  constructor(private readonly source: string) {}

  next(): Token | undefined {
    while (this.at < this.source.length) {
      const c = this.source[this.at];
      const after = this.source[this.at + 1];
      if (c === '"' || c === '$' || c === '@') this.passString();
      else if (c === "'") this.passCharacter();
      else if (c === '/' && after === '/') this.at = lineEnd(this.source, this.at);
      else if (c === '/' && after === '*') this.passTo('*/', this.at + 2, 2);
      else if (this.holes.length > 0) this.passInHole(c);
      else {
        const token = this.token(c);
        if (token !== undefined) return token;
      }
    }
    return undefined;
  }

  private passTo(end: string, from: number, length: number): void {
    const found = this.source.indexOf(end, from);
    this.at = found < 0 ? this.source.length : found + length;
  }

  /** A character that is not closed ends with its line. */
  private passCharacter(): void {
    do this.at += this.source[this.at] === '\\' ? 2 : 1;
    while (this.source[this.at] !== "'" && !isLineEnd(this.source.charAt(this.at)));
    if (this.source[this.at] === "'") this.at++;
  }

  /** Passes over the `$` and `@` that are here and, when they are those of a string, over the string. */
  private passString(): void {
    const start = this.at;
    while (this.source[this.at] === '$' || this.source[this.at] === '@') this.at++;
    if (this.source[this.at] !== '"') return;
    const prefix = this.source.slice(start, this.at);
    const verbatim = prefix.includes('@');
    const quotes = runLength(this.source, this.at);
    const raw = quotes >= 3 && !verbatim; // `@"""` opens a verbatim string that begins with a quote
    this.at += raw ? quotes : 1;
    this.passText({ raw, verbatim, quotes, braces: prefix.replace(/@/g, '').length });
  }

  /** Passes over the text of a string: up to its end or, when a hole comes first, up to the code in it. */
  private passText(literal: StringLiteral): void {
    const { raw, verbatim, quotes, braces } = literal;
    const oneLine = !raw && !verbatim;
    while (this.at < this.source.length) {
      const c = this.source[this.at];
      if (oneLine && isLineEnd(c)) return; // not closed: it ends with its line
      const run = c === '"' || c === '{' ? runLength(this.source, this.at) : 1;
      this.at += oneLine && c === '\\' ? 2 : run;
      if (c === '"' && (raw ? run >= quotes : run % 2 === 1)) return;
      if (c === '{' && braces > 0 && (raw ? run >= braces : run % 2 === 1)) {
        this.holes.push({ literal, brackets: 0 });
        return;
      }
    }
  }

  /** Passes over a character of the code in a hole; when it closes the hole, over the text after it too. */
  private passInHole(c: string): void {
    const hole = this.holes[this.holes.length - 1];
    if (hole.brackets === 0 && c === '}') {
      this.holes.pop();
      this.at++; // the other braces of a raw string are like text
      this.passText(hole.literal);
    } else if (hole.brackets === 0 && c === ':') {
      this.passTo('}', this.at, 0); // a format is text, not code
    } else {
      if (OPENING.includes(c)) hole.brackets++;
      else if (hole.brackets > 0 && CLOSING.includes(c)) hole.brackets--;
      this.at++;
    }
  }

  private token(c: string): Token | undefined {
    if (c === '#') return this.directive();
    if (nameCharacterLength(this.source, this.at) > 0) return this.word();
    this.at++;
    // The punctuation of C# is all in ASCII, but not its blanks.
    return c > ' ' && c <= '~' ? { kind: 'mark', text: c, plain: true } : undefined;
  }

  private directive(): Token | undefined {
    const end = lineEnd(this.source, this.at);
    const line = this.source.slice(this.at, end);
    const text = directiveIn(line);
    this.at = NEVER_MET.test(line) ? leftOutEnd(this.source, end) : end;
    return CONDITIONS.has(text) ? { kind: 'directive', text, plain: true } : undefined;
  }

  /** Reads a word, without the invisible characters that can be in one; nothing when it has no others. */
  private word(): Token | undefined {
    const start = this.at;
    let length = nameCharacterLength(this.source, start);
    while (length > 0) {
      this.at += length;
      length = nameCharacterLength(this.source, this.at);
    }
    const written = this.source.slice(start, this.at);
    const text = unescaped(written).replace(/\p{Cf}/gu, '');
    return text === '' ? undefined : { kind: 'word', text, plain: this.source[start - 1] !== '@' && !written.includes('\\') };
  }
}

/** A test attribute of xUnit, NUnit, MSTest or TUnit, or one made after them, as `SkippableFact`: they are named alike. */
const TEST_ATTRIBUTE = /(?:Fact|Theory|Test|TestCase|TestCaseSource|TestMethod)(?:Attribute)?$/;
const INHERITS_TESTS = /^InheritsTests(?:Attribute)?$/;

/** A type declared in a C# source, by all of its parts. */
interface DeclaredType {
  abstract: boolean;
  /** Its own body has a test attribute. */
  tested: boolean;
  /** It inherits tests, or seems to. */
  inherits: boolean;
}

/** A namespace, a type, or a block in one. */
interface Scope {
  outer: Scope | undefined;
  /** The full name of the namespace or type. */
  name: string;
  /** The innermost type; undefined outside types. */
  type: DeclaredType | undefined;
}

/** What was read of a declaration, up to its `{` or `;`. */
interface Head {
  /** What it declares: a `namespace`, another name for a type (`using`), or a type (`class`, `struct`, `interface`, `record`). */
  keyword: string;
  /** What is being read of it: `start` until it is known what it declares. */
  part: 'start' | 'name' | 'parameters' | 'base' | 'rest';
  name: string;
  /** How many type parameters it has. */
  arity: number;
  /** The simple name of its base class, or of the type that gets another name. */
  base: string;
  abstract: boolean;
  static: boolean;
  /** It has the attribute with which TUnit runs the tests of the base class too. */
  inheritsTests: boolean;
}

/** Where the reading is. */
interface State {
  scope: Scope;
  head: Head;
  /** A declaration can start here, and so a `[` can open an attribute section. */
  fresh: boolean;
  /** The last token is the word `switch`: a `{` opens the arms of an expression, which begin with patterns. */
  afterSwitch: boolean;
  /** The name of the attribute being read; undefined outside an attribute section. */
  attribute: string | undefined;
  /** How many brackets are open in the attribute section or in the head, and how many `<` outside them. */
  brackets: number;
  angles: number;
}

const DECLARATIONS = new Set(['namespace', 'using', 'class', 'struct', 'interface', 'record']);
const newHead = (): Head =>
  ({ keyword: '', part: 'start', name: '', arity: 0, base: '', abstract: false, static: false, inheritsTests: false });
const copyOf = (state: State): State => ({ ...state, head: { ...state.head } });

/** No real name is longer. Without a limit the names of nested types would add up to the square of the size of a file. */
const MAX_NAME_LENGTH = 1_000;
const joined = (outer: string, mark: '.' | '+', name: string): string => {
  if (outer.length > MAX_NAME_LENGTH) return outer;
  return outer === '' ? name : `${outer}${mark}${name}`;
};

/**
 * Whether a class seems to inherit tests. Its base class can be in any file, so the names have to
 * tell. The base class is the first of the list, if that is not an interface: an interface has a name
 * like `IDisposable`, while `IOTests` is a class.
 */
function seemsToInheritTests({ keyword, name, base, static: isStatic }: Head): boolean {
  if ((keyword !== 'class' && keyword !== 'record') || isStatic || base === '' || /^I\p{Lu}(?!\p{Lu})/u.test(base)) return false;
  return /(?:Test|Spec)s?$/.test(name) || /(?:Test|Spec)s?(?:Base)?$/.test(base);
}

/** Reads the types of a C# source and which of them have tests, from its tokens. */
class CSharpReader {
  /** By their full names, with a backquote and the number of type parameters after the name of a generic one. */
  private readonly types = new Map<string, DeclaredType>();
  /** The names that a `using` gives to test attributes. */
  private readonly aliases = new Set<string>();
  /** Where each `#if` that is open was: its branches all start there, and what follows them goes on from the last one. */
  private readonly conditions: State[] = [];
  private state: State = {
    scope: { outer: undefined, name: '', type: undefined }, head: newHead(), fresh: true, afterSwitch: false, attribute: undefined, brackets: 0, angles: 0,
  };
  /** A test attribute was read, and not yet what tells that it is one. */
  private maybeTest = false;
  /** A test attribute is applied, in a type or not. */
  hasTestAttribute = false;

  constructor(source: string, private readonly framework?: DotnetTestFramework) {
    const tokens = new CSharpTokens(source);
    for (let token = tokens.next(); token !== undefined; token = tokens.next()) {
      if (this.maybeTest && this.state.attribute === undefined) this.placeTestAttribute(token);
      if (token.kind === 'directive') this.directive(token.text);
      else if (this.state.attribute !== undefined) this.inAttributes(token, this.state.attribute);
      else if (token.kind === 'word') this.word(token);
      else this.mark(token.text);
    }
    if (this.maybeTest) this.placeTestAttribute(undefined);
  }

  /** The classes whose tests run, in order of appearance, each name once. */
  testTypes(): TestType[] {
    // An attribute that is in no class can be of any of them.
    const any = this.hasTestAttribute && ![...this.types.values()].some(t => t.tested);
    const found = new Map<string, TestType>();
    for (const [fullName, type] of this.types) {
      if (type.abstract || !(type.tested || type.inherits || any)) continue;
      const name = fullName.replace(/`[0-9]+/g, '');
      addTestType(found, { name, generic: name !== fullName });
    }
    return [...found.values()];
  }

  private directive(word: string): void {
    if (word === 'if') this.conditions.push(copyOf(this.state));
    else if (word === 'endif') this.conditions.pop();
    else if ((word === 'elif' || word === 'else') && this.conditions.length > 0) this.state = copyOf(this.conditions[this.conditions.length - 1]);
  }

  /** Reads on in an attribute section. The name of an attribute is the last one before its arguments. */
  private inAttributes({ kind, text }: Token, attribute: string): void {
    const { state } = this;
    if (kind === 'word') {
      if (state.brackets === 0 && state.angles === 0) state.attribute = text;
      return;
    }
    const ends = text === ']' && state.brackets === 0;
    if (ends || text === ',') {
      this.maybeTest ||= this.isTestAttribute(attribute);
      state.head.inheritsTests ||= INHERITS_TESTS.test(attribute);
    }
    if (ends) state.attribute = undefined;
    else this.bracket(text);
  }

  /**
   * Applies a test attribute to where the reading is. What follows an attribute section is a word, another
   * section or the `(` of a tuple. Before any other mark there was none, but an index or a list: `{ [Kind.Test] = 1 }`.
   */
  private placeTestAttribute(next: Token | undefined): void {
    this.maybeTest = false;
    if (next?.kind === 'mark' && next.text !== '[' && next.text !== '(') return;
    this.hasTestAttribute = true;
    if (this.state.scope.type !== undefined) this.state.scope.type.tested = true;
  }

  private isTestAttribute(name: string): boolean {
    return TEST_ATTRIBUTE.test(name) || this.aliases.has(name);
  }

  /** Counts the brackets. A `<` is one only outside the others, where nothing is compared. */
  private bracket(mark: string): void {
    const { state } = this;
    if (OPENING.includes(mark)) state.brackets++;
    else if (CLOSING.includes(mark)) state.brackets = Math.max(0, state.brackets - 1);
    else if (state.brackets === 0 && mark === '<') state.angles++;
    else if (state.brackets === 0 && mark === '>') state.angles--;
  }

  private word({ text, plain }: Token): void {
    const { state } = this;
    const { head } = state;
    const keyword = plain ? text : '';
    state.fresh = false;
    state.afterSwitch = keyword === 'switch';
    if (state.brackets > 0 || state.angles > 0) return;
    if (head.part === 'start') {
      if (keyword === 'abstract') head.abstract = true;
      else if (keyword === 'static') head.static = true;
      else if (DECLARATIONS.has(keyword)) {
        head.keyword = keyword;
        head.part = 'name';
      }
    } else if (head.part === 'name') this.name(text, keyword);
    else if (keyword === 'where') head.part = 'rest';
    else if (head.part === 'base') head.base = text;
  }

  private name(text: string, keyword: string): void {
    const { head } = this.state;
    if (head.keyword === 'namespace') head.name = joined(head.name, '.', text);
    else if (head.keyword === 'record' && (keyword === 'class' || keyword === 'struct')) head.keyword = keyword;
    else if (keyword === 'where') this.state.head = newHead(); // `where T : class where …` declares no class
    else {
      head.name = text;
      head.part = 'parameters';
    }
  }

  private mark(mark: string): void {
    const { state } = this;
    const { head } = state;
    if (mark === '[' && state.fresh) {
      state.attribute = '';
      return;
    }
    const opensArms = mark === '{' && state.afterSwitch;
    state.fresh = state.afterSwitch = false;
    if (state.brackets === 0 && (mark === '{' || mark === '}' || mark === ';')) this.boundary(mark, !opensArms);
    else if (head.part === 'name') {
      if (mark !== '.' || head.keyword !== 'namespace') state.head = newHead(); // the word was no keyword, or a constraint
    } else if (head.part !== 'start') this.inHead(mark);
  }

  /** Reads on in the head of a type or of a `using`, after its name. */
  private inHead(mark: string): void {
    const { state } = this;
    const { head } = state;
    const outside = state.brackets === 0 && state.angles === 0;
    if (head.part === 'parameters') {
      if (outside && mark === '<') head.arity = 1;
      else if (state.brackets === 0 && mark === ',') head.arity++;
      else if (outside && (mark === ':' || mark === '=')) head.part = 'base';
    } else if (head.part === 'base' && outside && mark === ',') head.part = 'rest';
    this.bracket(mark);
  }

  /** A `{`, a `}` or a `;`: what was read ends, and another declaration can start if it is `fresh`. */
  private boundary(mark: string, fresh: boolean): void {
    const { state } = this;
    if (mark === '{') state.scope = this.opened();
    else if (mark === '}') state.scope = state.scope.outer ?? state.scope;
    else this.ended();
    state.head = newHead();
    state.fresh = fresh;
    state.angles = 0;
  }

  /** The scope that a `{` opens. */
  private opened(): Scope {
    const { scope: outer, head } = this.state;
    if (head.name === '' || head.keyword === 'using') return { ...outer, outer };
    if (head.keyword === 'namespace') return { outer, name: joined(outer.name, '.', head.name), type: undefined };
    return this.declared();
  }

  /** What a `;` ends can be a namespace that goes on to the end of the file, another name for a type, or a type without a body. */
  private ended(): void {
    const { state } = this;
    const { head } = state;
    if (head.name === '') return;
    if (head.keyword === 'namespace') state.scope = { outer: undefined, name: head.name, type: undefined };
    else if (head.keyword !== 'using') this.declared();
    else if (this.isTestAttribute(head.base)) this.aliases.add(head.name);
  }

  /** The scope of the type that was read, which can be another part of one that was there. */
  private declared(): Scope {
    const { scope: outer, head } = this.state;
    const name = joined(outer.name, outer.type === undefined ? '.' : '+', head.arity > 0 ? `${head.name}\`${head.arity}` : head.name);
    const type = this.types.get(name) ?? { abstract: false, tested: false, inherits: false };
    type.abstract ||= head.abstract;
    type.inherits ||= this.framework === 'tunit' ? head.inheritsTests : seemsToInheritTests(head);
    this.types.set(name, type);
    return { outer, name, type };
  }
}

/** Whether the source applies a test attribute of xUnit, NUnit, MSTest or TUnit (comments and strings excluded). */
export function hasTestAttributes(source: string): boolean {
  return new CSharpReader(source).hasTestAttribute;
}

/**
 * The test classes declared in a C# source, in order of appearance, each once: `Namespace.Class`,
 * with nested classes as `Namespace.Outer+Inner` (the form test names use) and without type
 * parameters. A test class has a test attribute in its own body, or seems to inherit its tests from its
 * base class; an abstract one is left out, as its tests run with the classes that derive from it. When no
 * attribute could be placed in a class, every class of a file that has one is returned.
 *
 * With TUnit as the `framework`, a class inherits tests only when it has the attribute `[InheritsTests]`.
 */
export function testTypesIn(source: string, framework?: DotnetTestFramework): TestType[] {
  return new CSharpReader(source, framework).testTypes();
}

/** The qualified names of the test classes declared in a C# source; see `testTypesIn`. */
export function testClassesIn(source: string, framework?: DotnetTestFramework): string[] {
  return testTypesIn(source, framework).map(t => t.name);
}

/** The hint of a partial run whose files declare no test class, or only abstract ones. */
export const NO_TEST_CLASSES_HINT =
  'The selected files have no test class to run. The tests of an abstract class run with the classes that derive from it: run the files of those classes.';

const BUILD_OUTPUT = new Set(['bin', 'obj']);

/** Whether `file` is a `.cs` file inside `projectDir`, outside `bin/` and `obj/`, that applies test attributes or has a class that inherits tests. */
export async function isTestSourceFile(projectDir: string, file: string, fs: FsReader, framework?: DotnetTestFramework): Promise<boolean> {
  if (!file.toLowerCase().endsWith('.cs')) return false;
  const rel = relativeWithin(projectDir, file);
  if (!rel) return false;
  if (rel.split(/[\\/]/).slice(0, -1).some(s => BUILD_OUTPUT.has(s.toLowerCase()))) return false;
  const text = await fs.readText(file);
  if (text === undefined) return false;
  const reader = new CSharpReader(text, framework);
  return reader.hasTestAttribute || reader.testTypes().length > 0;
}

/** The test classes of the `.cs` files and of the `.cs` files under the folders of a partial target, each once. */
export async function testTypesOf(
  paths: readonly string[], exclude: readonly string[], fs: FsReader, framework?: DotnetTestFramework,
): Promise<TestType[]> {
  const files: string[] = [];
  for (const p of paths) {
    if (p.toLowerCase().endsWith('.cs')) files.push(p);
    else files.push(...(await fs.find(p, ['**/*.cs'], ['**/bin/**', '**/obj/**', ...exclude])));
  }
  const types = new Map<string, TestType>();
  for (const file of new Set(files)) {
    const text = await fs.readText(file);
    if (text === undefined) continue;
    for (const type of testTypesIn(text, framework)) addTestType(types, type);
  }
  return [...types.values()];
}

/**
 * A VSTest filter expression that selects the tests of these classes: `FullyQualifiedName~<Class>.`
 * joined by `|`. The trailing dot keeps `~` (contains) from also matching classes whose name starts
 * the same; it is left out for generic classes, whose test names read `Ns.G<Int32>.Method`.
 */
export function fullyQualifiedNameFilter(types: readonly TestType[]): string {
  return types.map(t => `FullyQualifiedName~${t.name}${t.generic ? '' : '.'}`).join('|');
}

const SLN_PROJECT = /^\s*Project\("[^"]*"\)\s*=\s*"[^"]*"\s*,\s*"([^"]*)"/gm;
const SLNX_PROJECT = /<Project\b[^>]*?\sPath\s*=\s*(?:"([^"]*)"|'([^']*)')/g;

/** The absolute paths of the C# projects a `.sln` or `.slnx` lists, in the order listed. */
export function projectsInSolution(slnText: string, slnPath: string): string[] {
  const relative = slnPath.toLowerCase().endsWith('.slnx') || slnText.trimStart().startsWith('<')
    ? [...slnText.replace(XML_COMMENT, '').matchAll(SLNX_PROJECT)].map(m => m[1] ?? m[2])
    : [...slnText.matchAll(SLN_PROJECT)].map(m => m[1]);
  const dir = path.dirname(slnPath);
  return relative
    .filter(p => p.toLowerCase().endsWith('.csproj'))
    .map(p => path.resolve(dir, p.replace(/[\\/]/g, path.sep)));
}
