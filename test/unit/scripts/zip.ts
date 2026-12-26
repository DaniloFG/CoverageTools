import { crc32, deflateRawSync } from 'node:zlib';

/** One file of a test zip. Everything after `data` replaces what a right zip would have, to build wrong ones. */
export interface ZipEntry {
  name: string;
  data: string | Buffer;
  method?: number;
  flags?: number;
  crc?: number;
  size?: number;
  compressedSize?: number;
  /** The name in the local header, when it is not the one of the directory. */
  localName?: string;
  localOffset?: number;
}

/** Fields of the end record, to replace what a right zip would have. */
export interface ZipEnd {
  count?: number;
  directorySize?: number;
  directoryOffset?: number;
  disk?: number;
  comment?: string;
}

/** Writes a zip as packaging tools do: local headers with the files, the central directory and the end record. */
export function zip(entries: ZipEntry[], end: ZipEnd = {}): Buffer {
  const files: Buffer[] = [];
  const directory: Buffer[] = [];
  let offset = 0;
  for (const entry of entries) {
    const data = Buffer.from(entry.data);
    const method = entry.method ?? 8;
    const stored = method === 8 ? deflateRawSync(data) : data;
    const crc = entry.crc ?? crc32(data);
    const size = entry.size ?? data.length;
    const compressedSize = entry.compressedSize ?? stored.length;

    const localName = Buffer.from(entry.localName ?? entry.name);
    // Packages written by .NET Framework have room for growth after the name: here, an extra field of 8 bytes.
    const extra = Buffer.from([0x20, 0xa2, 4, 0, 0x28, 0xa0, 0, 0]);
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0);
    local.writeUInt16LE(20, 4);
    local.writeUInt16LE(entry.flags ?? 0, 6);
    local.writeUInt16LE(method, 8);
    local.writeUInt32LE(crc, 14);
    local.writeUInt32LE(compressedSize, 18);
    local.writeUInt32LE(size, 22);
    local.writeUInt16LE(localName.length, 26);
    local.writeUInt16LE(extra.length, 28);
    files.push(local, localName, extra, stored);

    const name = Buffer.from(entry.name);
    const central = Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50, 0);
    central.writeUInt16LE(20, 4);
    central.writeUInt16LE(20, 6);
    central.writeUInt16LE(entry.flags ?? 0, 8);
    central.writeUInt16LE(method, 10);
    central.writeUInt32LE(crc, 16);
    central.writeUInt32LE(compressedSize, 20);
    central.writeUInt32LE(size, 24);
    central.writeUInt16LE(name.length, 28);
    central.writeUInt32LE(entry.localOffset ?? offset, 42);
    directory.push(central, name);
    offset += local.length + localName.length + extra.length + stored.length;
  }

  const comment = Buffer.from(end.comment ?? '');
  const record = Buffer.alloc(22);
  record.writeUInt32LE(0x06054b50, 0);
  record.writeUInt16LE(end.disk ?? 0, 4);
  record.writeUInt16LE(end.count ?? entries.length, 8);
  record.writeUInt16LE(end.count ?? entries.length, 10);
  record.writeUInt32LE(end.directorySize ?? Buffer.concat(directory).length, 12);
  record.writeUInt32LE(end.directoryOffset ?? offset, 16);
  record.writeUInt16LE(comment.length, 20);
  return Buffer.concat([...files, ...directory, record, comment]);
}
