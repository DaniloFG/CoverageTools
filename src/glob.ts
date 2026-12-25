/**
 * Minimal glob matching (no dependency): `**` spans any number of path segments, `*` and `?` stay
 * within one segment, `{a,b}` matches either alternative. Paths are compared with forward slashes.
 *
 * The globs come from settings that a repository brings with it, so none may take long, however it
 * is made. A regular expression would: `*a*a*a*a*ab` keeps it busy for a quarter of a minute with one
 * name of 200 letters. So a glob is a list of steps, and what is followed along a path is the set of
 * steps it can be at, a `Position`. Each is worked out once and kept with those its characters lead
 * to, so that a path costs a look-up per character.
 */

/** What a step takes from a path. It goes on at the next one, and where its passages lead without taking anything. */
type Step =
  /** One character, by its code. */
  | { kind: 'character'; code: number }
  /** `?`: one character of a name. `*`: any number of them. */
  | { kind: 'any' | 'name' }
  /** `**` and a slash: any number of folders. It goes on at the start of each one. */
  | { kind: 'folders' }
  /** The slash of a `**` at the end, without which it is the folder itself. The next step is `rest`. */
  | { kind: 'below' }
  /** `**` at the end: whatever is left. */
  | { kind: 'rest' }
  /** Nothing: the start of a brace group, and the end of each alternative but the last. */
  | { kind: 'nothing' }
  | { kind: 'end' };

/** From a step to a later one. */
type Passage = readonly [from: number, to: number];

const SLASH = 47;

/** Whether a brace group begins at a character: at each opening brace that is closed. Every brace within a group is closed, too. */
function groupStarts(glob: string): boolean[] {
  const starts: boolean[] = [];
  const open: number[] = [];
  for (let i = 0; i < glob.length; i++) {
    if (glob[i] === '{') open.push(i);
    else if (glob[i] === '}' && open.length > 0) starts[open.pop()!] = true;
  }
  return starts;
}

/** Adds the steps of a glob, at most one for each character, and an `end`. */
function read(glob: string, steps: Step[], passages: Passage[]): void {
  const starts = groupStarts(glob);
  /** Of each group around the current character, its first step and the last one of each alternative before this one. */
  const groups: Array<{ first: number; exits: number[] }> = [];
  let start = 0; // Of the glob or of the alternative, which is read as a glob of its own.
  for (let i = 0; i < glob.length; i++) {
    const c = glob[i];
    const group = groups.at(-1);
    const at = steps.length;
    if (c === '*') {
      let end = i + 1;
      while (glob[end] === '*') end++;
      const isLast = end === glob.length || (group !== undefined && (glob[end] === ',' || glob[end] === '}'));
      const isSegment = end - i > 1 && (i === start || glob[i - 1] === '/') && (isLast || glob[end] === '/');
      passages.push([at, at + 1]);
      if (!isSegment) {
        steps.push({ kind: 'name' });
      } else if (!isLast) {
        steps.push({ kind: 'folders' });
        end++; // The slash belongs to it.
      } else {
        // The slash before it, if there is one that no `folders` took.
        if (steps.at(-1)?.kind === 'character') {
          steps[at - 1] = { kind: 'below' };
          passages.push([at - 1, at + 1]);
        }
        steps.push({ kind: 'rest' });
      }
      i = end - 1;
    } else if (c === '?') {
      steps.push({ kind: 'any' });
    } else if (c === '{' && starts[i]) {
      groups.push({ first: at, exits: [] });
      steps.push({ kind: 'nothing' });
      passages.push([at, at + 1]);
      start = i + 1;
    } else if (c === ',' && group !== undefined) {
      group.exits.push(at);
      steps.push({ kind: 'nothing' });
      passages.push([group.first, at + 1]);
      start = i + 1;
    } else if (c === '}' && group !== undefined) {
      groups.pop();
      for (const exit of group.exits) passages.push([exit, at]);
    } else {
      steps.push({ kind: 'character', code: c.charCodeAt(0) });
    }
  }
  steps.push({ kind: 'end' });
}

/** A bit for each step. */
type Bits = Int32Array;

function bitsOf(steps: readonly Step[], isSet: (step: Step, at: number) => boolean): Bits {
  const bits = new Int32Array((steps.length + 31) >> 5);
  steps.forEach((step, at) => { if (isSet(step, at)) bits[at >> 5] |= 1 << at; });
  return bits;
}

/** The steps a path can be at. */
interface Position {
  readonly steps: Bits;
  isEnd: boolean;
  isNowhere: boolean;
  /** The positions its characters lead to, by the class of the character, as far as they are known; undefined when this one is not kept. */
  readonly next?: Position[];
}

/**
 * How many characters of globs are followed together. A position says how far each glob has come, so
 * hundreds of globs have far more of them than there is room for: they are followed in groups.
 */
const MAX_TOGETHER = 512;

/**
 * How much is kept of a group, in words of bits and links: what the usual globs need. Globs can be made
 * to need any number of positions: beyond the limit, they are worked out each time.
 */
const MAX_KEPT = 1 << 14;

/** Globs that are followed together. */
class Group {
  private readonly steps: Step[] = [];
  /** The class of a character, by its code: those that no step names lead to the same places, so they are one, 0. */
  private readonly classOf: number[] = [];
  private classes = 1;
  /** By class, the steps that one of its characters takes to the next one, and those that stay where they are. */
  private readonly moves: Array<{ on: Bits; stay: Bits }> = [];
  private readonly folders: Bits;
  private readonly ends: Bits;
  /**
   * The passages, by the steps they are from. Those from a brace group to its alternatives, and from these to what
   * follows it, are taken together: four numbers say that from any of some steps, a word of bits and its place, they
   * lead to some others.
   */
  private readonly passages: Int32Array;
  /** By the hash of their steps. */
  private readonly kept = new Map<number, Position[]>();
  private room = MAX_KEPT;
  private readonly start: Position;
  /** For what is not kept: the position a path is at, and the one it comes to. */
  private readonly loose: readonly Position[];

  constructor(globs: readonly string[]) {
    const { steps } = this;
    const passages: Passage[] = [];
    const starts = new Set<number>();
    for (const glob of globs) {
      starts.add(steps.length);
      read(glob, steps, passages);
    }
    const together: number[] = [];
    for (const [from, to] of passages.sort(([a], [b]) => a - b)) {
      const last = together.length - 4;
      const isNext = together[last + 1] === from >> 5 && together[last + 3] === to >> 5;
      if (isNext && (together[last] === 1 << from || together[last + 2] === 1 << to)) {
        together[last] |= 1 << from;
        together[last + 2] |= 1 << to;
      } else {
        together.push(1 << from, from >> 5, 1 << to, to >> 5);
      }
    }
    this.passages = Int32Array.from(together);
    this.classOf[SLASH] = this.classes++;
    for (const step of steps) if (step.kind === 'character') this.classOf[step.code] ??= this.classes++;
    this.folders = bitsOf(steps, ({ kind }) => kind === 'folders');
    this.ends = bitsOf(steps, ({ kind }) => kind === 'end');
    this.loose = [bitsOf(steps, (_, at) => starts.has(at)), bitsOf(steps, () => false)].map(bits => ({ steps: bits, isEnd: false, isNowhere: false }));
    this.start = this.keep(this.pass(this.loose[0]));
  }

  get size(): number {
    return [...this.kept.values()].reduce((sum, same) => sum + same.length, 0);
  }

  test(path: string): boolean {
    let at = this.start;
    for (let i = 0; i < path.length; i++) {
      if (at.isNowhere) return false;
      const code = path.charCodeAt(i);
      at = at.next?.[this.classOf[code] ?? 0] ?? this.follow(at, code);
    }
    return at.isEnd;
  }

  private follow(from: Position, code: number): Position {
    const its = this.classOf[code] ?? 0;
    const { on, stay } = (this.moves[its] ??= {
      on: bitsOf(this.steps, step => (step.kind === 'character' ? step.code === code : step.kind === (code === SLASH ? 'below' : 'any'))),
      stay: bitsOf(this.steps, ({ kind }) => kind === 'rest' || kind === (code === SLASH ? 'folders' : 'name')),
    });
    const to = this.loose[from === this.loose[0] ? 1 : 0];
    let carry = 0;
    for (let i = 0; i < on.length; i++) {
      const left = from.steps[i] & on[i];
      to.steps[i] = (left << 1) | carry | (from.steps[i] & stay[i]);
      carry = left >>> 31;
    }
    this.pass(to);
    // Within a folder, `folders` stays without a passage: that is for the start of the next one.
    if (code !== SLASH) for (let i = 0; i < on.length; i++) to.steps[i] |= from.steps[i] & this.folders[i];
    const next = this.keep(to);
    if (from.next !== undefined && next.next !== undefined) from.next[its] = next;
    return next;
  }

  /** Adds the steps that the passages of a position lead to. They are later ones, so once through is enough. */
  private pass(position: Position): Position {
    const { passages } = this;
    const { steps } = position;
    for (let i = 0; i < passages.length; i += 4) {
      if ((steps[passages[i + 1]] & passages[i]) !== 0) steps[passages[i + 3]] |= passages[i + 2];
    }
    return position;
  }

  /** The position that is kept for the same steps, or this one: a copy of it is kept from now on when there is room. */
  private keep(position: Position): Position {
    const { steps } = position;
    let hash = 0;
    let any = 0;
    let ends = 0;
    for (let i = 0; i < steps.length; i++) {
      hash = (Math.imul(hash, 31) + steps[i]) | 0;
      any |= steps[i];
      ends |= steps[i] & this.ends[i];
    }
    const same = this.kept.get(hash) ?? [];
    for (const known of same) if (isSame(known.steps, steps)) return known;
    position.isNowhere = any === 0;
    position.isEnd = ends !== 0;
    if (this.room < 0) return position;
    this.room -= steps.length + this.classes;
    const kept: Position = { ...position, steps: steps.slice(), next: [] };
    if (same.push(kept) === 1) this.kept.set(hash, same);
    return kept;
  }
}

function isSame(a: Bits, b: Bits): boolean {
  for (let i = 0; i < a.length; i++) if (a[i] !== b[i]) return false;
  return true;
}

/** Several globs asked as one, for the paths of a whole search or of every file event. */
export class GlobSet {
  private readonly groups: Group[] = [];

  constructor(globs: readonly string[]) {
    let together: string[] = [];
    let length = 0;
    for (const glob of new Set(globs)) {
      if (length >= MAX_TOGETHER) {
        this.groups.push(new Group(together));
        together = [];
        length = 0;
      }
      together.push(glob.replace(/\\/g, '/'));
      length += glob.length + 1;
    }
    if (together.length > 0) this.groups.push(new Group(together));
  }

  /** How many positions are kept (for tests). */
  get size(): number {
    return this.groups.reduce((sum, group) => sum + group.size, 0);
  }

  /** Whether a path with forward slashes matches one of the globs. */
  test(path: string): boolean {
    for (const group of this.groups) if (group.test(path)) return true;
    return false;
  }
}

/** Compiled lists of globs, by their forward-slash spelling: the hot paths (file events, discovery) ask for the same few again and again. */
const compiled = new Map<string, GlobSet>();
/** Bounds the memo; there are a handful of lists, so this is only reached by unusual input. */
const MAX_COMPILED = 512;

/** What matches one of `globs`, compiled once per list. `test` keeps no state that shows, so one instance can be shared. */
export function compileGlobs(globs: readonly string[]): GlobSet {
  const spelled = globs.map(g => g.replace(/\\/g, '/'));
  const key = JSON.stringify(spelled);
  let set = compiled.get(key);
  if (set === undefined) {
    if (compiled.size >= MAX_COMPILED) compiled.clear();
    compiled.set(key, (set = new GlobSet(spelled)));
  }
  return set;
}

export function compileGlob(glob: string): GlobSet {
  return compileGlobs([glob]);
}

/** How many lists are compiled and kept (for tests). */
export function globCacheSize(): number {
  return compiled.size;
}

/** Whether `path` (either separator) matches one of `globs`. For many paths, ask `compileGlobs` once. */
export function matchesAny(path: string, globs: readonly string[]): boolean {
  return globs.length > 0 && compileGlobs(globs).test(path.replace(/\\/g, '/'));
}

/**
 * The most characters the globs of a setting can have in all: hundreds of globs. The settings come with
 * the repository, and what a path can be made to cost grows with the length of the globs.
 */
const MAX_CHARACTERS = 10_000;

/** The different globs of a setting: those that are used, as long as there is room, and the others. */
function byUse(globs: readonly string[]): { used: Set<string>; unused: string[] } {
  const used = new Set<string>();
  const unused: string[] = [];
  let room = MAX_CHARACTERS;
  for (const glob of new Set(globs)) {
    if (glob.length > room) {
      unused.push(glob);
    } else {
      used.add(glob);
      room -= glob.length;
    }
  }
  return { used, unused };
}

/** The globs of a setting without those there is no room for. */
export function usedGlobs(globs: readonly string[]): string[] {
  const { used } = byUse(globs);
  return globs.filter(g => used.has(g));
}

/** What to say of the globs of a setting there is no room for; undefined when there is for all. */
export function unusedGlobs(globs: readonly string[], setting: string): string | undefined {
  const { unused } = byUse(globs);
  if (unused.length === 0) return undefined;
  const shown = (unused[0].length > 40 ? `${unused[0].slice(0, 40)}…` : unused[0]).replace(/[\r\n]/g, ' ');
  const more = unused.length > 1 ? ` and ${(unused.length - 1).toLocaleString('en-US')} more` : '';
  return `Ignored "${shown}"${more} in ${setting}: the globs of a setting can have ${MAX_CHARACTERS.toLocaleString('en-US')} characters in all.`;
}

/** The most globs written out for a list with brace groups, which multiply them. Nobody lists so many. */
const MAX_PLAIN = 1_000;

/** The plain globs a glob with brace groups stands for (nested groups included), in order; undefined for more than `max`. */
export function expandBraces(glob: string, max = MAX_PLAIN): string[] | undefined {
  const starts = groupStarts(glob);
  /** Of each group around the current character: the texts before it, and those of its alternatives so far. */
  const groups: Array<{ before: string[]; done: string[] }> = [];
  let texts = [''];
  let copied = 0;
  for (let i = 0; i <= glob.length; i++) {
    const group = groups.at(-1);
    const opens = starts[i] === true;
    const ends = group !== undefined && (glob[i] === ',' || glob[i] === '}');
    if (!opens && !ends && i < glob.length) continue;
    const text = glob.slice(copied, i);
    texts = texts.map(t => t + text);
    copied = i + 1;
    if (opens) {
      groups.push({ before: texts, done: [] });
      texts = [''];
    } else if (ends) {
      const { before, done } = group;
      for (const t of texts) done.push(t);
      texts = [''];
      if (glob[i] === ',') continue;
      groups.pop();
      if (before.length * done.length > max) return undefined;
      texts = before.flatMap(b => done.map(t => b + t));
    }
  }
  return texts.length > max ? undefined : texts;
}

/**
 * `globs` as one glob with at most one brace group (VS Code's glob matcher does not nest them);
 * undefined for no globs. Those beyond `MAX_PLAIN` are left out: what a search with it finds is still
 * to be matched with the globs themselves.
 */
export function oneGlob(globs: readonly string[]): string | undefined {
  const flat = new Set<string>();
  for (const glob of globs) for (const plain of expandBraces(glob, MAX_PLAIN - flat.size) ?? []) flat.add(plain);
  if (flat.size === 0) return undefined;
  return flat.size === 1 ? [...flat][0] : `{${[...flat].join(',')}}`;
}
