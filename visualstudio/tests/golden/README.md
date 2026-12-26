# Golden files

The engine of the Visual Studio extension (`visualstudio/src/CoverageTools.Core`, C#) is a port of the engine of the VS Code extension (`src/`, TypeScript). These files tie the two: each holds fixed inputs and what the TypeScript engine gives for them. [`test/unit/golden.test.ts`](../../../test/unit/golden.test.ts) writes them, and fails when that engine no longer gives what they say. The C# tests give the same inputs to the port and expect the same results; they need no Node.

## The rule

**A change to the TypeScript engine that changes a result comes with these files written again, in the same pull request.** The C# tests fail from then on, until the port does the same.

- The files are written by the test only: never by hand, and never from what the port gives.
- Where the two engines differ, the port is what changes. If the TypeScript engine is the one that is wrong, it is corrected first and the files are written again.
- The files of `samples/` and the reports of `test/fixtures/` are inputs too: a change there may need the files written again.

## Writing them again

```sh
UPDATE_GOLDEN=1 npx vitest run --project unit test/unit/golden.test.ts
```

Without `UPDATE_GOLDEN` the same command compares, and names the cases that differ. It needs Linux, `npm ci` and a git checkout (the files of the samples are those git tracks), and runs no test tool: no .NET, no Python. On Windows and macOS the test is skipped, and its name says why.

Read the diff before you commit it: it is what changes for the users of both extensions. New cases go in `test/unit/golden/*.ts`, next to the ones that are there.

## What the files have in common

- JSON in UTF-8, with LF. Members are always in the same order, so a file changes only when a result does. `about` says in a sentence or two what the file holds.
- A **section** is a list of **cases**. The `name` of a case is unique in its section; where a case shows no other input, the name is the input.
- **`expected`** is the result. **`windows`** is there only when Windows gives something else, and is then the whole result. A case with **`rules`** (`"posix"` or `"windows"`) is about one set of path rules only, and has just `expected`. None of this depends on the machine: the test runs the engine with either set of rules on Linux, and the port can check both anywhere.
- **Places.** The paths of a case are in fixed places, and results name them:

  | Written as | POSIX | Windows | What it is |
  |---|---|---|---|
  | `${root}` | `/golden-root` | `C:\golden-root` | What the relative paths of a case are relative to |
  | `${tmp}` | `/golden-tmp` | `C:\golden-tmp` | The temporary directory of a run |
  | `${c8}` | `/golden-c8/c8.js` | `C:\golden-c8\c8.js` | The c8 the extension brings |
  | `${PATH}` | | | The value of the variable `PATH`: the text `${PATH}` itself, while the cases are run |

  Use exactly these places: the length and the quotes of a command line depend on them, and a project in the root itself is named `golden-root`.
- **Paths** in inputs are relative to the root and have `/` between the segments; `.` is the root. Paths in results begin with `${root}` and have `/` on Windows too, except in `plans.json`, which has what is really run. Cases with absolute paths (`/w/…`, `C:\w\…`) touch no file.
- **Texts** with several lines are the list of their lines, to be joined with `\n`; a line may end in `\r`.
- **Nothing** (no project, no owner, no filter) is `null`; a member that has no value is left out.
- **Errors**: `{ "error": { "type", "message", "detail" } }`. `type` is the name of the class in TypeScript, `message` the exact text. `${detail}` in a message stands for what the JSON or XML reader of the platform says, which is not part of the contract; `detail` is what it said in TypeScript, to help the reader of the file.
- **Files of a case**: an object of relative paths, each with its text. These are all the files there are. A directory exists because it holds a file, names are compared exactly (with Windows rules too), and a search gives what is below a directory, never the directory itself, in the order of the UTF-16 code units of the paths. A case with `directory` and a list of `files` is about these files of the repository, below that directory.
- **`settings`** has only what differs from the defaults (`defaults` in `settings.json`).

## The files

### `model.json`

`files`: the calls made on a `FileBuilder`, in order, and the file it builds. A file is written like this here and in all the other files:

| Member | Rows |
|---|---|
| `calls` (input) | `["line", line, hits]`, `["statement", startLine, startColumn, endLine, endColumn, hits]`, `["branch", line, column, arm, hits]`, `["declaration", name, startLine, startColumn, endLine, endColumn, hits]`. Numbers JSON does not have are the texts `"NaN"`, `"Infinity"` and `"-Infinity"` |
| `statements` | `[startLine, startColumn, endLine, endColumn, hits]`, with 4294967295 for the end of the line |
| `branches` | `[line, column, arm, hits]` |
| `declarations` | `[startLine, startColumn, endLine, endColumn, hits, index in names]` |
| `names` | The names of the declarations |
| `summary` | `[covered, total]` of `statements`, `branches` and `declarations` |

`addCounts`: two counts, `a` and `b`, and their sum.

### `merge.json`

- `unionFiles`: the `parts` of one file (`path`, `calls`) and their union, or the error.
- `unionFileLists`: the lists `left` and `right`, and their union.
- `store`: `steps` made on one `CoverageStore` (`do`: `replace`, `union`, `move`, from `key` to `to`, or `clear`; `clear` without a `key` clears it all) and, for each, what the store then holds: `changes` (how many times the step told those who listen), `keys`, `totals`, `summary`, the `summary` of each project, and `merged`, with the parts of each file.

### `glob.json`

- `matches`: for each glob, the paths of `paths` it matches. It matches none of the others.
- `matchesAny`: a path, a list of globs and whether one of them matches.
- `expandBraces`: a glob and the globs without braces it stands for.
- `oneGlob`: a list of globs and the one that does for all of them.
- `settings`: the `globs` of a setting, each `[text, times]`, a text so many times over. Expected: the places of those that are `used`, in order, and the line that is `told` of the others in the output, or null.

### `format.json`

- `percent`: a summary and, for each of the modes of VS Code's `testing.displayedCoveragePercent` (`other` stands for one that is not known), the `fraction` and its `text`.
- `formatPercent`: a fraction and its text, where rounding goes wrong most easily.
- `countsText`: a summary and its text.
- `keyPath`: a key of the store and the path to show for it.
- `projectLabel`: a `location`, the `folders` that are open and the label.

### `settings.json`

`defaults`: the settings of a folder, and those of a run. `runSettings`: the raw values of the settings `mode` and `maxParallel`, of any type, and the run settings made of them. A value that is left out is not set; `{ "number": "NaN" }` is a number JSON does not have.

### `picker.json`

`rows`: the `projects`, in the order of discovery, the `folders` that are open, the keys `remembered` from the last run, and the rows of the project picker, with each project by its key. `titles`: the title in each run mode.

### `parsers.json`

- `cobertura`, `istanbul`, `lcov`: a report, which is a file of the repository (`report`), a `text`, or a value whose JSON is the text (`json`; its members are to be kept in order). `context` names the entry of `contexts` that says where the report is (`reportDir`), the roots, and all the files that exist. Expected: `signature`, `dropped`, `totals` (the summaries of the files added up) and `files`; or the error.
- `load`: a report on the disk, in a directory `${root}` that also holds `src/a.js` and is the only root. `file` is where it is, `text` what it holds (left out: there is no such file) and `encoding` how: `utf-8` when left out, `utf-8-bom`, `utf-16le` or `utf-16be`, the last three with a byte order mark.
- `formatOf`: a path and the format its name says. `formatPriority`: the formats, the best first.
- `resolve`: a path as a report has it (`raw`), the `sources` of the report, and which existing file it is (`expected`), or where it would be (`expectedPath`). `realRoots`, when it is there, is where each root really is, in the order of `roots`.

### `dotnet.json`

- `facts`: what is read of the project `project`, given the files: the project itself, `Directory.Build.*`, `Directory.Packages.props`, imported files, `global.json`.
- `testTypes`: a C# source and the test classes in it, in a project of the test `framework` when that matters. `hasTestAttributes`: a source and whether it has a test attribute.
- `tree`: a project and its files, for the next two. `testFiles`: a path and whether it is a test file of the project. `selections`: `paths` that are selected, the globs to `exclude`, and the test classes in them.
- `filters`: classes, the filter of `dotnet test` (`vstest`) and the arguments of Microsoft.Testing.Platform for each framework (`mtp`); `null` where there is no filter, and all the tests are run.
- `solutions`: the `path` and the `text` of a `.sln` or `.slnx`, and the projects in it.

### `discovery.json`

- `samples` and `scenarios`: the `folders` that are open, the files, and what discovery finds: `projects`, `testFiles` by the key of the project, `solutions` with the keys of their projects, and `runnablePaths`, sorted.
  - `resolve`: what each path runs, `target` being `"full"` or the paths of a partial run. A path that ends in `/` is asked for as a directory. `resolveNothing`: the paths that run nothing.
  - `refresh`: steps, one after the other. Each writes or removes files and gives one `path` to `refreshFile`. Expected: whether the path was `known`, as only such a one is given to `refreshFile` when it is deleted; whether all is to be discovered again (`rediscover`); and whether what is known `changed`, with what is known then.
- `nodeTools`: a `package.json` and what is next to it, and the project found: its adapter and its name.
- `markers`: a file name, and whether a file of that name at `app/src/` asks for a new discovery, when all there was is `app/package.json` with `{"jest":{}}`.

### `plans.json`

How the only project in `folder` (the root when left out) is run. The sections are `samples` (each folder of `samples/`: whole, by each test file, by each directory with tests, and by all the files at once), `node`, `scripts` (a `package.json` with these scripts), `python`, `dotnet` and `custom`.

- `probes`: what a command answers when a plan asks before it is made: `code` and `stdout`. The commands are those of both platforms, as in the plan. One that is not listed cannot be started. All of the same ecosystem are asked with the arguments in `probeArgs`, in the directory of the project.
- `runs`: the `target` is `"full"` or a list of paths. A run may have `settings` on top of those of the case, `probes` instead of those of the case, and a `commandLineLimit`, the longest command line there may be.
- Expected: `steps` (`command`, `args`, `cwd` and, when they have a value, `env`, `shell` and `ignoreFailure`), `reportSearchDir`, `unionReports`, the `hint` shown when there is no report, and `probed`, the commands that were asked, in order.

### `watcher.json`

- `within`: whether a `path` is in a `directory`, or is it.
- `owners`: a `report`, its `format` when it is known, the `projects`, and the keys of those it belongs to.
- `resultsRoots`: a report and the directory its results count as being in. `unownedKeys`: the key of a report that belongs to no project.
- `paths`: a path something happened to, the folders that are open, and the folder it is in, the path relative to it and the name; `null` when the event is left out.
- `applied`: a report that was read, and whether it takes the place of what there was, with what is logged.
- `sequences`: the whole, from the event to the coverage. The times are milliseconds on a clock that starts at 0 and moves only between the events.

  | Event | What happens |
  |---|---|
  | `at`, `written`, `reads` | The file is created or changed. `reads` is what each reading of it gives from then on, the last one for all that follow: a report (`files` with their `[line, hits]`, `signature`, `dropped`) or an `error`; `takes` is how long the reading lasts. Without `reads`, it is not to be read |
  | `at`, `folder`, `holding` | A folder is created, or moved in, with files that were `written` before. Its event is the only one |
  | `at`, `deleted` | The file is deleted |
  | `at`, `run`, `target`, `report`, `until` | The project with this key is run until then, whole or in part, by the extension, and gives this report |
  | `at`, `found` | A search for projects ends with those of `projects` that have these keys. Before the first one, nothing is known; without any, all are known from the beginning |
  | `at`, `cleared` | The user clears the coverage |
  | `at`, `dispose` | The watcher ends |

  Expected: `reads`, the readings and when each begins; `log`; and `coverage`, what the store holds after each moment in which it changed: `[covered, total]` lines by key, and the `[line, hits]` of every file, over all the keys. Things that happen at the same time in different projects or results directories may come in any order; in one, they come in this order.

### `command-line.json`

Pure functions, the same on every platform.

- `quoteForCmd`: an argument quoted for `cmd.exe`, and `doubled`, with the second layer of carets that a shim of `node_modules/.bin` needs; `cost` is the length it is counted with when a long selection is split.
- `cmdCommandLine`: a command and its arguments, and what `cmd.exe` gets.
- `shellQuote`: an argument inside a script line, for `sh` (`expected`) and for `cmd.exe` (`windows`, here always there).
- `splitByCost`: `items` in groups that, with `base`, are not longer than `limit`.

## What is not here

- The conversion of the `.coverage` files of Python: the Visual Studio extension leaves these files alone.
- Running: processes, outcomes, run modes and what is said at the end of a run. Each engine has its own tests for that.
- What only one of the two editors has: its settings, commands and views.
