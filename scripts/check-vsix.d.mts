/** Types for scripts/check-vsix.mjs, so TypeScript tests can import it. */
export const MAX_PACKAGE_BYTES: number;
export function checkVsix(vsix: Buffer, expected: { version: string; publisher: string }): string[];
