// Reads a zip file, which is what a .vsix is, without a library.
//
// Only what packaging tools write is read: stored or deflated files, in one file, without encryption or ZIP64.
// Anything else, and any size or position that does not fit, is an error: a wrong file must not be half read, nor
// cost more than a right one.

import { crc32, inflateRawSync } from 'node:zlib';

const END_RECORD = 0x06054b50;
const DIRECTORY_HEADER = 0x02014b50;
const LOCAL_HEADER = 0x04034b50;
const MAX_COMMENT_BYTES = 0xffff;

// A package has hundreds of files and a few megabytes. Far above that, the file is wrong or made to exhaust the reader.
const MAX_FILES = 10_000;
const MAX_UNPACKED_BYTES = 200 * 1024 * 1024;

const NO_ZIP64 = 'ZIP64 is not supported, and a package has no need of it';

const malformed = (what) => new Error(`malformed zip file: ${what}`);

/** Position of the end record: the last one whose comment ends exactly where the file does. */
function findEnd(zip) {
  for (let i = zip.length - 22; i >= Math.max(0, zip.length - 22 - MAX_COMMENT_BYTES); i--) {
    if (zip.readUInt32LE(i) === END_RECORD && zip.readUInt16LE(i + 20) === zip.length - i - 22) return i;
  }
  throw new Error('not a zip file, or its end is missing');
}

/**
 * The files of a zip, in the order of its directory; folders are left out. `read` unpacks a file and fails when the
 * content is not the one that was packed.
 * @param {Buffer} zip
 * @returns {{ name: string, size: number, compressedSize: number, read: () => Buffer }[]}
 */
export function readZip(zip) {
  const end = findEnd(zip);
  if (zip.readUInt32LE(end + 4) !== 0) throw new Error('zip split over more than one disk');
  const count = zip.readUInt16LE(end + 10);
  const directorySize = zip.readUInt32LE(end + 12);
  const directory = zip.readUInt32LE(end + 16);
  if (count === 0xffff || Math.max(directorySize, directory) === 0xffffffff) throw new Error(NO_ZIP64);
  if (count !== zip.readUInt16LE(end + 8)) throw malformed('two different file counts');
  if (count > MAX_FILES) throw new Error(`the zip has ${count} files, above the limit of ${MAX_FILES}`);
  const directoryEnd = directory + directorySize;
  if (directoryEnd > end) throw malformed('its directory is outside the file');

  const files = [];
  let unpacked = 0;
  let position = directory;
  for (let i = 0; i < count; i++) {
    if (position + 46 > directoryEnd || zip.readUInt32LE(position) !== DIRECTORY_HEADER) {
      throw malformed('its directory has fewer files than it says');
    }
    const nameLength = zip.readUInt16LE(position + 28);
    const next = position + 46 + nameLength + zip.readUInt16LE(position + 30) + zip.readUInt16LE(position + 32);
    if (next > directoryEnd) throw malformed('its directory is cut off');
    const nameBytes = zip.subarray(position + 46, position + 46 + nameLength);
    const file = {
      name: nameBytes.toString('utf8'),
      flags: zip.readUInt16LE(position + 8),
      method: zip.readUInt16LE(position + 10),
      crc: zip.readUInt32LE(position + 16),
      compressedSize: zip.readUInt32LE(position + 20),
      size: zip.readUInt32LE(position + 24),
    };
    const local = zip.readUInt32LE(position + 42);
    const start = checkLocalHeader(zip, file, nameBytes, local, directory);
    unpacked += file.size;
    if (unpacked > MAX_UNPACKED_BYTES) throw new Error(`the zip unpacks to more than ${MAX_UNPACKED_BYTES} bytes`);
    if (!file.name.endsWith('/')) {
      files.push({
        name: file.name,
        size: file.size,
        compressedSize: file.compressedSize,
        read: () => unpack(file, zip.subarray(start, start + file.compressedSize)),
      });
    }
    position = next;
  }
  if (position !== directoryEnd) throw malformed('its directory has more files than it says');
  return files;
}

/** Where the content of the file starts, once its header there agrees with the directory. */
function checkLocalHeader(zip, file, nameBytes, local, limit) {
  const name = JSON.stringify(file.name);
  if (Math.max(file.size, file.compressedSize, local) === 0xffffffff) throw new Error(NO_ZIP64);
  if ((file.flags & 1) !== 0) throw new Error(`${name} is encrypted`);
  if (file.method !== 0 && file.method !== 8) throw new Error(`${name} has compression method ${file.method}, not supported`);
  if (local + 30 > limit || zip.readUInt32LE(local) !== LOCAL_HEADER) throw malformed(`no content for ${name}`);
  const nameLength = zip.readUInt16LE(local + 26);
  const start = local + 30 + nameLength + zip.readUInt16LE(local + 28);
  if (start + file.compressedSize > limit) throw malformed(`the content of ${name} is outside the file`);
  const sameName = zip.subarray(local + 30, local + 30 + nameLength).equals(nameBytes);
  if (!sameName) throw malformed(`${name} has another name next to its content`);
  return start;
}

function unpack(file, packed) {
  let content = null;
  try {
    // The limit is the size the file declares, already counted against the total above.
    content = file.method === 0 ? packed : inflateRawSync(packed, { maxOutputLength: Math.max(1, file.size) });
  } catch {
    // Not deflated data, or more of it than declared: reported below.
  }
  if (content === null || content.length !== file.size || crc32(content) !== file.crc) {
    throw new Error(`${JSON.stringify(file.name)} is corrupted: its content is not the one that was packed`);
  }
  return content;
}
