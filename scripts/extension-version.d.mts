/** Types for scripts/extension-version.mjs, so TypeScript tests can import it. */
export function nextExtensionVersion(fileVersion: string, tags?: string[]): string;
export function isInHistoryOf(commit: string, tag: string): boolean;
