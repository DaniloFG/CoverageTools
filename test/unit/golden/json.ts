/** The longest line written before a value is broken over several lines. */
const WIDTH = 140;

/** Characters an editor does not show, written as escapes so that a diff shows them. */
const INVISIBLE = /[\u007f-\u00a0\u00ad\u200b-\u200f\u2028-\u202f\u2060\ufeff]/g;

/** A list that is read across, such as a command line: written with as many items on each line as fit. */
export class Row {
  constructor(readonly items: readonly unknown[]) {}
}

const quote = (text: string): string =>
  JSON.stringify(text).replace(INVISIBLE, c => `\\u${c.charCodeAt(0).toString(16).padStart(4, '0')}`);

/** The members of a plain object in their own order, without the undefined ones. */
function members(value: object): Array<[string, unknown]> {
  const prototype: unknown = Object.getPrototypeOf(value);
  if (prototype !== Object.prototype && prototype !== null) throw new Error(`Only plain objects are written, not ${value.constructor.name}`);
  return Object.entries(value).filter(([, v]) => v !== undefined);
}

function compact(value: unknown): string {
  if (value === null || typeof value === 'boolean') return String(value);
  if (typeof value === 'string') return quote(value);
  if (typeof value === 'number') {
    if (!Number.isFinite(value)) throw new Error(`${value} has no JSON form`);
    return JSON.stringify(value);
  }
  if (value instanceof Row) return compact(value.items);
  if (Array.isArray(value)) return `[${value.map(compact).join(', ')}]`;
  if (typeof value !== 'object') throw new Error(`A ${typeof value} has no JSON form`);
  const entries = members(value);
  return entries.length === 0 ? '{}' : `{ ${entries.map(([k, v]) => `${quote(k)}: ${compact(v)}`).join(', ')} }`;
}

const isRow = (value: unknown): boolean => typeof value === 'number' || (Array.isArray(value) && value.every(v => typeof v === 'number'));

/** As many items on each line as fit. */
function filled(items: readonly string[], indent: string): string {
  const lines: string[] = [];
  let line = '';
  for (const item of items) {
    if (line === '') line = item;
    else if (indent.length + line.length + item.length + 3 <= WIDTH) line += `, ${item}`;
    else {
      lines.push(`${line},`);
      line = item;
    }
  }
  lines.push(line);
  return lines.map(l => indent + l).join('\n');
}

function pretty(value: unknown, indent: string, used: number): string {
  const line = compact(value);
  if (used + line.length <= WIDTH || typeof value !== 'object' || value === null) return line;
  const inner = `${indent}  `;
  if (value instanceof Row) return `[\n${filled(value.items.map(compact), inner)}\n${indent}]`;
  if (Array.isArray(value)) {
    const body = value.every(isRow) ? filled(value.map(compact), inner) : value.map(v => inner + pretty(v, inner, inner.length + 1)).join(',\n');
    return `[\n${body}\n${indent}]`;
  }
  const body = members(value).map(([k, v]) => {
    const key = `${inner}${quote(k)}: `;
    return key + pretty(v, inner, key.length + 1);
  });
  return `{\n${body.join(',\n')}\n${indent}}`;
}

/** The text of a reference file: members in the order they were added, one line per value that fits on one. */
export function toJson(value: unknown): string {
  return `${pretty(value, '', 0)}\n`;
}
