import type { Files } from './fs';

/** A text as the files hold it: the list of its lines when it has more than one. */
export const textJson = (text: string): string | string[] => (text.includes('\n') ? text.split('\n') : text);

export const filesJson = (files: Files): Record<string, string | string[]> =>
  Object.fromEntries(Object.entries(files).map(([path, text]) => [path, textJson(text)]));
