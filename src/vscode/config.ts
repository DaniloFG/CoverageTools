import * as vscode from 'vscode';
import { unusedGlobs, usedGlobs } from '../glob';
import { DEFAULT_SETTINGS, runSettingsFrom, type RunSettings, type Settings } from '../settings';

function stringArray(value: unknown, fallback: string[]): string[] {
  return Array.isArray(value) && value.every(v => typeof v === 'string') ? [...value] : [...fallback];
}

function stringValue(value: unknown, fallback: string): string {
  return typeof value === 'string' ? value : fallback;
}

function stringRecord(value: unknown, fallback: Record<string, string>): Record<string, string> {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) return { ...fallback };
  const out: Record<string, string> = {};
  for (const [k, v] of Object.entries(value)) if (typeof v === 'string') out[k] = v;
  return out;
}

/**
 * The `coverageTools.*` settings that apply to `scope` (a workspace folder or file), with defaults for anything unset or invalid.
 * @param log Told of the globs that are not used.
 */
export function readSettings(scope?: vscode.Uri, log?: (msg: string) => void): Settings {
  const c = vscode.workspace.getConfiguration('coverageTools', scope);
  const d = DEFAULT_SETTINGS;
  const globs = (key: string, fallback: string[]): string[] => {
    const all = stringArray(c.get(key), fallback);
    const unused = unusedGlobs(all, `coverageTools.${key}`);
    if (unused !== undefined) log?.(unused);
    return usedGlobs(all);
  };
  const nested = c.get<unknown>('nestedProjects');
  const watchEnabled = c.get<unknown>('watch.enabled');
  return {
    watchEnabled: typeof watchEnabled === 'boolean' ? watchEnabled : d.watchEnabled,
    watchGlobs: globs('watch.globs', d.watchGlobs),
    exclude: globs('exclude', d.exclude),
    nestedProjects: nested === 'inner' || nested === 'outer' ? nested : d.nestedProjects,
    dotnetCollector: stringValue(c.get('dotnet.collector'), d.dotnetCollector),
    dotnetExtraArgs: stringArray(c.get('dotnet.extraArgs'), d.dotnetExtraArgs),
    nodeExtraArgs: stringArray(c.get('node.extraArgs'), d.nodeExtraArgs),
    pythonInterpreter: stringValue(c.get('python.interpreter'), d.pythonInterpreter),
    pythonExtraArgs: stringArray(c.get('python.extraArgs'), d.pythonExtraArgs),
    commands: stringRecord(c.get('commands'), d.commands),
  };
}

/** `readSettings`, however often it is asked, with one line in the log for what it leaves out. */
export function settingsReader(log: (msg: string) => void): (scope?: vscode.Uri) => Settings {
  const told = new Set<string>();
  return scope => readSettings(scope, msg => {
    if (!told.has(msg)) log(msg);
    told.add(msg);
  });
}

/** The `coverageTools.run.*` settings, which apply to the whole window. */
export function readRunSettings(): RunSettings {
  const c = vscode.workspace.getConfiguration('coverageTools');
  return runSettingsFrom(c.get('run.mode'), c.get('run.maxParallel'));
}

/**
 * Stores the run mode where the user already keeps it (the workspace's settings when it is set
 * there, otherwise the user's own), so the choice made in the picker is the one that takes effect.
 */
export async function writeRunMode(mode: RunSettings['mode']): Promise<void> {
  const c = vscode.workspace.getConfiguration('coverageTools');
  const inWorkspace = c.inspect('run.mode')?.workspaceValue !== undefined;
  await c.update('run.mode', mode, inWorkspace ? vscode.ConfigurationTarget.Workspace : vscode.ConfigurationTarget.Global);
}
