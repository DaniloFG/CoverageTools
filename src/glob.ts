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

/** What a step takes from a path, and where it goes on. */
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
  /** Takes nothing: goes on at another step, or (`either`) there and at the next one. */
  | { kind: 'goTo' | 'either'; to: number }
  | { kind: 'end' };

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

/** Adds the steps of a glob, and an `end`, to `steps`. */
function read(glob: string, steps: Step[]): void {
  const starts = groupStarts(glob);
  /** Of each group around the current character: the step before its last alternative so far, and those out of the ones before. */
  const groups: Array<{ alternative: number; exits: number[] }> = [];
  let start = 0; // Of the glob or of the alternative, which is read as a glob of its own.
  for (let i = 0; i < glob.length; i++) {
    const c = glob[i];
    const group = groups.at(-1);
    if (c === '*') {
      let end = i + 1;
      while (glob[end] === '*') end++;
      const isLast = end === glob.length || (group !== undefined && (glob[end] === ',' || glob[end] === '}'));
      const isSegment = end - i > 1 && (i === start || glob[i - 1] === '/') && (isLast || glob[end] === '/');
      if (!isSegment) {
        steps.push({ kind: 'name' });
      } else if (!isLast) {
        steps.push({ kind: 'folders' });
        end++; // The slash belongs to it.
      } else {
        // The slash before it, if there is one that no `folders` took.
        if (steps.at(-1)?.kind === 'character') steps[steps.length - 1] = { kind: 'below' };
        steps.push({ kind: 'rest' });
      }
      i = end - 1;
    } else if (c === '?') {
      steps.push({ kind: 'any' });
    } else if (c === '{' && starts[i]) {
      groups.push({ alternative: steps.length, exits: [] });
      steps.push({ kind: 'either', to: 0 });
      start = i + 1;
    } else if (c === ',' && group !== undefined) {
      group.exits.push(steps.length);
      steps.push({ kind: 'goTo', to: 0 });
      steps[group.alternative] = { kind: 'either', to: steps.length };
      group.alternative = steps.length;
      steps.push({ kind: 'either', to: 0 });
      start = i + 1;
    } else if (c === '}' && group !== undefined) {
      groups.pop();
      steps[group.alternative] = { kind: 'goTo', to: group.alternative + 1 };
      for (const exit of group.exits) steps[exit] = { kind: 'goTo', to: steps.length };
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
 * How many steps are followed together. A position says how far each glob has come, so hundreds of
 * globs have far more of them than there is room for: they are followed in groups.
 */
const MAX_TOGETHER = 512;

/**
 * How much is kept of a group, in words of bits and links: what the usual globs need. Globs can be made
 * to need any number of positions: beyond the limit, they are worked out each time.
 */
const MAX_KEPT = 1 << 14;

/** Globs that are followed together. */
class Group {
  /** The class of a character, by its code: those that no step names lead to the same places, so they are one, 0. */
  private readonly classOf: number[] = [];
  private classes = 1;
  /** By class, the steps that one of its characters takes to the next one, and those that stay where they are. */
  private readonly moves: Array<{ on: Bits; stay: Bits }> = [];
  private readonly folders: Bits;
  private readonly ends: Bits;
  /** The steps that also go on without a character, and where to: `first` and, unless it is 0, `second`. */
  private readonly passing: Bits;
  private readonly first: Int32Array;
  private readonly second: Int32Array;
  /** Those of them that do nothing else. */
  private readonly jumps: Bits;
  /** By the hash of their steps. */
  private readonly kept = new Map<number, Position[]>();
  private room = MAX_KEPT;
  private readonly start: Position;
  /** For what is not kept: the position a path is at, and the one it comes to. */
  private readonly loose: readonly Position[];

  constructor(private readonly steps: readonly Step[], starts: ReadonlySet<number>) {
    this.classOf[SLASH] = this.classes++;
    for (const step of steps) if (step.kind === 'character') this.classOf[step.code] ??= this.classes++;
    this.folders = bitsOf(steps, ({ kind }) => kind === 'folders');
    this.ends = bitsOf(steps, ({ kind }) => kind === 'end');
    this.passing = bitsOf(steps, ({ kind }) => kind !== 'character' && kind !== 'any' && kind !== 'end');
    this.first = Int32Array.from(steps, (step, at) => (step.kind === 'goTo' ? step.to : step.kind === 'below' ? at + 2 : at + 1));
    this.second = Int32Array.from(steps, step => (step.kind === 'either' ? step.to : 0));
    this.jumps = bitsOf(steps, ({ kind }) => kind === 'goTo' || kind === 'either');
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
    // Within a folder, `folders` stays without going on: that is for the start of the next one.
    if (code !== SLASH) for (let i = 0; i < on.length; i++) to.steps[i] |= from.steps[i] & this.folders[i];
    const next = this.keep(to);
    if (from.next !== undefined && next.next !== undefined) from.next[its] = next;
    return next;
  }

  /** Adds the steps reached from those of a position without a character. All of them come after the one that leads to them. */
  private pass(position: Position): Position {
    const { steps } = position;
    for (let i = 0; i < steps.length; i++) {
      for (let left = steps[i] & this.passing[i]; left !== 0; ) {
        const bit = left & -left;
        const at = i * 32 + 31 - Math.clz32(bit);
        const first = this.first[at];
        const second = this.second[at];
        steps[first >> 5] |= 1 << first;
        if (second !== 0) steps[second >> 5] |= 1 << second;
        left = steps[i] & this.passing[i] & -(bit << 1);
      }
      steps[i] &= ~this.jumps[i];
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
    let steps: Step[] = [];
    let starts = new Set<number>();
    for (const glob of new Set(globs)) {
      if (steps.length >= MAX_TOGETHER) {
        this.groups.push(new Group(steps, starts));
        steps = [];
        starts = new Set();
      }
      starts.add(steps.length);
      read(glob.replace(/\\/g, '/'), steps);
    }
    if (starts.size > 0) this.groups.push(new Group(steps, starts));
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
