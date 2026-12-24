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
  /** `**` and a slash: any number of folders, at the start of one. The next step is that inside a folder. */
  | { kind: 'folders' | 'inFolder' }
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
        steps.push({ kind: 'folders' }, { kind: 'inFolder' });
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

/** The steps a path can be at, in ascending order. */
interface Position {
  readonly steps: readonly number[];
  readonly isEnd: boolean;
  readonly isKept: boolean;
  /** The kept positions its characters lead to, by the class of the character, as far as they are known. */
  readonly next: Position[];
}

/**
 * How many steps and links are kept of a set of globs, many times what the usual ones need. Globs can
 * be made to need any number: beyond the limit, positions are worked out each time.
 */
const MAX_KEPT = 1 << 16;

/** Several globs asked as one, for the paths of a whole search or of every file event. */
export class GlobSet {
  private readonly steps: Step[] = [];
  /** The class of a character, by its code: those that no step names lead to the same places, so they are one, 0. */
  private readonly classOf: number[] = [];
  private classes = 1;
  private readonly kept = new Map<string, Position>();
  private room = MAX_KEPT;
  private readonly start: Position;

  constructor(globs: readonly string[]) {
    const starts: number[] = [];
    for (const glob of new Set(globs)) {
      starts.push(this.steps.length);
      read(glob.replace(/\\/g, '/'), this.steps);
    }
    this.classOf[SLASH] = this.classes++;
    for (const step of this.steps) if (step.kind === 'character') this.classOf[step.code] ??= this.classes++;
    this.start = this.reach(starts);
  }

  /** How many positions are kept (for tests). */
  get size(): number {
    return this.kept.size;
  }

  /** Whether a path with forward slashes matches one of the globs. */
  test(path: string): boolean {
    let at = this.start;
    for (let i = 0; i < path.length; i++) {
      const code = path.charCodeAt(i);
      at = at.next[this.classOf[code] ?? 0] ?? this.follow(at, code);
      if (at.steps.length === 0) return false;
    }
    return at.isEnd;
  }

  private follow(from: Position, code: number): Position {
    const taken: number[] = [];
    for (const at of from.steps) {
      const step = this.steps[at];
      switch (step.kind) {
        case 'character':
          if (step.code === code) taken.push(at + 1);
          break;
        case 'any':
          if (code !== SLASH) taken.push(at + 1);
          break;
        case 'below':
          if (code === SLASH) taken.push(at + 1);
          break;
        case 'name':
          if (code !== SLASH) taken.push(at);
          break;
        case 'rest':
          taken.push(at);
          break;
        case 'folders':
          taken.push(code === SLASH ? at : at + 1);
          break;
        case 'inFolder':
          taken.push(code === SLASH ? at - 1 : at);
          break;
      }
    }
    const next = this.reach(taken);
    if (next.isKept) from.next[this.classOf[code] ?? 0] = next;
    return next;
  }

  /** The position of the steps `pending` and of those reached from them without a character. */
  private reach(pending: number[]): Position {
    const reached = new Set<number>();
    while (pending.length > 0) {
      const at = pending.pop()!;
      if (reached.has(at)) continue;
      reached.add(at);
      const step = this.steps[at];
      if (step.kind === 'name' || step.kind === 'rest') pending.push(at + 1);
      else if (step.kind === 'folders' || step.kind === 'below') pending.push(at + 2);
      else if (step.kind === 'goTo') pending.push(step.to);
      else if (step.kind === 'either') pending.push(at + 1, step.to);
    }
    const steps = [...reached].filter(at => !('to' in this.steps[at])).sort((a, b) => a - b);
    const key = steps.join();
    const known = this.kept.get(key);
    if (known !== undefined) return known;
    const position: Position = { steps, isEnd: steps.some(at => this.steps[at].kind === 'end'), isKept: this.room > 0, next: [] };
    if (position.isKept) {
      this.room -= steps.length + this.classes;
      this.kept.set(key, position);
    }
    return position;
  }
}

/** Compiled globs by their forward-slash spelling: the hot paths (file events, discovery) ask for the same few again and again. */
const compiled = new Map<string, GlobSet>();
/** Bounds the memo; user settings hold a handful of globs, so this is only reached by unusual input. */
const MAX_COMPILED = 512;

/** What matches a glob, compiled once per spelling. `test` keeps no state that shows, so one instance can be shared. */
export function compileGlob(glob: string): GlobSet {
  const key = glob.replace(/\\/g, '/');
  let set = compiled.get(key);
  if (set === undefined) {
    if (compiled.size >= MAX_COMPILED) compiled.clear();
    compiled.set(key, (set = new GlobSet([key])));
  }
  return set;
}

/** How many globs are compiled and kept (for tests). */
export function globCacheSize(): number {
  return compiled.size;
}

/** Whether `path` (either separator) matches one of `globs`. */
export function matchesAny(path: string, globs: readonly string[]): boolean {
  if (globs.length === 0) return false;
  const normalized = path.replace(/\\/g, '/');
  return globs.some(g => compileGlob(g).test(normalized));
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
