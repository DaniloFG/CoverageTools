import { describe, expect, test } from 'vitest';
import { readManifest, withVersion } from '../../../scripts/visualstudio-manifest.mjs';

const MANIFEST = `<?xml version="1.0" encoding="utf-8"?>
<PackageManifest Version="2.0.0" xmlns="http://schemas.microsoft.com/developer/vsx-schema/2011" xmlns:d="http://schemas.microsoft.com/developer/vsx-schema-design/2011">
  <!-- Not this one: <Identity Id="Old" Version="9.9.9" Publisher="Nobody" /> -->
  <Metadata>
    <Identity Id="DaniloFG.CoverageTools.VisualStudio" Version="0.1.0" Language="en-US" Publisher="DaniloFG" />
    <DisplayName>Coverage Tools</DisplayName>
    <Description xml:space="preserve">Coverage &amp; more: 1 &lt; 2 &#8212; &#x2713;.</Description>
    <License>LICENSE</License>
    <Icon>images\\icon.png</Icon>
    <PreviewImage>images\\preview.png</PreviewImage>
  </Metadata>
  <Installation>
    <InstallationTarget Id="Microsoft.VisualStudio.Community" Version="[17.0,19.0)">
      <ProductArchitecture>amd64</ProductArchitecture>
    </InstallationTarget>
    <InstallationTarget Id="Microsoft.VisualStudio.Community" Version="[17.0,19.0)">
      <ProductArchitecture>arm64</ProductArchitecture>
    </InstallationTarget>
  </Installation>
  <Dependencies>
    <Dependency Id="Microsoft.Framework.NDP" DisplayName="Microsoft .NET Framework" d:Source="Manual" Version="[4.7.2,)" />
  </Dependencies>
  <Prerequisites>
    <Prerequisite Id="Microsoft.VisualStudio.Component.CoreEditor" Version="[17.0,19.0)" DisplayName="Visual Studio core editor" />
  </Prerequisites>
  <Assets>
    <Asset Type="Microsoft.VisualStudio.VsPackage" d:Source="Project" Path="CoverageTools.VisualStudio.pkgdef" />
    <Asset Type="Microsoft.VisualStudio.MefComponent" Path="CoverageTools.VisualStudio.dll" />
  </Assets>
</PackageManifest>
`;

describe('readManifest', () => {
  test('reads the identity, the page fields, the targets and the assets', () => {
    expect(readManifest(MANIFEST)).toEqual({
      id: 'DaniloFG.CoverageTools.VisualStudio',
      version: '0.1.0',
      publisher: 'DaniloFG',
      displayName: 'Coverage Tools',
      description: 'Coverage & more: 1 < 2 \u2014 \u2713.',
      license: 'LICENSE',
      icon: 'images\\icon.png',
      previewImage: 'images\\preview.png',
      targets: [
        { id: 'Microsoft.VisualStudio.Community', version: '[17.0,19.0)', architectures: ['amd64'] },
        { id: 'Microsoft.VisualStudio.Community', version: '[17.0,19.0)', architectures: ['arm64'] },
      ],
      assets: [
        { type: 'Microsoft.VisualStudio.VsPackage', path: 'CoverageTools.VisualStudio.pkgdef' },
        { type: 'Microsoft.VisualStudio.MefComponent', path: 'CoverageTools.VisualStudio.dll' },
      ],
    });
  });

  test('accepts single quotes, a prefix, a byte order mark, CRLF and CDATA', () => {
    const manifest = readManifest(
      "\uFEFF<?xml version='1.0'?>\r\n<v:PackageManifest xmlns:v='x'>\r\n<v:Metadata>\r\n" +
        "<v:Identity\r\n  Publisher = 'A > B'\r\n  Version='1.2.3'\r\n  Id='X'></v:Identity>\r\n" +
        '<v:DisplayName><![CDATA[A <b> & c]]></v:DisplayName>\r\n</v:Metadata>\r\n</v:PackageManifest>\r\n',
    );
    expect(manifest).toMatchObject({ id: 'X', version: '1.2.3', publisher: 'A > B', displayName: 'A <b> & c' });
  });

  test('what the manifest does not have is undefined, never a guess', () => {
    const manifest = readManifest('<PackageManifest><Metadata><Identity Id="X" Version="1.0.0"/></Metadata></PackageManifest>');
    expect(manifest).toMatchObject({ id: 'X', version: '1.0.0', targets: [], assets: [] });
    for (const field of ['publisher', 'displayName', 'license', 'icon', 'previewImage'] as const) {
      expect(manifest[field]).toBeUndefined();
    }
  });

  test('an Identity outside Metadata is not the identity of the package', () => {
    expect(() => readManifest('<PackageManifest><Other><Identity Id="X" Version="1.0.0"/></Other></PackageManifest>')).toThrow(
      /no Identity/i,
    );
  });

  test.each([
    ['no manifest at all', 'hello'],
    ['another document', '<Project><PropertyGroup /></Project>'],
    ['a tag left open', '<PackageManifest><Metadata>'],
    ['tags that cross', '<PackageManifest><Metadata></PackageManifest></Metadata>'],
    ['a broken tag', '<PackageManifest><Metadata <Identity Id="X"/></Metadata></PackageManifest>'],
    ['an attribute without quotes', '<PackageManifest><Metadata><Identity Id=X Version="1.0.0"/></Metadata></PackageManifest>'],
    ['a comment left open', '<PackageManifest><!-- <Metadata/></PackageManifest>'],
    ['two identities', '<PackageManifest><Metadata><Identity Id="X" Version="1.0.0"/><Identity Id="Y" Version="1.0.0"/></Metadata></PackageManifest>'],
    ['an empty text', ''],
  ])('%s: an error, not a half-read manifest', (_name, text) => {
    expect(() => readManifest(text)).toThrow();
  });
});

describe('withVersion', () => {
  test('changes the version of the Identity and nothing else', () => {
    const changed = withVersion(MANIFEST, '0.12.3');
    expect(readManifest(changed).version).toBe('0.12.3');
    expect(changed).toBe(
      MANIFEST.replace('VisualStudio" Version="0.1.0" Language', 'VisualStudio" Version="0.12.3" Language'),
    );
  });

  test('keeps the byte order mark, the line ends, the quotes and the comments', () => {
    const text = "\uFEFF<?xml version='1.0'?>\r\n<PackageManifest Version='2.0.0'>\r\n<Metadata>\r\n<!-- Version='0.1.0' -->\r\n<Identity  Version = '0.1.0'\tId='X' />\r\n</Metadata>\r\n</PackageManifest>";
    expect(withVersion(text, '2.0.10')).toBe(text.replace("Version = '0.1.0'", "Version = '2.0.10'"));
  });

  test('the same version leaves the text as it was', () => {
    expect(withVersion(MANIFEST, '0.1.0')).toBe(MANIFEST);
  });

  test.each(['1.0', '1.0.0.0', 'v1.0.0', '1.0.0"/><x y="', '1.0.0\n', ''])('refuses %j', (version) => {
    expect(() => withVersion(MANIFEST, version)).toThrow(/x\.y\.z/);
  });

  test('a manifest whose Identity has no version is an error', () => {
    expect(() => withVersion('<PackageManifest><Metadata><Identity Id="X"/></Metadata></PackageManifest>', '1.0.0')).toThrow(/version/i);
  });
});
