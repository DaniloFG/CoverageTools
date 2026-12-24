/** Types for scripts/visualstudio-c8.mjs, so TypeScript tests can import it. */
export interface LockedPackage {
  version?: string;
  dev?: boolean;
  optional?: boolean;
  dependencies?: Record<string, string>;
  optionalDependencies?: Record<string, string>;
  peerDependencies?: Record<string, string>;
  peerDependenciesMeta?: Record<string, { optional?: boolean }>;
}
/** What the script reads of package-lock.json: every package, by its folder. */
export interface Lock {
  packages: Record<string, LockedPackage>;
}
export function c8Packages(lock: Lock): string[];
export function copyC8(root: string, folder: string): { version: string; packages: number; files: number };
