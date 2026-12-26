import type { PathRules } from './engine';

interface Uri { scheme: 'file'; fsPath: string }
interface Pattern { base: { uri: Uri }; pattern: string }

/** What the report watcher sees on the disk. */
export interface Disk {
  kindOf(path: string): Promise<'file' | 'directory' | undefined>;
  find(directory: string, include: readonly string[], exclude: readonly string[]): Promise<string[]>;
  writtenAt(path: string): number | undefined;
}

/** The few parts of `vscode` the report watcher asks for, driven by the watcher cases. */
export interface VscodeStub {
  readonly module: object;
  disk: Disk;
  /** A file event for `path` from the watcher of each folder it is in, or is. */
  fire(kind: 'create' | 'delete', path: string): void;
  folder(path: string, index: number): object;
}

export function vscodeStub(path: PathRules): VscodeStub {
  type Watcher = { pattern: Pattern } & Partial<Record<'create' | 'delete', (uri: Uri) => void>>;
  const disposable = { dispose() {} };
  const watchers = new Set<Watcher>();
  const uri = (fsPath: string): Uri => ({ scheme: 'file', fsPath });
  const comparable = (p: string): string => (path.sep === '\\' ? p.toLowerCase() : p) + path.sep;
  const module = {
    Uri: { file: uri },
    FileType: { File: 1, Directory: 2 },
    RelativePattern: class {
      constructor(readonly base: unknown, readonly pattern: string) {}
    },
    workspace: {
      workspaceFolders: undefined,
      fs: {
        stat: async ({ fsPath }: Uri) => {
          const kind = await stub.disk.kindOf(fsPath);
          if (kind === undefined) throw new Error('ENOENT');
          return { type: kind === 'directory' ? 2 : 1, mtime: stub.disk.writtenAt(fsPath) };
        },
      },
      findFiles: async ({ base, pattern }: { base: Uri; pattern: string }, _exclude: unknown, maxResults: number) =>
        (await stub.disk.find(base.fsPath, [pattern], [])).slice(0, maxResults).map(uri),
      onDidChangeConfiguration: () => disposable,
      onDidChangeWorkspaceFolders: () => disposable,
      createFileSystemWatcher: (pattern: Pattern) => {
        const watcher: Watcher = { pattern };
        const listen = (kind: 'create' | 'delete') => (fn: (uri: Uri) => void) => {
          watcher[kind] = fn;
          return disposable;
        };
        watchers.add(watcher);
        return {
          onDidCreate: listen('create'),
          onDidChange: () => disposable,
          onDidDelete: listen('delete'),
          dispose: () => watchers.delete(watcher),
        };
      },
    },
  };
  const stub: VscodeStub = {
    module,
    disk: { kindOf: async () => undefined, find: async () => [], writtenAt: () => undefined },
    fire: (kind, file) => {
      for (const watcher of watchers) if (comparable(file).startsWith(comparable(watcher.pattern.base.uri.fsPath))) watcher[kind]?.(uri(file));
    },
    folder: (fsPath, index) => ({ uri: uri(fsPath), name: path.basename(fsPath), index }),
  };
  return stub;
}
