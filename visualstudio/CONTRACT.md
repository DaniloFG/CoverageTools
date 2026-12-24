# Contract of the Visual Studio extension

Temporary: it says who writes what while ten parts are written at the same time. It is deleted once the parts are together, and the `Phase` trait of the tests (section 5) with it.

- **What is built, and why**: the [design](../docs/superpowers/specs/2026-12-23-coverage-tools-visual-studio-design.md), in Portuguese. It is decided. A mistake of fact in it is reported, not discussed.
- **What an engine module does**: the TypeScript module named next to it in section 8. Same behaviour, same texts, same limits, except for what the tables say.
- **What a type promises**: its doc comment, as binding as its signature. It says which threads may call it, where its events are raised, what `null` means and what it throws. Read those of the types you write and of the types you use: this file does not repeat them.

## 1. Rules

1. **Every file has one owner.** Write the files of your part, and new ones only where section 8 says. Commit them by path, never with `git add .`.
2. **Frozen** are the shared files (section 7) and the signatures of the files marked *frozen* in section 8: names, parameters, types, nullability, attributes, GUIDs and ids, and what their doc comments promise. The bodies belong to the owner. A file marked *free* is used by no other part, so its owner may change its shape. *Written* means that the bodies are there too: the owner still ports the tests, and corrects the code if they fail.
3. **Nothing frozen is changed in silence.** That goes for signatures, shared files, project files, package versions and this contract. First look for a way that leaves it alone. If there is none, make the smallest change that works, keep the whole solution building, and put in your final report what it was, what it is now, why, and which parts it touches. A change that is not in a report is undone when the parts are joined.
4. **Not yours, whoever you are**: `visualstudio/tests/golden/` and `test/unit/golden*` (the TypeScript engine writes them), `visualstudio/tests/CoverageTools.VisualStudio.IntegrationTests/Harness/`, `visualstudio/probe/`, `visualstudio/publishManifest.json`, `scripts/`, and the VS Code extension (`src/`, `test/`). Report a mistake you find there. The few exceptions of M10 are in its section.
5. What is missing in another part is reported, not written. Until it is there, test against a stand-in (section 5).
6. **Two parts never create the same name.** Some folders and namespaces are shared by two or three parts. A new file there, and a new type, begins with the name of one of your files or with the prefix in section 8: `CoverageEngine.Runs.cs`, `DotnetMsBuild`, `NodeScripts`.

## 2. Commands

```sh
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

dotnet build visualstudio/CoverageTools.VisualStudio.sln          # everything; 0 warnings, 0 errors
cd visualstudio/tests/CoverageTools.Core.Tests
dotnet test -f net10.0 --filter "FullyQualifiedName~Core.Tests.Parsers"     # your folder, while you write
dotnet test --filter "Phase!=Integration"                                   # both runtimes, before you finish
```

- Warnings are errors, those of the analyzers included.
- On Linux the two `net472` test projects only compile. They run on Windows, in CI: say in your report what you could not run.
- Several agents share the machine. Stop only the processes you started, and leave the build servers alone. Temporary files stay outside the repository.

## 3. How the parts fit

```text
Visual Studio
 │
 ├─ CoverageToolsPackage: commands, options, output, task status center, roots, build before a run    M7
 │     │ StartAsync
 │     ▼
 │  CoverageToolsService : ICoverageToolsService      one instance, exported by MEF                    M7
 │     │         ▲
 │     │ Changed │ calls
 │     ▼         │
 ├─ CoverageToolWindow, CoverageControl, CoverageViewModel; ProjectPicker : IProjectPicker             M8
 └─ LineMarks, margin, background; UncoveredLineNavigator : IUncoveredLineNavigator                    M9

CoverageToolsService ─► CoverageEngine                                                                 M6
                          ├─ ProjectDiscovery ─► IDiscovery (M3) ─► IAdapter (M3, M4), IFileReader (M3)
                          ├─ Batch, RunQueue, ProjectRunner (M5) ─► IAdapter.PlanAsync, IProcessRunner (M5), IReportLoader (M2)
                          ├─ FileEvents ─► ReportWatcher ─► ReportBatcher ─► IReportLoader (M2)
                          └─ CoverageStore ─► CoverageSnapshot (M1)
```

The window and the editor turn a `CoverageSnapshot` into what they show with `CoverageTree`, `LineStatuses` and `CoverageFormat` (M1).

| What | Thread |
|---|---|
| Whatever reads the disk, starts a process or adds coverage up | The thread pool, never the UI thread |
| Members of `CoverageEngine` | Any; none of them waits |
| Events of `CoverageEngine`, and `IProgress<RunProgress>` | The thread pool, one call at a time, with no lock held |
| `ICoverageToolsService` | Any for its state and its calls; `Changed` is raised on the UI thread |
| View model, controls, marks, margin, background, navigator, picker, options page | The UI thread. What takes more than a few milliseconds is done on the pool, and comes back with the `JoinableTaskFactory` |

**`Logic/`.** What is in `src/CoverageTools.VisualStudio/Logic/` uses nothing of Visual Studio or WPF; `JoinableTaskFactory` is fine. The namespace follows the folder (`CoverageTools.VisualStudio.Logic.ToolWindow`). `CoverageTools.Core.Tests` compiles that folder, `Services/I*.cs`, `Ids.cs` and `AutomationIds.cs` itself, so all of it is tested on Linux. Decisions go there: what stays outside only calls Visual Studio, and draws.

**Where parts meet** there is an interface: `IAdapter`, `IFileReader`, `IDiscovery`, `IReportLoader`, `IProcessRunner`, `IProjectRunner`, `IAdmission`, `ICoverageSink`, `IFileEvents`, `IClock`, `ICoverageToolsService`, `IProjectPicker`, `IUncoveredLineNavigator`. The internal `EngineServices` of `CoverageEngine.cs` puts the real ones together, and tests replace them there.

## 4. Style

- English: code, comments, commit messages and what the user reads. Where the VS Code extension has the text, it is that text, word for word.
- A comment is for a constraint that the code does not show. Not what the next line does, not where the code came from, not which part wrote it.
- C# 12, file-scoped namespaces, `_camelCase` private fields, lines of at most 160 characters. `if (…) return …;` on one line is fine.
- A `using` and the plain name, never part of a namespace: `Adapters.PathKind` stops compiling when a test folder gets the name `Adapters`.
- Immutable types, `IReadOnlyList<T>` and the like in signatures. `null` means that there is none.
- **Engine**: `ConfigureAwait(false)` on every `await` (CA2007 is an error); a `CancellationToken` in what waits or runs for long; no `async void`, no `.Result`, no `.Wait()`. Catch an exception only where something can be done about it, by its type.
- **Visual Studio layer**: the threading analyzers (VSTHRD) are on. `SwitchToMainThreadAsync` before a service is used. What nobody awaits goes in `JoinableTaskFactory.RunAsync` with a `catch` of its own that writes to the output, never in `FileAndForget`, which sends telemetry. In our namespaces `VisualStudio` and `Package` are ours: write `Microsoft.VisualStudio.…` in full.
- No network, no telemetry, no static mutable state, no current directory, no new package.

## 5. Tests

**Write the test first.** The numbers next to the TypeScript tests in section 8 are how many `test` and `it` the file has at 05d65d8, a `test.each` counting as one; it becomes one `[Theory]`. Port each of them, except where the table leaves some out: the same thing is checked, not necessarily in the same way. If a file has more by now, port what is there. Test names are sentences with underscores; the classes are `<Module>Tests` and `<Module>GoldenTests`, in the folder of your part and the namespace of that folder.

**Golden files.** [golden/README.md](tests/golden/README.md) says what each section holds. Your tests run *every* case of the sections of your part, with every set of path rules the case is about. Never copy a case into a test, never change a file, never skip a case: a difference is mended in the C#.

```csharp
public class AttributionGoldenTests
{
    private const string File = "watcher.json";

    public static TheoryData<string> ResultsRoots => Golden.Names(File, "resultsRoots");

    [Theory]
    [MemberData(nameof(ResultsRoots))]
    public void Results_root(string name)
    {
        var @case = Golden.Case(File, "resultsRoots", name);
        foreach (var rules in Golden.RulesOf(@case))
            Golden.Equal(Golden.Expected(@case, rules), Attribution.ResultsRootOf(name, rules));
    }
}
```

What there is in `CoverageTools.Core.Tests/Support/`:

| | |
|---|---|
| `Golden` | `Names`, `Case`, `RulesOf`, `Expected` and `Equal`, as above. `Portable` puts the names of the places (`${root}`) and `/` into results that are paths, `Named` only the names, for the command lines of plans; `Place` is the path that a name stands for. `SettingsOf` makes the settings of a case, `ToCoverage` and `Of` turn coverage from and to the form of the files |
| `MemoryReader` | An `IFileReader` over files in memory, with the paths of either platform. `OfCase` has the files of a golden case. It counts what is read (`Read`) and searched (`Searched`) |
| `PlanCases` | `CheckAsync(section, name)`: one case of `plans.json`, whole, against the adapter that is to plan it. `Names(section, adapters)`: the cases of a section, or of those of some adapters |
| `ManualClock` | An `IClock` that the test moves; `Waiting` is the number of timers, 0 at rest |
| `MainThread.Run` | Runs a test on a thread that is a main thread to its `JoinableTaskFactory` |
| `FakeCoverageToolsService` | An `ICoverageToolsService` whose state the test sets; `Raise`, and what was asked of it in `Calls` |
| `TemporaryFolder`, `Repository` | A real folder that goes away with the test; the places of `samples/` and `test/fixtures/` |
| `[UnixFact]`, `[WindowsFact]` | A test that only makes sense on one system; it is skipped, not passed, on the other |
| `Phase` | See below |

`CoverageTools.VisualStudio.Tests` has `VisualStudioCollection`: `[Collection(VisualStudioCollection.Name)]` gives a test stand-ins for the services of Visual Studio, and it calls `GlobalServiceProvider.Reset()` first. `[WpfFact]` is for tests that make a control.

- **Nothing waits for real time.** Time comes from `IClock`; a wait for another thread or a process has a limit (`task.WaitAsync(…)`).
- Classes run in parallel. A test does not change environment variables, the current directory or anything static, and copies a sample before it runs it.
- Every test passes on Linux and on Windows.
- **`[Trait(Phase.Name, Phase.Integration)]`** goes on a test that needs what another part has not written yet. It has to compile, and it is run when the parts are joined. Say in your report how many there are.
- Budgets are tests too: the median of several runs, after one that does not count.

## 6. From TypeScript to C#: what goes wrong in silence

| TypeScript | C# |
|---|---|
| `$` in a regular expression | `\z`: `$` also matches before a last line feed. With the flag `m`, `(?=\n|\z)` |
| `.` | Stops at `\r`, `\u2028` and `\u2029` too: `[^\n\r\u2028\u2029]` |
| `\d`, `\w`, `\b`, `\s` | Know all of Unicode in .NET. Write `[0-9]` and `[A-Za-z0-9_]`; `\s` and `trim()` of JavaScript take `\uFEFF` and not `\u0085` |
| The flag `i` | `RegexOptions.IgnoreCase \| RegexOptions.CultureInvariant` |
| `sort()`, `<` between texts | `StringComparer.Ordinal`. `List.Sort` and `Array.Sort` are not stable; `OrderBy` is |
| `Map`, `Set` and objects | Keep the order of insertion; `Dictionary` and `HashSet` do not promise it. In an object, keys that are whole numbers come first, ascending |
| `Number(text)`, `parseInt` | `Number('')` is 0, `parseInt('12px')` is 12. Always `CultureInfo.InvariantCulture`, for numbers in texts too |
| `toFixed(2)` | Rounds the exact value of the double (`formatPercent` in the golden files) |
| `JSON.parse` | `StrictJson`. Newtonsoft alone takes comments, single quotes, a comma too many and `NaN`, and makes dates of texts |
| `path.*` | `PathRules`, never `System.IO.Path`, for every path of the workspace; `relativeWithin` is `RelativeWithin`. The platform is an argument, or `IFileReader.Rules`: never the machine |
| `setTimeout` | `IClock.After`. It calls back on a pool thread, so state needs a lock, and nobody is called back while it is held |
| One thread | Several. A check and the act that follows it can have something between them now |
| `AbortSignal` | `CancellationToken`. A run that is cancelled is an outcome, not an exception |
| A cache on the reader object (`WeakMap`) | `ConditionalWeakTable`, and a new `IFileReader` for each discovery, refresh and run |
| `fs.watch` of VS Code | `FileSystemWatcher` loses events when its buffer is full, and tells so once |

`netstandard2.0` has no `ProcessStartInfo.ArgumentList`, `Process.Kill(true)`, `WaitForExitAsync`, `Path.GetRelativePath`, `string.Contains(char)`, `Split(char)`, `Dictionary.TryAdd`, `GetValueOrDefault`, ranges or `Math.Clamp`. Write it with what there is: `Shared/Polyfills.cs` is not a place for more.

## 7. Shared files

They belong to nobody, are written, and are frozen. All are under `visualstudio/`.

| File | What it has | From |
|---|---|---|
| `src/CoverageTools.Core/Shared/PathRules.cs` | The path functions of Node, for both platforms | `node:path`, `src/paths.ts` |
| `src/CoverageTools.Core/Shared/PathSet.cs` | A set of paths, asked in constant time | |
| `src/CoverageTools.Core/Shared/Clock.cs` | `IClock`, `SystemClock` | timers |
| `src/CoverageTools.Core/Shared/StrictJson.cs` | JSON as `JSON.parse` takes it | |
| `src/CoverageTools.Core/Shared/Polyfills.cs` | The attributes the compiler wants; every `net472` project links it | |
| `src/CoverageTools.Core/EngineTypes.cs` | Roots, options, discovery status, `ICoverageSink` | `extension.ts` |
| `src/CoverageTools.Core/Adapters/AdapterTypes.cs`, `AdapterRegistry.cs` | `Project`, `RunTarget`, `RunPlan`, `IFileReader`, `IAdapter`, and the list of adapters | `adapters/types.ts`, `adapters/index.ts` |
| `src/CoverageTools.Core/Parsers/ReportTypes.cs` | Formats, `ParseContext`, `ParsedReport`, `IReportLoader`, the two exceptions | `parsers/types.ts`, `formatOf` of `parsers/load.ts` |
| `src/CoverageTools.Core/Runner/RunTypes.cs` | Outcomes, notices, progress, `IProcessRunner`, `IProjectRunner` | types of `runner/runProject.ts` and `runner/batch.ts` |
| `src/CoverageTools.VisualStudio/Ids.cs`, `AutomationIds.cs`, `PackageFiles.cs` | GUIDs and command ids; what UI Automation finds, and how it is named; the files next to the assembly | |
| `src/CoverageTools.VisualStudio/Services/I*.cs` | `ICoverageToolsService`, `IProjectPicker`, `IUncoveredLineNavigator` | |
| `CoverageTools.VisualStudio.sln`, `Directory.Build.*`, `.editorconfig`, `.gitignore` | The build, with one version of each package | |
| The `.csproj` of `CoverageTools.Core`, `CoverageTools.Core.Tests` and `CoverageTools.VisualStudio.Tests` | The other two are M10's | |
| `tests/CoverageTools.Core.Tests/Support/`, `Shared/`; `tests/CoverageTools.VisualStudio.Tests/Support/` | The helpers above, and the tests of the shared files. `CommandTableTests` ties the `.vsct` to `Ids.cs` | |
| `CONTRACT.md` | This | |

## 8. The parts

Paths are inside `src/CoverageTools.Core/` for M1 to M6 and `src/CoverageTools.VisualStudio/` for M7 to M9. The TypeScript modules are in `src/`, their tests in `test/unit/` unless it says otherwise.

### M1. Model

| File | | From | Tests | What changes |
|---|---|---|---|---|
| `Model.cs` | frozen, written | `model.ts` | model 8 | Arrays of records instead of arrays of numbers; the summary is computed once |
| `FileBuilder.cs` | frozen, written | `model.ts` | | |
| `Merge.cs` | frozen, written | `merge.ts` | merge 8, not those about slices | No slices: it never runs on the UI thread |
| `Glob.cs` | frozen, written | `glob.ts` | glob 10, not `expandBraces` and `oneGlob` | `GlobSet` is new. What only served the matcher of VS Code is not ported |
| `Settings.cs` | frozen, written | `settings.ts` | settings 4 | No `**/.coverage` among the default globs. Compared by value |
| `CoverageStore.cs` | frozen; `CoverageSnapshot`, `CoveredFile`, `ProjectCoverage` written | `store.ts` | store 14, storeSummary 3 | One immutable `Snapshot()` instead of `merged`, `totals`, `totalsOf`, `summary`, `summaryOf` and `keys` |
| `Format.cs` | frozen | `format.ts` | format 10 | The mode `other` of the golden files is `TotalCoverage` |
| `Picker.cs` | frozen | `picker.ts` | picker 5 | |
| `LineStatus.cs` | frozen | new; `details.ts` is what comes closest | details 7, what is about lines | The state of each line, with its counts, and the next and previous line that is not covered |
| `CoverageTree.cs` | frozen | new | | The tree of the window: folders with one child joined to it, order, filter, totals, visible rows |

- **Tests** in `Core.Tests/Model/` (`ModelGoldenTests.cs` and `CoverageSnapshotTests.cs` are there). New files: in the root of the engine, beginning with the name of one of the above.
- **Golden**: `model.json`, `merge.json`, `glob.json` (not `expandBraces`, `oneGlob`), `format.json`, `settings.json`, `picker.json`. Still without a test: `merge.json` `store`, and all of `format.json` and `picker.json`.
- **The store** tells nobody when nothing changes: an empty project replaced by nothing, a union that adds nothing to a project that is there, a clear of what is not there. Of two replacements of a project at once, the one that started last stays. A union starts over when its project changed meanwhile. A file that no project changed keeps its `CoveredFile` object from one snapshot to the next: the window and the editor compare them. A listener that fails does not stop the others, and is reported once (`A coverage listener failed: …`).
- **Budgets**: `CoverageTree`, 100 ms for each operation on 10,000 files. From `test/perf/ingest`: 5,000 files of 200 lines take less than 50 MB, and a union and a snapshot of them are measured.

### M2. Readers

| File | | From | Tests | What changes |
|---|---|---|---|---|
| `Parsers/ReportLoader.cs` | frozen | `parsers/load.ts` | parsers/load 16 | |
| `Parsers/Cobertura.cs` | free | `parsers/cobertura.ts`, `parsers/xml.ts` | parsers/cobertura 16, parsers/xml 6 | `XmlReader` with `DtdProcessing.Ignore`, as by default it refuses a `DOCTYPE`, and no `XmlResolver` |
| `Parsers/Istanbul.cs` | free | `parsers/istanbul.ts` | parsers/istanbul 13 | |
| `Parsers/Lcov.cs` | free | `parsers/lcov.ts` | parsers/lcov 13 | |
| `Parsers/ReportPaths.cs` | free | `parsers/paths.ts` | parsers/paths 15 | |
| `Parsers/FileCollector.cs` | free | `parsers/collect.ts` | | |

- **Tests** in `Core.Tests/Parsers/` (`ReportFormatsTests.cs` is there), with nativeTotals 6 (`test/fixtures/native/`). New files: in `Parsers/`. Not ported: `src/worker/`, as there is a thread pool.
- **Golden**: `parsers.json`. The rules of `cobertura`, `istanbul` and `lcov` are those of their `context`, POSIX when it has none. `NotCoverageReportError` is `NotCoverageReportException`, `ReportParseError` is `ReportParseException`. `load` needs a real folder: `Golden.Portable` takes its path as the root.
- A report is hostile input: big, cut short, of another tool, with paths that lead out. Reading stops when the token says so.
- **Budget**: a report of 5,000 files of 200 lines, made as `scripts/gen-big-report.mjs` makes it, measured in time and memory.

### M3. .NET and discovery

| File | | From | Tests | What changes |
|---|---|---|---|---|
| `Adapters/DotnetProjectFacts.cs` | frozen | `adapters/dotnetShared.ts` | adapters/dotnetShared 32 | `usesMtp` is `UsesTestingPlatform` |
| `Adapters/DotnetSource.cs` | free | `adapters/dotnetShared.ts` | (the same) | |
| `Adapters/DotnetVstestAdapter.cs` | name frozen | `adapters/dotnetVstest.ts` | adapters/dotnetVstest 8 | |
| `Adapters/DotnetMtpAdapter.cs` | name frozen | `adapters/dotnetMtp.ts` | adapters/dotnetMtp 8 | |
| `SolutionFiles.cs` | frozen | `projectsInSolution` of `adapters/dotnetShared.ts` | (dotnetShared) | Reads `.slnf` too |
| `DiskReader.cs` | frozen | `vscode/fsReader.ts` | e2e/nodeFsReader 1 | Walks the disk itself; an excluded folder is not entered |
| `Discovery.cs` | frozen | `discovery.ts`, `vscode/runnablePaths.ts` | discovery 33, vscode/runnablePaths 4 | See below |

- **Tests** in `Core.Tests/Dotnet/` and `Core.Tests/Projects/`; a folder named `Discovery` would hide the class. New files: in `Adapters/` with the prefix `Dotnet`, in the root of the engine beginning with `Discovery`, `Disk` or `Solution`.
- **Golden**: `dotnet.json`; `discovery.json` `samples`, `scenarios` and `markers`, those that need the adapters of M4 as `Phase.Integration`; `plans.json` `dotnet`, and the cases of `samples` whose `adapter` is `dotnet-…`.
- **Discovery** also has what VS Code did not need: `DotnetProjects`, the only .NET projects that count when a solution is open; `DotnetOnly` folders, where nothing else is looked for; the path of the open solution, which runs everything in it; `.slnf` as a marker file. It runs on one pool thread and does not yield. `TestFileCache` spares reading a test file that was not written since.
- **Budget**, from `test/perf/discovery`: 20,000 files and 30 projects take one search for each folder, and read only the `.cs` files of test projects and the files that define projects.

### M4. Node, Python and commands

| File | | From | Tests | What changes |
|---|---|---|---|---|
| `Adapters/NodeShared.cs` | free | `adapters/nodeShared.ts` | adapters/nodeShared 11 | |
| `Adapters/JestAdapter.cs` | name frozen | `adapters/jest.ts` | adapters/jest 12 | |
| `Adapters/VitestAdapter.cs` | name frozen | `adapters/vitest.ts` | adapters/vitest 14 | |
| `Adapters/NodeGenericAdapter.cs` | name frozen | `adapters/nodeGeneric.ts` | adapters/nodeGeneric 16 | |
| `Adapters/PythonAdapter.cs` | name frozen | `adapters/python.ts` | adapters/python 29, not those about the interpreter selected in the Python extension | There is no such extension: the setting, then the environment of the project, then the one of the system |
| `Adapters/CustomAdapter.cs` | name frozen | `adapters/custom.ts` | adapters/custom 5 | Discovery makes its projects, with `Project.ForCommand` |

- **Tests** in `Core.Tests/Adapters/`. New files: in `Adapters/`, with the prefix `Node`, `Jest`, `Vitest`, `Python` or `Custom`.
- **Golden**: `plans.json` `node`, `scripts`, `python`, `custom` and the cases of `samples` that are not .NET; `discovery.json` `nodeTools`; `command-line.json` `shellQuote`, `splitByCost`, and `cost` of `quoteForCmd` (`NodeShared.ArgumentCost`).
- Hints are word for word those of the golden files, but for the name of the output: where they say `"Coverage Tools" output channel`, which is that of VS Code, the hint says `Coverage Tools output`. `PlanCases` expects it so.
- `Project.WorkspaceFolder` is where a search upwards stops (a lock file, a pytest configuration).

### M5. Running

| File | | From | Tests | What changes |
|---|---|---|---|---|
| `Runner/WindowsCommandLine.cs` | frozen, written | `runner/exec.ts` | runner/exec 14, what is about quoting | |
| `Runner/ProcessRunner.cs` | frozen | `runner/exec.ts` | runner/exec 14 | A job object on Windows, see below |
| `Runner/ProcessEnvironment.cs` | free | new | | What `devenv.exe` sets for itself does not reach the tools |
| `Runner/RunQueue.cs` | frozen | `runner/queue.ts` | runner/queue 9 | Each job has its own token too |
| `Runner/Capacity.cs` | frozen | `runner/capacity.ts` | runner/capacity 11 | `GlobalMemoryStatusEx`, and `MemAvailable` of `/proc/meminfo` |
| `Runner/RunSuppressions.cs` | frozen | `runner/suppression.ts` | runner/suppression 6 | |
| `Runner/ProjectRunner.cs` | frozen | `runner/runProject.ts` | runner/runProject 27 | A report left from before is told by its time and size, as there is no inode |
| `Runner/Batch.cs` | frozen; `LineLogger` free | `runner/batch.ts` | runner/batch 23 | The class `RunProgress` is `ProgressText`; `RunProgress` is what `IProgress` gets |

- **Tests** in `Core.Tests/Runner/` (`WindowsCommandLineTests.cs` is there, with `quoteForCmd` and `cmdCommandLine` of the golden files). New files: in `Runner/`.
- **Processes on Windows.** Cancelling, or the end of `devenv.exe`, ends the whole tree at once; what a run leaves on purpose when it ends well (the build servers of .NET) stays. `.cmd` and `.bat` files, and the names `npm`, `npx`, `pnpm` and `yarn`, go through `cmd.exe /d /s /c`. Elsewhere a process is asked to end first, with `killGrace`. The exit code of a process that was killed is `null`.
- **Limits** are those of `runner/runProject.ts`: how deep and in which folders reports are searched for, how much output is kept to look for a threshold, the prefix of the temporary folder. The roots of a report are the folder of the project, the one above it, and those of the workspace.
- What a tool prints is UTF-8, and a character may come in two chunks.

### M6. Watcher and facade

| File | | From | Tests | What changes |
|---|---|---|---|---|
| `Watcher/FileEvents.cs` | free | `vscode/fileEvents.ts` | vscode/fileEvents 6 | `FileSystemWatcher`; `Lost` when its buffer was full |
| `Watcher/ProjectDiscovery.cs` | free | `vscode/projects.ts` | vscode/projects 8 | |
| `Watcher/ReportWatcher.cs` | free | `vscode/reportWatcher.ts` | vscode/reportWatcher 20, not those about `.coverage` and trust | `.coverage` files are left alone, whatever the globs say |
| `Watcher/ReportBatcher.cs` | free | `watcher/batcher.ts` | watcher/batcher 14 | |
| `Watcher/Attribution.cs` | free | `watcher/attribution.ts`, `ownerKeyOf` of `vscode/reportWatcher.ts` | watcher/attribution 8 | `isWithin` is `PathRules.IsWithin`, for paths that are normalized: normalize first |
| `Watcher/ReportIngestion.cs` | free | `watcher/apply.ts` | watcher/apply 2 | |
| `WorkspaceSettings.cs` | frozen | `vscode/config.ts` | | `.vscode/settings.json`, read with its comments and commas too many; the keys below |
| `CoverageEngine.cs` | frozen; `EngineServices` free | `extension.ts`, `vscode/commands.ts`, `vscode/publisher.ts` | smoke 7, vscode/publisher 11, what is about the 150 ms | See below |

- **Tests** in `Core.Tests/Watcher/`, `Core.Tests/Engine/` and `Core.Tests/EndToEnd/`. New files: in `Watcher/`, and in the root of the engine beginning with `CoverageEngine` or `WorkspaceSettings`. Not ported: `watcher/coveragepy.ts`, `vscode/pythonExtension.ts`, workspace trust.
- **Golden**: `watcher.json`, all of it but `within`, which `Shared/` has. `sequences` runs a `ReportWatcher` with a `ManualClock`, and the runs in it go through the real `ProjectRunner`.
- **Keys** of `.vscode/settings.json`, all with the prefix `coverageTools.`: `run.mode`, `run.maxParallel`, `watch.enabled`, `watch.globs`, `exclude`, `nestedProjects`, `dotnet.collector`, `dotnet.extraArgs`, `node.extraArgs`, `python.interpreter`, `python.extraArgs`, `commands`. The file is read in each root. A `DotnetOnly` root without one has the settings of the folder of the solution.
- **The facade** says what `vscode/commands.ts` and `extension.ts` say, in `NoticeRaised` and `OutputWritten`: no projects, nothing to run here, a run that waits, what was loaded, what failed. Lines of a run are tagged with the name of its project in parallel mode. `LoggedRunAsync` and `Batch.Notices` have the rest.
- **End to end**, on copies of `samples/` with the real tools, from `test/e2e/` (`npm ci` in the root of the repository brings `c8`, and `node scripts/setup-samples.mjs` what the samples need): dotnetMtp 4, dotnetVstest 4, jest 3, nodeGeneric 3, parallel 3, parity 5, python 7, vitest 5. All of it is `Phase.Integration`.
- **Budgets**, from `test/perf/watch` and `test/perf/activation`: 50,000 events that matter to nobody take less than 100 ms, without touching the disk or starting a timer; at rest there is no timer.

### M7. Package

| File | | From | What it does |
|---|---|---|---|
| `CoverageToolsPackage.cs` | attributes frozen | `extension.ts` | Loads in the background with a solution or a folder |
| `CoverageToolsPackage.vsct` | written | `package.json` | The commands, their places, keys and names; checked with the compiler of Visual Studio (section 9) |
| `Services/CoverageToolsService.cs` | frozen | `extension.ts`, `vscode/commands.ts` | A thin shell, exported by MEF, over what you write in `Logic/Services/` |
| `Commands/PackageCommands.cs`, `Commands/SolutionExplorerSelection.cs` | free | `vscode/commands.ts` | |
| `Options/OptionsPage.cs` | free | `vscode/config.ts`, `package.json` | Names and descriptions are those of `package.json`, without what is about `.coverage` and the Python extension |
| `Output/OutputPane.cs`, `Progress/TaskCenterProgress.cs` | free | `extension.ts` | |
| `Workspace/SolutionRoots.cs`, `Workspace/RunPreparation.cs` | free | new | The roots of what is open; save all, and wait for the build that runs |

- **Tests** in `Core.Tests/Logic/Services/`, `Commands/`, `Options/` and `Workspace/`, and in `VisualStudio.Tests/Package/` (`CoverageToolsPackageTests.cs` is there). New files: in the folders above, and in the same names under `Logic/`.
- `DialogPage` saves a property through its type converter: a list of texts needs one of its own.
- **Choosing projects.** The picker gives the keys and the mode. The mode is an option of the user: save it, then pass it to `RunProjectsAsync`. The keys are remembered for each solution, and only when fewer than all were chosen.
- `TaskCenterProgress` is an `ITaskHandler` of `IVsTaskStatusCenterService`, which can be cancelled.
- A path of Solution Explorer comes from `IVsProject.GetMkDocument`; `visualstudio/probe/` does it. The menus of the Folder View are not in the `.vsct`: their ids are in no package we compile against.
- **Budgets**: 50 ms on the UI thread to load; `BeforeQueryStatus` only looks at what is in memory; no timer at rest.

### M8. Window

| File | | From | What it does |
|---|---|---|---|
| `ToolWindow/CoverageToolWindow.cs` | GUID and constructor frozen | | The pane, with its toolbar and its search box |
| `ToolWindow/CoverageControl.cs` | free | | WPF in C#, without XAML |
| `ToolWindow/PercentBar.cs` | free | | Has its property, not its drawing |
| `ToolWindow/ProjectPicker.cs` | free | `vscode/projectPicker.ts` | The dialog, over `Picker.Rows` |
| `Logic/ToolWindow/CoverageViewModel.cs` | free | `vscode/statusBar.ts` | All that the window shows and does |

- **Tests** in `Core.Tests/Logic/ToolWindow/` and `VisualStudio.Tests/ToolWindow/`; port vscode/projectPicker 8. New files: in the two folders above.
- Percentages are those of lines (`DisplayedPercent.Statement`).
- The ids and names of `AutomationIds.cs` are what the tests in Visual Studio find the window by.
- Colours are those of the theme, taken by key, and the window follows a change of it.
- **Budget**: 10,000 files are on the screen 200 ms after the coverage changes, with no element for a row that is out of sight.

### M9. Editor

| File | | What it does |
|---|---|---|
| `Editor/CoverageFormats.cs` | names of the formats frozen | The three colours, in Fonts and Colors; users keep theirs under these names |
| `Editor/LineMarks.cs` | free | The marks of one document, which go where their lines go. A line that is deleted loses its mark; one that is edited keeps it, as in VS Code and as in a file newer than the run |
| `Editor/CoverageMarginProvider.cs`, `Editor/CoverageMargin.cs` | free | The strip beside the lines, and its tooltip |
| `Editor/CoverageBackground.cs` | free | The background of the lines, when the option asks for it |
| `Editor/UncoveredLineNavigator.cs` | free | To the next and the previous line that is not covered |

- **Tests** in `Core.Tests/Logic/Editor/` and `VisualStudio.Tests/Editor/`. New files: in `Editor/` and `Logic/Editor/`.
- `visualstudio/probe/ProbeExtension/ProbeMargin.cs` is a margin in the same place, and its test passes in Visual Studio 2022 and 2026. A `FrameworkElement` has to create its automation peer (`OnCreateAutomationPeer`) to be found by `AutomationIds.Margin`.
- **Budget**: drawing touches only the lines in sight, and a key that is typed adds no work that grows with the file.

### M10. Delivery

| What | Where |
|---|---|
| The extension's project | `src/CoverageTools.VisualStudio/CoverageTools.VisualStudio.csproj`: what makes the `.vsix` is at its end, and only on Windows |
| Manifest, icon, licence, `c8` with what it needs | `src/CoverageTools.VisualStudio/source.extension.vsixmanifest` and next to it. There is a first manifest, without which nothing builds on Windows: it has the identity, the versions and the assets. `PackageFiles.C8Bin` says where `c8` is found |
| Tests in the real Visual Studio | `tests/CoverageTools.VisualStudio.IntegrationTests/`, with its `.csproj` and without `Harness/` |
| Documents | `README.md` (the page on the Marketplace), `CHANGELOG.md` and `CONTRIBUTING.md`, in `visualstudio/` |
| Workflows | `.github/workflows/visualstudio.yml`, the publishing one, and the job of the C# tests in `ci.yml` |

- `scripts/check-vsix.mjs` and the other `scripts/visualstudio-*.mjs` say what the package, the version and the changelog must be like, and `.github/workflows/visualstudio.yml` how it is tested today, with the probe. The probe goes away when the extension takes its place there: that is yours too.
- Visual Studio gives the location of the assembly of an extension in lower case (`visualstudio/probe/ProbeTests/ProbeTests.cs`): a test compares paths next to it without case.
- What to test in Visual Studio: section 7 of the design, and what there is of it in `test/ui/` (run 12, watch 8, publish 5).
- The scripts are finished: a change they need is reported, as any other.

## 9. Tools at hand

- **What an assembly of Visual Studio has.** The packages are in `~/.nuget/packages`, most with their XML documentation: `microsoft.visualstudio.*/17.0.32112.339/lib/net472`, those of the editor `microsoft.visualstudio.text.*/17.0.491`. ILSpy: `/tmp/claude-0/s/129348427146/scratchpad/contrato/tools/ilspycmd -t <Type> <dll>`.
- **The `.vsct`**, with the compiler of the SDK, on Linux: `dotnet /tmp/claude-0/s/129348427146/scratchpad/contrato/vsct/Check/bin/Debug/net8.0/Check.dll <file.vsct>`.
- **The manifest**, against its schema: `xmllint --noout --nonet --schema ~/.nuget/packages/microsoft.vssdk.buildtools/18.13.1091/tools/vssdk/schemas/PackageManifestSchema.xsd <file>`.
- **What works in the real Visual Studio**: `visualstudio/probe/`, a small extension with a command, a window, a margin and loose files, which runs in CI on 2022 and 2026.
- learn.microsoft.com and marketplace.visualstudio.com cannot be reached from here.
