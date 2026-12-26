import type { AdapterId, Project } from '../../../src/adapters/types';
import type { NamedFolder } from '../../../src/format';
import type { Engine, Engines } from './engine';

const ADAPTERS: readonly AdapterId[] = ['dotnet-vstest', 'dotnet-mtp', 'jest', 'vitest', 'node-generic', 'python', 'custom'];

interface PickerCase { name: string; projects: readonly Project[]; folders: readonly NamedFolder[]; remembered: readonly string[] }

function cases({ path, windows }: Engine): PickerCase[] {
  const at = (...parts: string[]): string => path.join(windows ? 'C:\\w' : '/w', ...parts);
  const project = (folder: string | undefined, rel: string, adapter: AdapterId, name: string, file?: string): Project => {
    const dir = path.join(folder ?? at('loose'), rel);
    const definingFile = file === undefined ? undefined : path.join(dir, file);
    return {
      key: `project:${definingFile ?? dir}`, adapter, ecosystem: adapter.startsWith('dotnet') ? 'dotnet' : 'node', dir, definingFile, name,
      supportsPartial: true, meta: folder === undefined ? {} : { workspaceFolder: folder },
    };
  };
  const [api, web] = [at('api'), at('web')];
  const apiTests = project(api, 'Api.Tests', 'dotnet-vstest', 'Api.Tests', 'Api.Tests.csproj');
  const core = project(api, 'src/Core.Tests', 'dotnet-mtp', 'Core.Tests', 'Core.Tests.csproj');
  const app = project(web, '', 'jest', 'web-app', 'package.json');
  const cart = project(web, 'packages/cart', 'vitest', 'cart', 'package.json');
  const jobs = project(web, 'jobs', 'python', 'jobs');
  const disk = path.parse(web).root;
  const cli = project(disk, 'cli', 'jest', 'cli', 'package.json');
  const folders = [{ name: 'api', fsPath: api }, { name: 'Web (front)', fsPath: web }];
  return [
    { name: 'one folder: no heading', projects: [apiTests, core], folders: [folders[0]], remembered: [] },
    { name: 'several folders: each heads its projects', projects: [apiTests, app, cart, jobs], folders, remembered: [] },
    { name: 'a folder is headed again when its projects are not together', projects: [apiTests, app, core], folders, remembered: [] },
    { name: 'the projects run last time are picked, one that is gone is ignored', projects: [apiTests, core, app], folders, remembered: [core.key, `project:${at('gone')}`, app.key] },
    { name: 'a folder that is not open is headed by its own name', projects: [apiTests, app], folders: [folders[1]], remembered: [] },
    { name: 'the root of a disk, which has no name, is headed by its path', projects: [cli, app], folders: [{ name: '', fsPath: disk }, folders[1]], remembered: [] },
    { name: 'the root of a disk that is not open', projects: [cli, app], folders: [folders[1]], remembered: [] },
    { name: 'a project without a workspace folder', projects: [project(undefined, 'tools', 'custom', 'tools'), app], folders, remembered: [] },
    ...ADAPTERS.map(adapter => ({ name: `the folder itself, ${adapter}`, projects: [project(at('x'), '', adapter, 'x')], folders: [], remembered: [] })),
    { name: 'no project', projects: [], folders, remembered: [apiTests.key] },
  ];
}

const projectJson = ({ key, adapter, dir, definingFile, name, meta }: Project): object =>
  ({ key, adapter, dir, definingFile, name, workspaceFolder: meta.workspaceFolder });

const casesJson = (engine: Engine): object[] => cases(engine).map(({ name, projects, folders, remembered }) => ({
  name: engine.windows ? `${name} (windows)` : name,
  rules: engine.windows ? 'windows' : 'posix',
  projects: projects.map(projectJson),
  folders,
  remembered,
  expected: engine.picker.pickerRows(projects, folders, remembered)
    .map(row => (row.kind === 'folder' ? row : { kind: row.kind, project: row.project.key, label: row.label, description: row.description, picked: row.picked })),
}));

export function pickerSuite({ posix, windows }: Engines): object {
  return {
    about: 'rows: the projects in discovery order, the open folders and the keys of the projects run last time, and the rows of the picker (`project` is the key).',
    rows: [...casesJson(posix), ...casesJson(windows)],
    titles: (['sequential', 'parallel'] as const).map(mode => ({ name: mode, expected: posix.picker.pickerTitle(mode) })),
  };
}
