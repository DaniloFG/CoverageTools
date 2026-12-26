// Reads the manifest of the Visual Studio extension (source.extension.vsixmanifest, or the extension.vsixmanifest
// that the build writes into the package) and changes its version.
//
// By hand, because the version is changed in place: writing the file back through an XML library would lose the
// comments and the layout. What it does not understand (a DOCTYPE, a tag left open) is an error, never a guess.

const VERSION = /^\d+\.\d+\.\d+$/;

// One piece of XML: a comment, CDATA, a processing instruction, a tag (its slash, name, attributes and final
// slash) or text.
const TOKEN =
  /<!--[\s\S]*?-->|<!\[CDATA\[([\s\S]*?)\]\]>|<\?[\s\S]*?\?>|<(\/?)([A-Za-z_][\w.:-]*)((?:\s+[A-Za-z_][\w.:-]*\s*=\s*(?:"[^"<]*"|'[^'<]*'))*)\s*(\/?)>|[^<]+/y;
const ATTRIBUTE = /([A-Za-z_][\w.:-]*)\s*=\s*(?:"([^"]*)"|'([^']*)')/g;

const ENTITIES = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'" };

function decode(text) {
  return text.replace(/&(?:#x([0-9a-f]{1,6})|#(\d{1,7})|(\w+));/gi, (whole, hex, decimal, name) => {
    if (name !== undefined) return ENTITIES[name] ?? whole;
    const code = hex === undefined ? Number(decimal) : parseInt(hex, 16);
    return code <= 0x10ffff ? String.fromCodePoint(code) : whole;
  });
}

/** Attributes of a start tag: value, and where the value is in the whole text (without its quotes). */
function attributes(source, offset) {
  const found = new Map();
  for (const match of source.matchAll(ATTRIBUTE)) {
    const raw = match[2] ?? match[3];
    const end = offset + match.index + match[0].length - 1;
    found.set(match[1], { value: decode(raw), start: end - raw.length, end });
  }
  return found;
}

/**
 * The elements of the text, in the order they end: path from the root (names without their prefix), attributes and
 * own text. `parent` is the element around it.
 */
function elements(xml) {
  const text = xml.replace(/^\uFEFF/, ' '); // same length, so the positions stay valid
  const fail = (position, why) => {
    throw new Error(`Invalid manifest: ${why} at line ${text.slice(0, position).split('\n').length}.`);
  };
  const done = [];
  const open = [];
  const close = () => {
    const element = open.pop();
    element.text = element.text.trim();
    done.push(element);
  };

  TOKEN.lastIndex = 0;
  while (TOKEN.lastIndex < text.length) {
    const position = TOKEN.lastIndex;
    const match = TOKEN.exec(text);
    if (match === null) fail(position, 'text that is not XML');
    const [token, cdata, slash, qualifiedName, attributeText, selfClosing] = match;
    const parent = open.at(-1);
    if (qualifiedName === undefined) {
      if (token.startsWith('<!--') || token.startsWith('<?')) continue;
      if (parent !== undefined) parent.text += cdata ?? decode(token);
      else if (token.trim() !== '') fail(position, 'text outside the root element');
      continue;
    }
    const name = qualifiedName.slice(qualifiedName.indexOf(':') + 1);
    if (slash !== '') {
      if (parent === undefined || parent.name !== name) fail(position, `</${name}> that closes nothing`);
      close();
      continue;
    }
    if (parent === undefined && done.length > 0) fail(position, 'a second root element');
    open.push({
      name,
      parent,
      path: parent === undefined ? name : `${parent.path}/${name}`,
      attributes: attributes(attributeText, position + 1 + qualifiedName.length),
      text: '',
    });
    if (selfClosing !== '') close();
  }
  if (open.length > 0) fail(text.length, `<${open.at(-1).name}> left open`);
  return done;
}

const METADATA = 'PackageManifest/Metadata';
const TARGET = 'PackageManifest/Installation/InstallationTarget';

function parse(xml) {
  const all = elements(xml);
  const identities = all.filter((element) => element.path === `${METADATA}/Identity`);
  if (identities.length === 0) throw new Error('Invalid manifest: no Identity under PackageManifest/Metadata.');
  if (identities.length > 1) throw new Error('Invalid manifest: more than one Identity.');
  return { all, identity: identities[0] };
}

/**
 * What the build, the Marketplace and Visual Studio read from the manifest. A field that is not there is undefined.
 * @param {string} xml
 */
export function readManifest(xml) {
  const { all, identity } = parse(xml);
  const field = (name) => all.find((element) => element.path === `${METADATA}/${name}`)?.text;
  const attribute = (element, name) => element.attributes.get(name)?.value;
  return {
    id: attribute(identity, 'Id'),
    version: attribute(identity, 'Version'),
    publisher: attribute(identity, 'Publisher'),
    displayName: field('DisplayName'),
    description: field('Description'),
    license: field('License'),
    icon: field('Icon'),
    previewImage: field('PreviewImage'),
    targets: all
      .filter((element) => element.path === TARGET)
      .map((target) => ({
        id: attribute(target, 'Id'),
        version: attribute(target, 'Version'),
        architectures: all
          .filter((element) => element.name === 'ProductArchitecture' && element.parent === target)
          .map((element) => element.text),
      })),
    assets: all
      .filter((element) => element.path === 'PackageManifest/Assets/Asset')
      .map((asset) => ({ type: attribute(asset, 'Type'), path: attribute(asset, 'Path') })),
  };
}

/**
 * The manifest with another version in its Identity; every other character stays as it was.
 * @param {string} xml
 * @param {string} version
 * @returns {string}
 */
export function withVersion(xml, version) {
  if (typeof version !== 'string' || !VERSION.test(version)) {
    throw new Error(`Invalid version: ${JSON.stringify(version)} (expected x.y.z, e.g. 0.3.0).`);
  }
  const current = parse(xml).identity.attributes.get('Version');
  if (current === undefined) throw new Error('Invalid manifest: its Identity has no Version.');
  return xml.slice(0, current.start) + version + xml.slice(current.end);
}
