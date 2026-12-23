// Publishes the package of the Visual Studio extension to the Marketplace.
//
//   VSCE_PAT=<token> node scripts/visualstudio-publish.mjs <package.vsix> <version> <VsixPublisher.exe>
//
// Writes `configured` (whether there is a token) and `published` (whether the version went out now) to
// $GITHUB_OUTPUT. Without a token it warns and starts nothing.
//
// VsixPublisher takes the token as an argument, or from a file in the profile, but not from the environment. It is
// started from here, and not from the shell of the workflow, so that no command line with the token is printed. The
// token is also taken out of what the tool says, because it repeats the arguments it does not understand.

import { spawnSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { appendFileSync, existsSync, realpathSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { annotation } from './visualstudio-actions.mjs';
import { TAG_PREFIX } from './visualstudio-version.mjs';

const ROOT = join(dirname(fileURLToPath(import.meta.url)), '..');
const PAGE = 'visualstudio/publishManifest.json';
const MINUTES = 5;

/** What to do about an error, by the number in its id (VsixPub0029 is 29). */
function advice(error) {
  if (error === 31 || error === 35) {
    return 'The token in VSCE_PAT may have expired, or not have the scope Marketplace (Manage): replace the secret.';
  }
  if (error === 43) {
    return `Fix source.extension.vsixmanifest. A warning that does not apply can go in "ignoreWarnings" of ${PAGE}.`;
  }
  if (error === 29) {
    return (
      `Fix what it names in source.extension.vsixmanifest, ${PAGE} or visualstudio/README.md. If it names nothing ` +
      'there, check that the token in VSCE_PAT can publish for this publisher.'
    );
  }
  return `Fix ${PAGE} or source.extension.vsixmanifest.`;
}

/**
 * What a run of VsixPublisher means.
 * @param {number | null} status its exit code, or null when it did not end
 * @param {string} output everything it printed
 * @param {string} version the version it was publishing
 * @returns {{ result: 'published' | 'exists' | 'failed', message: string }}
 */
export function readResult(status, output, version) {
  // The tool says VsixPub0038 once the Marketplace has the package. A crash while it closes does not undo that.
  if (status === 0 || /^VSSDK: information VsixPub0038 :/m.test(output)) {
    return { result: 'published', message: `Published version ${version} to the Marketplace.` };
  }

  const lines = output.split(/\r?\n/).filter((line) => line.trim() !== '');
  const errors = lines.map((line) => /^VSSDK: error VsixPub(\d+) : (.*)$/.exec(line)).filter((error) => error !== null);
  if (errors.length === 0) {
    const how = status === null ? `did not end in ${MINUTES} minutes` : `ended with exit code ${status}`;
    const look = 'The version may be out all the same: look at the page of the extension before running this again.';
    return { result: 'failed', message: [`VsixPublisher ${how}.`, ...lines.slice(0, 1), look].join('\n') };
  }
  const said = errors.map(([, , words]) => words).join('\n');
  if (/\bversion\b/i.test(said) && /already exists|must increase|immutable/i.test(said)) {
    const message =
      `Version ${version} is already on the Marketplace: nothing was published. If it has no release, push the tag ` +
      `${TAG_PREFIX}${version} on the commit it came from: without the tag, every merge tries this version again.`;
    return { result: 'exists', message };
  }
  return { result: 'failed', message: `${said}\n${advice(Number(errors.at(-1)?.[1]))}` };
}

function main() {
  const [file, version, tool, ...rest] = process.argv.slice(2);
  if (tool === undefined || !/^\d+\.\d+\.\d+$/.test(version) || rest.length > 0) {
    throw new Error('Usage: node scripts/visualstudio-publish.mjs <package.vsix> <version x.y.z> <VsixPublisher.exe>');
  }
  const { VSCE_PAT = '', GITHUB_OUTPUT } = process.env;
  const finish = (configured, published) => {
    if (GITHUB_OUTPUT) appendFileSync(GITHUB_OUTPUT, `configured=${configured}\npublished=${published}\n`);
  };

  const token = VSCE_PAT.trim();
  if (token === '') {
    const what = 'the extension was NOT published to the Marketplace (the .vsix is in the artifacts and on the release)';
    console.log(annotation('warning', `Secret VSCE_PAT is not configured: ${what}.`));
    finish(false, false);
    return;
  }
  if (!existsSync(file)) throw new Error(`${file} does not exist: build the package first.`);
  if (!existsSync(tool)) {
    throw new Error(`${tool} does not exist. Restore the extension's project: Microsoft.VSSDK.BuildTools brings it.`);
  }

  const env = { ...process.env };
  delete env.VSCE_PAT;
  const args = ['publish', '-payload', resolve(file), '-publishManifest', join(ROOT, PAGE), '-personalAccessToken', token];
  const run = spawnSync(resolve(tool), args, { encoding: 'utf8', env, timeout: MINUTES * 60_000, windowsHide: true });
  if (run.error !== undefined && run.error.code !== 'ETIMEDOUT') {
    throw new Error(`VsixPublisher could not be started: ${run.error.code}.`);
  }

  // What the tool prints comes from outside: between these two lines the runner takes it as text, not as commands.
  const said = `${run.stdout}${run.stderr}`.replaceAll(token, '***').trim();
  const word = randomUUID();
  console.log(`::stop-commands::${word}\n${said}\n::${word}::`);

  const { result, message } = readResult(run.status, said, version);
  finish(true, result === 'published');
  if (result === 'published') console.log(message);
  else console.log(annotation(result === 'exists' ? 'warning' : 'error', message));
  if (result === 'failed') process.exitCode = 1;
}

// Runs only when executed directly, not when imported.
if (process.argv[1] && realpathSync(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    main();
  } catch (error) {
    console.log(annotation('error', error instanceof Error ? error.message : String(error)));
    process.exitCode = 1;
  }
}
