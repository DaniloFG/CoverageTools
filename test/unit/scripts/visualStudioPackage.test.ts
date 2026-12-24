import { existsSync, mkdtempSync, readdirSync, readFileSync, realpathSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { afterAll, beforeAll, describe, expect, test } from 'vitest';
import { checkVsix } from '../../../scripts/check-vsix.mjs';
import { copyC8 } from '../../../scripts/visualstudio-c8.mjs';
import { readManifest } from '../../../scripts/visualstudio-manifest.mjs';
import { MANIFEST as MANIFEST_FILE } from '../../../scripts/visualstudio-version.mjs';
import { pack, type Files } from './vsix';

const ROOT = path.resolve(__dirname, '../../..');
const FOLDER = path.join(ROOT, path.dirname(MANIFEST_FILE));
const read = (...names: string[]) => readFileSync(path.join(...names), 'utf8');

const project = read(FOLDER, 'CoverageTools.VisualStudio.csproj');
const source = read(ROOT, MANIFEST_FILE);
const manifest = readManifest(source);

/** The files of the repository that the project puts in the package, by their path in it. */
const added = Object.fromEntries(
  [...project.matchAll(/<VSIXSourceItem Include="([^"@$]+)"(?: TargetPath="([^"]+)")? \/>/g)].flatMap(([, files, name]) =>
    files.split(';').map((file) => [name ?? path.basename(file), path.join(FOLDER, file)]),
  ),
);

describe('the manifest of the extension', () => {
  test('the files that it names are the ones the project adds', () => {
    const named = [manifest.license, manifest.icon, manifest.previewImage];
    expect(Object.keys(added).sort()).toEqual([...named].sort());
    for (const file of Object.values(added)) expect([file, existsSync(file)]).toEqual([file, true]);
  });

  test('the license is of a type that the installer shows', () => {
    expect(manifest.license).toMatch(/\.(txt|rtf)$/);
    expect(read(added[manifest.license ?? ''])).toBe(read(ROOT, 'LICENSE'));
  });

  test('its links go to files of this repository', () => {
    const links = [...source.matchAll(/<(MoreInfo|ReleaseNotes)>https:\/\/github\.com\/DaniloFG\/CoverageTools\/blob\/main\/([^<]+)</g)];
    expect(links.map(([, name, file]) => [name, file])).toEqual([
      ['MoreInfo', 'visualstudio/README.md'],
      ['ReleaseNotes', 'visualstudio/CHANGELOG.md'],
    ]);
    for (const [, , file] of links) expect([file, existsSync(path.join(ROOT, file))]).toEqual([file, true]);
  });

  test('the Marketplace takes its tags: at most 50 characters each', () => {
    const tags = /<Tags>([^<]+)</.exec(source)?.[1].split(';') ?? [];
    expect(tags.length).toBeGreaterThan(0);
    expect(tags.filter((tag) => tag !== tag.trim() || tag === '' || tag.length > 50)).toEqual([]);
  });
});

describe('the package that the project makes', () => {
  let folder: string;
  let files: Files;

  beforeAll(() => {
    folder = realpathSync(mkdtempSync(path.join(tmpdir(), 'visual studio package ')));
    copyC8(ROOT, folder);
    const c8 = readdirSync(folder, { recursive: true, withFileTypes: true })
      .filter((entry) => entry.isFile())
      .map((entry) => path.join(entry.parentPath, entry.name))
      .map((file) => [path.relative(folder, file).split(path.sep).join('/'), readFileSync(file)] as const);
    files = {
      // The build puts what the project makes in the place of these two names.
      'extension.vsixmanifest': source
        .replace('|%CurrentProject%;PkgdefProjectOutputGroup|', 'CoverageTools.VisualStudio.pkgdef')
        .replace('|%CurrentProject%|', 'CoverageTools.VisualStudio.dll'),
      'CoverageTools.VisualStudio.dll': 'MZ',
      'CoverageTools.Core.dll': 'MZ',
      'CoverageTools.VisualStudio.pkgdef': '[$RootKey$\\Packages\\{0}]',
      'manifest.json': '{}',
      'catalog.json': '{}',
      '[Content_Types].xml': '<Types />',
      ...Object.fromEntries(Object.entries(added).map(([name, file]) => [name, readFileSync(file)])),
      ...Object.fromEntries(c8),
    };
  });

  afterAll(() => rmSync(folder, { recursive: true, force: true }));

  test('has nothing wrong', () => {
    const { publisher } = JSON.parse(read(ROOT, 'visualstudio/publishManifest.json')) as { publisher: string };
    expect(checkVsix(pack(files), { version: manifest.version ?? '', publisher })).toEqual([]);
  });

  // The target runs when the build has listed the files of the package.
  const target = /<Target Name="\w+" AfterTargets="GetVsixSourceItems"[^>]*>([\s\S]*?)<\/Target>/.exec(project)?.[1] ?? '';

  test('gets c8 from the script', () => {
    const [, script, to] = /<Exec Command="node (\S+\.mjs) &quot;(\S+)&quot;"/.exec(target) ?? [];
    expect(path.join(FOLDER, script)).toBe(path.join(ROOT, 'scripts/visualstudio-c8.mjs'));
    expect(target).toContain(`Include="${to}/**/*"`);
  });

  test('leaves out the debug symbols, which come along with the assembly of the engine', () => {
    expect(target).toContain(`<VSIXSourceItem Remove="@(VSIXSourceItem)" Condition="'%(Extension)' == '.pdb'" />`);
  });
});

test('the version is said once, in the manifest, and the assembly has the same', () => {
  const [, version] = /<Version>(.*)<\/Version>/.exec(project) ?? [];
  expect(version).toContain("ReadAllText('$(MSBuildProjectDirectory)/source.extension.vsixmanifest')");
  // The expression is .NET's, and JavaScript reads this one the same way.
  const [, pattern] = /, '([^']+)'\)\.Groups\[1\]\.Value/.exec(version) ?? [];
  const xml = pattern.replaceAll('&lt;', '<').replaceAll('&gt;', '>').replaceAll('&quot;', '"');
  expect(new RegExp(xml).exec(source)?.[1]).toBe(manifest.version);
});
