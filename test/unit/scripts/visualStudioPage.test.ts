import { spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readdirSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { afterAll, beforeAll, describe, expect, test } from 'vitest';
import { readManifest } from '../../../scripts/visualstudio-manifest.mjs';
import { MANIFEST } from '../../../scripts/visualstudio-version.mjs';

const ROOT = path.resolve(__dirname, '../../..');
const REPOSITORY = 'https://github.com/DaniloFG/CoverageTools';

const read = (file: string) => readFileSync(path.join(ROOT, file), 'utf8');
const matches = (text: string, pattern: RegExp) => [...text.matchAll(pattern)].map((match) => match[1]);

const visualStudioCode = JSON.parse(read('package.json')) as {
  name: string;
  publisher: string;
  contributes: { configuration: { properties: Record<string, { default: unknown }> } };
};
const settings = visualStudioCode.contributes.configuration.properties;
const publication = JSON.parse(read('visualstudio/publishManifest.json')) as {
  identity: Record<string, string>;
  publisher: string;
  overview: string;
  assetFiles: { pathOnDisk: string; targetPath: string }[];
  categories: string[];
  repo: string;
};
const page = read('visualstudio/README.md');

describe('publishManifest.json', () => {
  // The ones of CategoryConverter, in VsixPublisher 18.13, that an extension of today can be in.
  const CATEGORIES = [
    'build', 'coding', 'connected services', 'data', 'database', 'documentation', 'extension sdk', 'framework & libraries', 'modeling',
    'other', 'performance', 'programming languages', 'reporting', 'scaffolding', 'security', 'services', 'setup & deployment',
    'source control', 'start pages', 'team development', 'testing', 'theme', 'visual studio extensions', 'web',
  ];

  test('has the address of the page, which is for good: with another one it would be a new extension', () => {
    expect(publication.publisher).toBe(visualStudioCode.publisher);
    expect(publication.identity).toEqual({ internalName: 'coverage-tools-visual-studio' });
  });

  test('has from one to three of the categories that VsixPublisher takes', () => {
    expect(publication.categories.length).toBeGreaterThanOrEqual(1);
    expect(publication.categories.length).toBeLessThanOrEqual(3);
    expect(publication.categories.filter((category) => !CATEGORIES.includes(category))).toEqual([]);
  });

  test('names files that exist', () => {
    const files = [publication.overview, ...publication.assetFiles.map((asset) => asset.pathOnDisk)];
    expect(files.filter((file) => !existsSync(path.join(ROOT, 'visualstudio', file)))).toEqual([]);
    expect(publication.overview).toBe('README.md');
  });

  test('has the repository', () => {
    expect(publication.repo).toBe(REPOSITORY);
  });
});

describe('the page of the Marketplace', () => {
  test('shows the images that go with it, and no other', () => {
    const images = [...matches(page, /!\[[^\]]*\]\(([^)\s]+)\)/g), ...matches(page, /<img\b[^>]*\bsrc="([^"]+)"/g)];
    expect(images.sort()).toEqual(publication.assetFiles.map((asset) => asset.targetPath).sort());
    expect(page, 'an image without a text for who does not see it').not.toMatch(/!\[\s*\]/);
  });

  test('has no link that works only in the repository', () => {
    const links = matches(page, /(?<!!)\[[^\]]*\]\(([^)\s]+)\)/g);
    expect(links.length).toBeGreaterThan(3);
    expect(links.filter((link) => !link.startsWith('https://'))).toEqual([]);
  });

  test('links to files of the repository that exist', () => {
    const files = matches(page, /\]\(https:\/\/github\.com\/DaniloFG\/CoverageTools\/blob\/main\/([^)#\s]+)/g);
    expect(files.length).toBeGreaterThan(0);
    expect(files.filter((file) => !existsSync(path.join(ROOT, file)))).toEqual([]);
  });

  const items = (text: string) => new Set(matches(text, /marketplace\.visualstudio\.com\/items\?itemName=([^)#\s]+)/g));

  test('and to the right extensions', () => {
    const mine = `${publication.publisher}.${publication.identity.internalName}`;
    expect([...items(page)].sort()).toEqual([`${visualStudioCode.publisher}.${visualStudioCode.name}`, mine].sort());
  });

  // The page of VS Code is out first, and this one is on the Marketplace only once its first publication has gone well.
  test('the page of VS Code sends people to this one in the repository, where it is from the merge on', () => {
    const links = matches(read('README.md'), /\[Coverage Tools for Visual Studio\]\(([^)\s]+)\)/g);
    expect(links).toEqual([`${REPOSITORY}/blob/main/visualstudio/README.md`]);
    for (const file of ['README.md', 'CHANGELOG.md']) expect([...items(read(file))]).toEqual([]);
  });

  test('the file to download has the name that the build gives it', () => {
    const [project] = readdirSync(path.join(ROOT, path.dirname(MANIFEST))).filter((name) => name.endsWith('.csproj'));
    expect(matches(page, /`([^`]+\.vsix)`/g)).toEqual([project.replace(/\.csproj$/, '.vsix')]);
  });

  test('names each command as the menus and the keyboard options do', () => {
    const buttons = read('visualstudio/src/CoverageTools.VisualStudio/CoverageToolsPackage.vsct').match(/<Button [\s\S]*?<\/Button>/g) ?? [];
    expect(buttons.length).toBeGreaterThan(5);
    for (const button of buttons) {
      const [text] = matches(button, /<ButtonText>([^<]+)</g);
      const [name] = matches(button, /<LocCanonicalName>\.([^<]+)</g);
      expect(page).toContain(`\`${text}\``);
      expect(page).toContain(`\`${name}\``);
    }
  });

  test('has every setting that the two extensions share, and none that does not exist', () => {
    const named = new Set(matches(page, /\b(coverageTools\.[A-Za-z]+(?:\.[A-Za-z]+)?)\b/g));
    expect([...named].sort()).toEqual(Object.keys(settings).sort());
  });

  test('lists the reports that are detected: those of VS Code but the data files of Python', () => {
    const detected = settings['coverageTools.watch.globs'].default as string[];
    expect(detected).toContain('**/.coverage');
    for (const glob of detected) expect([glob, page.includes(`| \`${glob}\` |`)]).toEqual([glob, glob !== '**/.coverage']);
  });
});

describe('the notes of a release', () => {
  let folder: string;
  beforeAll(() => (folder = mkdtempSync(path.join(tmpdir(), 'notes-'))));
  afterAll(() => rmSync(folder, { recursive: true, force: true }));

  /** As the workflow asks for them. */
  function notes(version: string) {
    const file = path.join(folder, `${version}.md`);
    const args = ['scripts/release-notes.mjs', version, file, 'auto', 'visualstudio/CHANGELOG.md'];
    const { status, stderr } = spawnSync(process.execPath, args, { cwd: ROOT, encoding: 'utf8' });
    return { status, stderr, text: existsSync(file) ? readFileSync(file, 'utf8') : undefined };
  }

  test('the first version has its own', () => {
    const { status, text } = notes('0.1.0');
    expect(status).toBe(0);
    expect(text).toMatch(/^### Added\n\n- /);
    expect(text).toContain('Visual Studio 2022 and 2026');
    expect(text).not.toContain('## [');
  });

  test('a patch, which has no section, always has something', () => {
    const { status, text } = notes('0.1.999');
    expect(status).toBe(0);
    expect(text).toMatch(/\S/);
    expect(text).not.toMatch(/nothing yet/i);
  });

  test.skipIf(!existsSync(path.join(ROOT, MANIFEST)))('the version in the manifest can be published', () => {
    const { version } = readManifest(read(MANIFEST));
    expect(notes(String(version))).toMatchObject({ status: 0 });
  });
});

describe('the icons', () => {
  /** The width and height in the header of a PNG. */
  function size(file: string) {
    const png = readFileSync(path.join(ROOT, 'visualstudio/images', file));
    expect(png.subarray(1, 4).toString('latin1')).toBe('PNG');
    return [png.readUInt32BE(16), png.readUInt32BE(20)];
  }

  test('have the sizes that the manifest of an extension asks for', () => {
    expect(size('icon.png')).toEqual([128, 128]);
    expect(size('preview.png')).toEqual([200, 200]);
  });

  test('are those of the VS Code extension', () => {
    expect(readFileSync(path.join(ROOT, 'visualstudio/images/icon.png')).equals(readFileSync(path.join(ROOT, 'media/icon.png')))).toBe(true);
  });
});
