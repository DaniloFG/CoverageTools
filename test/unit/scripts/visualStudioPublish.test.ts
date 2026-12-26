import { spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { afterEach, beforeEach, describe, expect, test } from 'vitest';
import { readResult } from '../../../scripts/visualstudio-publish.mjs';

const ROOT = path.resolve(__dirname, '../../..');
const MARKETPLACE = 'An error occurred while communicating with the marketplace: ';
const said = (id: string, text: string) => `VSSDK: error VsixPub${id} : ${text}\r\n`;

const UPLOADED = "VSSDK: information VsixPub0038 : Uploaded 'Coverage Tools' to the marketplace.\r\n";

test('exit code 0: published', () => {
  expect(readResult(0, UPLOADED, '0.3.0').result).toBe('published');
});

test('a crash after the upload: published, and without its release the next merge would send the same version again', () => {
  const crash = 'Unhandled Exception: System.IO.FileNotFoundException: Could not load file or assembly\r\n';
  expect(readResult(3762504530, UPLOADED + crash, '0.3.0').result).toBe('published');
});

test.each([
  'Version number must increase each time an extension is published. Extension: DaniloFG.x Current version: 0.3.0 Updated version: 0.3.0',
  'DaniloFG.coverage-tools-visual-studio v0.3.0: the version already exists.',
  'Version 0.3.0 of the extension is immutable.',
])('a version that is already there is not a failure: %s', (text) => {
  const { result, message } = readResult(29, said('0029', MARKETPLACE + text), '0.3.0');
  expect(result).toBe('exists');
  // The tags did not have it (or this would have stopped before), so somebody has to put them in step.
  expect(message).toMatch(/0\.3\.0.*already.*push the tag for-visual-studio-v0\.3\.0/s);
});

test.each([
  // The name, not the version, is taken: green here would mean an extension that never goes out.
  'The extension already exists.',
  'The display name "Coverage Tools" already exists.',
])('something else that exists is a failure: %s', (text) => {
  expect(readResult(29, said('0029', MARKETPLACE + text), '0.3.0').result).toBe('failed');
});

test.each([
  ['refused by the Marketplace', 29, said('0029', `${MARKETPLACE}The package manifest is not valid. Icon`), /not valid\. Icon.*source\.extension\.vsixmanifest.*publishManifest\.json.*README\.md/s],
  ['warnings about the package', 43, said('0043', 'The VSIX contains warnings preventing it from being uploaded to the Marketplace: VSIXValidatorWarning08'), /VSIXValidatorWarning08.*source\.extension\.vsixmanifest.*ignoreWarnings/s],
  ['a token that is not accepted', 31, said('0031', 'An error occurred while attempting to authenticate: TF400813'), /TF400813.*VSCE_PAT.*Marketplace \(Manage\)/s],
  ['no answer to the token', 35, said('0035', 'Could not authenticate the user: communication with the marketplace timed-out.'), /timed-out.*VSCE_PAT/s],
  ['a category that does not exist', 6, said('0006', 'The publish manifest contains some invalid entries: tests.'), /invalid entries: tests.*publishManifest\.json/s],
  ['more than one error', 29, said('0024', 'The description must be set.') + said('0026', 'The display name must be set.'), /description must be set.*display name must be set/s],
])('%s: the message has what the tool said and what to do', (_what, status, output, expected) => {
  const { result, message } = readResult(status, output, '0.3.0');
  expect(result).toBe('failed');
  expect(message).toMatch(expected);
  expect(message).not.toMatch(/VSSDK: error|\r/);
});

test.each([
  ['a crash', 3762504530, '\r\nUnhandled Exception: System.IO.FileNotFoundException: Could not load file or assembly\r\n   at Program.Main()\r\n', /exit code 3762504530.*Unhandled Exception: System\.IO\.FileNotFoundException.*page of the extension/s],
  ['a crash that says nothing', 1, '', /exit code 1\b.*page of the extension/s],
  ['a tool that did not end', null, '', /did not end.*page of the extension/s],
])('%s: the version may be out, and the message says to look', (_what, status, output, expected) => {
  const { result, message } = readResult(status, output, '0.3.0');
  expect(result).toBe('failed');
  expect(message).toMatch(expected);
});

// Takes the place of VsixPublisher.exe: keeps what it was started with, and says and ends as the test asks.
const FAKE = `#!/usr/bin/env node
const { writeFileSync } = require('node:fs');
const { FAKE_RECORD, FAKE_OUT = '', FAKE_ERR = '', FAKE_STATUS = '0' } = process.env;
writeFileSync(FAKE_RECORD, JSON.stringify({ args: process.argv.slice(2), env: process.env }));
process.stdout.write(FAKE_OUT);
process.stderr.write(FAKE_ERR);
process.exitCode = Number(FAKE_STATUS);
`;

describe.skipIf(process.platform === 'win32')('the script, with a program in the place of VsixPublisher', () => {
  const TOKEN = 'not-a-real-token';
  let folder: string;
  let tool: string;
  let vsix: string;

  beforeEach(() => {
    folder = mkdtempSync(path.join(tmpdir(), 'visual-studio-publish-'));
    tool = path.join(folder, 'VsixPublisher.exe');
    vsix = path.join(folder, 'coverage-tools-visual-studio-0.3.0.vsix');
    writeFileSync(tool, FAKE, { mode: 0o755 });
    writeFileSync(vsix, 'the package');
  });

  afterEach(() => rmSync(folder, { recursive: true, force: true }));

  function run(env: Record<string, string>, args = [vsix, '0.3.0', tool]) {
    const output = path.join(folder, 'github-output');
    writeFileSync(output, '');
    const record = path.join(folder, 'record.json');
    const { status, stdout, stderr } = spawnSync(process.execPath, [path.join(ROOT, 'scripts/visualstudio-publish.mjs'), ...args], {
      cwd: folder,
      encoding: 'utf8',
      env: { PATH: process.env.PATH, HOME: process.env.HOME, GITHUB_OUTPUT: output, FAKE_RECORD: record, ...env },
    });
    return {
      status,
      log: stdout + stderr,
      output: readFileSync(output, 'utf8'),
      started: existsSync(record) ? (JSON.parse(readFileSync(record, 'utf8')) as { args: string[]; env: Record<string, string> }) : null,
    };
  }

  test.each([['no token', {}], ['an empty token', { VSCE_PAT: '' }], ['a blank token', { VSCE_PAT: ' \n' }]])(
    '%s: a warning, and nothing is started',
    (_what, env: Record<string, string>) => {
      const r = run(env, [vsix, '0.3.0', path.join(folder, 'nothing.exe')]);
      expect(r).toMatchObject({ status: 0, output: 'configured=false\npublished=false\n', started: null });
      expect(r.log).toMatch(/^::warning::.*VSCE_PAT.*NOT published/m);
    },
  );

  test('starts the tool with the package, the page of this repository and the token', () => {
    const r = run({ VSCE_PAT: `${TOKEN}\n`, FAKE_OUT: "VSSDK: information VsixPub0038 : Uploaded 'x' to the marketplace.\r\n" });
    expect(r).toMatchObject({ status: 0, output: 'configured=true\npublished=true\n' });
    expect(r.started?.args).toEqual([
      'publish',
      ...['-payload', vsix],
      ...['-publishManifest', path.join(ROOT, 'visualstudio/publishManifest.json')],
      ...['-personalAccessToken', TOKEN],
    ]);
    expect(r.log).toContain("Uploaded 'x' to the marketplace.");
  });

  test('the token does not reach the log, nor the environment of the tool', () => {
    const r = run({ VSCE_PAT: TOKEN, FAKE_ERR: `The argument '${TOKEN}' is invalid.\n`, FAKE_OUT: `${TOKEN}\n`, FAKE_STATUS: '255' });
    expect(r.status).toBe(1);
    expect(r.log).toContain("The argument '***' is invalid.");
    expect(r.log).not.toContain(TOKEN);
    expect(Object.keys(r.started?.env ?? {})).not.toContain('VSCE_PAT');
  });

  test('what the tool says cannot give orders to the workflow', () => {
    const r = run({ VSCE_PAT: TOKEN, FAKE_OUT: '::set-output name=x::y\n::add-mask::a\n', FAKE_STATUS: '29' });
    const [, stop, inside] = /::stop-commands::(\S+)\n([\s\S]*?)\n::\1::\n/.exec(r.log) ?? [];
    expect(inside).toContain('::set-output name=x::y\n::add-mask::a');
    expect(r.log.replace(inside, '')).not.toMatch(/^\s*::(set-output|add-mask)/m);
    // Whoever knows the word can end the protection.
    expect(run({ VSCE_PAT: TOKEN }).log).not.toContain(stop);
  });

  test('a refusal fails the job, with the reason in an annotation', () => {
    const r = run({ VSCE_PAT: TOKEN, FAKE_ERR: said('0029', `${MARKETPLACE}The package manifest is not valid.`), FAKE_STATUS: '29' });
    expect(r).toMatchObject({ status: 1, output: 'configured=true\npublished=false\n' });
    expect(r.log).toMatch(/^::error::.*The package manifest is not valid\..*visualstudio\/README\.md/m);
  });

  test('a version that is already there: a warning, and the job goes on', () => {
    const r = run({ VSCE_PAT: TOKEN, FAKE_ERR: said('0029', `${MARKETPLACE}The version 0.3.0 already exists.`), FAKE_STATUS: '29' });
    expect(r).toMatchObject({ status: 0, output: 'configured=true\npublished=false\n' });
    expect(r.log).toMatch(/^::warning::.*for-visual-studio-v0\.3\.0/m);
  });

  test.each([
    ['the tool', () => [vsix, '0.3.0', path.join(folder, 'nothing.exe')], /^::error::.*nothing\.exe.*Restore/m],
    ['the package', () => [path.join(folder, 'nothing.vsix'), '0.3.0', tool], /^::error::.*nothing\.vsix.*does not exist/m],
  ])('without %s: an annotation that names the file', (_what, args, expected) => {
    const r = run({ VSCE_PAT: TOKEN }, args());
    expect(r).toMatchObject({ status: 1, started: null });
    expect(r.log).toMatch(expected);
  });

  test.each([[[]], [['a.vsix', '0.3.0']], [['a.vsix', '0.3', 'x.exe']], [['a.vsix', '0.3.0', 'x.exe', 'more']]])('%j: the usage', (args) => {
    const r = run({ VSCE_PAT: TOKEN }, args);
    expect(r).toMatchObject({ status: 1, output: '', started: null });
    expect(r.log).toMatch(/^::error::Usage: /);
  });
});
