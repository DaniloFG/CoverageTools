/** Types for scripts/visualstudio-zip.mjs, so TypeScript tests can import it. */
export interface ZipFile {
  name: string;
  size: number;
  compressedSize: number;
  read(): Buffer;
}
export function readZip(zip: Buffer): ZipFile[];
