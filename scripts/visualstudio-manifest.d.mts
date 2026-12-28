/** Types for scripts/visualstudio-manifest.mjs, so TypeScript tests can import it. */
export interface PackageManifest {
  id?: string;
  version?: string;
  publisher?: string;
  displayName?: string;
  description?: string;
  license?: string;
  icon?: string;
  previewImage?: string;
  targets: { id?: string; version?: string; architectures: string[] }[];
  assets: { type?: string; path?: string }[];
}
export function readManifest(xml: string): PackageManifest;
export function withVersion(xml: string, version: string): string;
