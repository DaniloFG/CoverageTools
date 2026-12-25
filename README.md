# Coverage Tools

**See the test coverage of your whole workspace at once, in VS Code's native coverage UI.**

See [What's included](#whats-included) and [CHANGELOG.md](CHANGELOG.md).

There is also one for Visual Studio 2022 and 2026:
[Coverage Tools for Visual Studio](https://marketplace.visualstudio.com/items?itemName=DaniloFG.coverage-tools-visual-studio)
([what it does](visualstudio/README.md)).

## The problem

VS Code can show test coverage natively: the **Test Coverage** view, a
percentage and a red/yellow/green bar per file, and covered/uncovered lines in
the editor. But it shows **one test run at a time**. In a workspace with
several projects, or several folders (multi-root), running coverage for
project B makes project A's coverage disappear. To know where the whole
workspace stands you have to keep re-running and switching between projects.

## What Coverage Tools does

Coverage Tools is an **accumulator**. It keeps the coverage of every project
in your workspace in memory and shows all of it together through the same
native UI, whatever mix of .NET, Node, and Python projects you have open:

```
TEST COVERAGE
▾ api            (workspace folder 1, .NET)
    Services/OrderService.cs      █████████░  91%
    Services/TaxService.cs        ███░░░░░░░  34%
▾ web            (workspace folder 2, Node)
    components/Cart.tsx           ████████░░  80%
▾ jobs           (workspace folder 3, Python)
    jobs/cleanup.py               ██████░░░░  62%
```

- **Accumulates across projects.** Running one project updates only that
  project's numbers. Everything else stays on screen.
- **Looks native, because it is.** It publishes through VS Code's Testing API:
  per-file and per-folder percentages, coverage bars, and line-by-line
  highlighting in the editor. Bar colors follow VS Code's own
  `testing.coverageBarThresholds` setting.
- **Picks up coverage runs automatically.** Run your tests with coverage from
  the terminal, a task, or a script, and the result is loaded as soon as the
  report is written.
- **Runs the projects you choose.** `Run Coverage...` lists the test projects
  of the workspace and runs the ones you tick. In a workspace with dozens of
  projects you run the three you are working on, not all fifty.
- **Runs everything in one go, when you want that.** `Run All Coverage` runs
  every test project in the workspace.
- **Goes easy on your machine.** Projects run one at a time by default.
  Parallel runs are opt-in, and sized to the processor cores and free memory
  the computer actually has. See [Sequential or parallel](#sequential-or-parallel).
- **Runs just what you point at.** Right-click a test project, a folder, or a
  test file in the Explorer to run coverage for that target only. The menu
  item appears only where there are tests to run.
- **Stays out of your way.** Built to be very light: it does nothing at
  startup, nothing while idle, and reads reports off the main extension
  thread. See [Lightweight by design](#lightweight-by-design).
- **Shows your tool's own numbers.** The covered and total counts are the ones
  the test tool reports: `dotnet test` with coverlet or Microsoft's collector,
  `node --test`, Jest, Vitest, c8. See
  [The same numbers as your tools](#the-same-numbers-as-your-tools).
- **Stays until you replace it.** Coverage remains displayed until a new
  coverage run updates it or VS Code restarts. Nothing is saved between
  sessions.

## Supported test stacks

Coverage Tools adapts to what it finds. It does not assume a project layout,
a `test` script, or a particular coverage package.

| Ecosystem | Test tool | How the extension runs it | Run a single file or folder |
|-----------|-----------|---------------------------|-----------------------------|
| .NET (C#) | VSTest test projects (xUnit, NUnit, MSTest) | `dotnet test` with the coverage collector the project has (coverlet's collector or coverlet.msbuild), otherwise the collector that ships with the test SDK | Yes, by test class |
| .NET (C#) | Microsoft.Testing.Platform test projects (MSTest, NUnit, xUnit v3, TUnit) | `dotnet run` of the test project with `--coverage` | Yes, by test class (xUnit v2 on the platform: whole project only) |
| Node | Jest | the `test` script if it runs Jest, otherwise Jest directly, with coverage on | Yes |
| Node | Vitest | the `test` script if it runs Vitest, otherwise Vitest directly, with coverage on | Yes |
| Node | `node --test` | the `test` script with Node's own coverage on (`--experimental-test-coverage`); under the bundled c8 before Node 20.11 | No, whole project only |
| Node | Anything else (Mocha, AVA, Jasmine, tap, …) | the `test` script wrapped in a bundled [c8](https://github.com/bcoe/c8) | No, whole project only |
| Python | pytest or `unittest` | pytest-cov if installed, otherwise coverage.py | Yes |

Single projects and monorepos both work without configuration. When test
projects are nested, the inner ones are run by default; set
`coverageTools.nestedProjects` to `outer` if your root project runs
everything. For anything the table does not cover, give the extension your own
command per project with the `coverageTools.commands` setting.

Coverage runs made outside the extension are detected by the report they
write, whatever tool wrote it:

| Report | Format | Typically written by |
|--------|--------|----------------------|
| `**/TestResults/**/*.cobertura.xml` | Cobertura | `dotnet test` with a collector |
| `**/coverage/coverage-final.json` | Istanbul JSON | Jest, Vitest, nyc, c8 |
| `**/coverage/lcov.info` | LCOV | Jest, Vitest, nyc, c8, `node --test` |
| `**/coverage/cobertura-coverage.xml` | Cobertura | Jest, Vitest, nyc, c8 |
| `**/coverage.xml` | Cobertura | pytest-cov, coverage.py |
| `**/coverage.lcov` | LCOV | pytest-cov, coverage.py |
| `**/.coverage` | coverage.py data | `pytest --cov`, `coverage run` |

A test run only produces data if it writes one of these. A plain
`dotnet test`, `yarn test`, or `pytest` without coverage options is ignored.
When projects of different stacks share a folder, the name of a report says
which of them it belongs to.

## Usage

The screenshots below are real captures of the extension running on the
sample workspace in this repository (`samples/`: a Jest, a pytest and a .NET
project). `npm run screenshots` takes them again.

1. **Choose what to run.** Click the Coverage Tools button in the title of
   the Testing view, or run `Coverage Tools: Run Coverage...` from the Command
   Palette. Tick the test projects you want and press Enter. Nothing is ticked
   the first time; after that, the projects you ran last time come ticked.
   Type to filter the list by name, path or test stack. A workspace with a
   single test project has nothing to choose from: it just runs.

   ```
   Run Coverage: one project at a time (lighter on CPU and memory)   [▶▶] [⇄]
   Tick the test projects to run coverage for
     ── api ────────────────────────────────────────────
     ☑ Orders.Tests     Orders.Tests/Orders.Tests.csproj · .NET
     ☐ Billing.Tests    Billing.Tests/Billing.Tests.csproj · .NET
     ── web ────────────────────────────────────────────
     ☐ cart             packages/cart/package.json · Vitest
   ```

   The two buttons in the title run every project (`▶▶`) and switch between
   sequential and parallel runs (`⇄`).

   **Or run everything.** `Coverage Tools: Run All Coverage` (Command Palette,
   or the `...` menu of the Testing view) runs every test project in the
   workspace without asking. The Test Coverage view fills in as each finishes.

   ![The Command Palette with "Coverage Tools: Run All Coverage" highlighted, over the Explorer of the sample workspace](docs/images/01-run-all.png)

2. **Read the result.** The Test Coverage view lists every covered file from
   every project, with its percentage and bar.

   ![The Test Coverage view listing Calculator.cs, calc.js and calc.py from the .NET, Jest and pytest samples, with percentages and coverage bars](docs/images/02-coverage-view.png)

3. **See it line by line.** Open any listed file to see covered and uncovered
   lines in the editor. Run `Test: Toggle Inline Coverage` to highlight them
   inside the code, with hit counts.

   ![Calculator.cs open with inline coverage: covered lines in green with hit counts, the uncovered division-by-zero branch in red](docs/images/03-line-detail.png)

4. **Run one target.** Right-click a test project, a folder, or a test file in
   the Explorer and choose `Run Coverage Here`.

   ![The Explorer context menu of calc.test.js with "Run Coverage Here" highlighted](docs/images/04-explorer-menu.png)

5. **Or just use your terminal.** Run your tests with coverage as you always
   do. The view updates when the report is written.

   ![The integrated terminal after "yarn test --coverage" in the Jest sample, with the Test Coverage view showing calc.js at 100%](docs/images/05-terminal-detection.png)

6. **Bring it back.** The status bar shows the accumulated total. If another
   extension's test run replaces the display, click that item, or run
   `Coverage Tools: Show Coverage`.

   ![The bottom of the VS Code window, with the Coverage Tools total of 88.24% in the status bar](docs/images/06-status-bar.png)

## Commands

| Command | Where | What it does |
|---------|-------|--------------|
| `Coverage Tools: Run Coverage...` | Command Palette, Testing view title button | Lists the discovered test projects and runs coverage for the ones you tick |
| `Coverage Tools: Run All Coverage` | Command Palette, Testing view `...` menu | Runs coverage for every discovered test project |
| `Coverage Tools: Run Coverage Here` | Explorer right-click menu | Runs coverage for the selected project, folder, or test file |
| `Coverage Tools: Show Coverage` | Command Palette, status bar | Brings the accumulated coverage back on screen |
| `Coverage Tools: Clear Coverage` | Command Palette | Empties the accumulated coverage and closes the native view |

A status bar item shows the accumulated total and whether a run is in
progress. The total is computed exactly as the Test Coverage view computes the
percentage of a row, with the same two decimals. Its tooltip lists the total
of each project with its counts (`128/223 statements/lines, 39/84 branches,
20/28 functions`), to compare with what the tool printed.

## The same numbers as your tools

The counts come from the report of your own test tool, and nothing is added,
merged or left out on the way. An end-to-end test runs each tool by hand and
through the extension and requires equal counts.

| Tool | The percentage shown is its | Also counted |
|------|-----------------------------|--------------|
| `dotnet test` with coverlet | Line | Branch, Method |
| `dotnet test` or a test application with Microsoft's code coverage | Line | Branch, methods listed in the report |
| `node --test` | line % | branch %, funcs % |
| Jest, Vitest, c8, nyc (JSON report) | % Stmts | % Branch, % Funcs |
| Any tool that writes LCOV | Lines | Branches, Functions |

- **One metric, not a mix.** VS Code by default adds statements, branches and
  functions into one percentage, which no tool prints. The extension changes
  that default to the statement (line) percentage. If you set
  `testing.displayedCoveragePercent` yourself, your value wins.
- **Generated code counts** when the tool counts it (for example the code of a
  .NET source generator). Such files are listed although they are not on disk,
  so they cannot be opened. To leave them out, exclude them in the tool, and
  both numbers change together.
- **Rounding.** VS Code rounds to two decimals; coverlet and Istanbul cut
  (57.399% reads 57.40% in VS Code and 57.39% in coverlet). The counts are equal.
- **Several test projects over the same code** are combined, so a line counts
  as covered when any of them ran it. Each project's own numbers are in the
  tooltip of the status bar item. Cobertura reports say how many branches of a
  line ran, not which, so the combined branch count can be lower than the real one.

## Sequential or parallel

By default test projects run **in sequence**, one at a time. A test run is
heavy: it builds, starts test hosts or workers and often uses every core by
itself. Running one at a time keeps the editor responsive and is the right
choice on a computer with few processor cores or little memory.

You can choose **parallel** runs instead, with the switch button of the
`Run Coverage...` list or the `coverageTools.run.mode` setting. Parallel is
faster, and every extra run takes its own share of processor and memory, so the
extension sizes it to the machine rather than starting everything at once:

- **By processor.** At most half the cores run at a time, and never more than
  4 (or the number you set in `coverageTools.run.maxParallel`). The other half
  stays free for the editor and for the cores each test run uses on its own.
- **By memory.** There are never more runs than the free memory holds, at
  1.5 GB per run, measured before the runs start. While less than 1 GB is
  free, no further run starts next to the ones running.
- **On a small machine it is sequential anyway.** With one or two cores, or
  without memory to spare, parallel mode runs one project at a time and says
  so in the `Coverage Tools` output.
- **.NET projects run one after another** in either mode. Each run builds the
  projects it references, and two builds of the same referenced project at
  once fail on locked files. In parallel mode they still overlap with Node and
  Python projects.
- Two runs in the same project directory never overlap.
- In the `Coverage Tools` output, each line a parallel run prints starts with
  `[project name]`, so interleaved runs can be told apart.

Cancelling the progress notification stops every run under way and empties the
queue, in both modes.

## How accumulation works

- A **full run of a project** replaces that project's data.
- A **partial run from the right-click menu** (a folder or a single test file)
  adds to that project's data, so nothing already covered is lost.
- If two test projects cover the same source file, their counts are combined
  in the display.
- A coverage run detected from outside the extension is treated as a full run
  of its project.

## Lightweight by design

Being light is a core requirement, not an afterthought. The extension is
built to these rules, and an automated performance suite checks every change
against them:

- **No startup cost.** It activates after VS Code has finished starting, and
  reads no files, starts no timer and creates no watcher when it does.
  Measured on a development machine: 12 to 16 ms to load and activate (the
  activate call itself takes under 2 ms).
- **Truly idle.** No timers, no worker threads and no periodic scans at rest.
  It listens to VS Code's file-change notifications through one watcher per
  workspace folder; 50,000 unrelated file events cost about 24 ms in total.
- **Background discovery.** Finding your test projects happens in small steps
  after startup, and only the affected part is redone when something changes.
  Discovering 30 projects among 20,000 files blocks the extension host for at
  most about 13 ms at a time.
- **Reports are read off the main thread.** Coverage reports are parsed in a
  worker. A 54 MB Cobertura report of 5,000 files blocks the extension host
  for at most about 35 to 45 ms at a time, and holding it accumulated and
  published takes about 32 MB of memory, which stays flat across repeated
  re-runs.
- **Detail on demand.** Only per-file totals are published. Line-by-line
  detail is loaded when you open a file.
- **One run at a time, unless you ask.** Test runs are separate processes,
  queued so your machine stays usable. Parallel runs are opt-in and limited to
  the cores and free memory of the machine.
- **Small.** The bundled code is about 100 KB.
- **No telemetry and no network access.**

## Settings

| Setting | Default | Purpose |
|---------|---------|---------|
| `coverageTools.run.mode` | `sequential` | Run test projects in sequence (`sequential`) or several at the same time (`parallel`). Sequence is the default so that coverage runs do not take over the machine's processor and memory |
| `coverageTools.run.maxParallel` | `0` (automatic) | In parallel mode, the most test projects that run at the same time. `0` chooses it from the machine: half its processor cores, at most 4. Whatever the value, free memory still limits it (1.5 GB per run) |
| `coverageTools.watch.enabled` | `true` | Detect coverage reports written by runs made outside the extension (terminal, tasks, scripts) |
| `coverageTools.watch.globs` | the seven report patterns listed above | Glob patterns, relative to each workspace folder, of the coverage reports to detect |
| `coverageTools.exclude` | `**/node_modules/**`, `**/bin/**`, `**/obj/**`, `**/.venv/**`, `**/venv/**`, `**/.tox/**`, `**/.nox/**`, `**/.conda/**`, `**/site-packages/**`, `**/build/lib/**`, `**/__pycache__/**` | Paths ignored during discovery and watching |
| `coverageTools.nestedProjects` | `inner` | When test projects of the same ecosystem are nested, run the inner ones (`inner`) or the outer one (`outer`) |
| `coverageTools.dotnet.collector` | `""` (chosen from the project's packages) | Forces the value passed to `--collect` for VSTest projects, for example `XPlat Code Coverage` |
| `coverageTools.dotnet.extraArgs` | `[]` | Extra arguments for .NET test runs: for VSTest projects they are added to `dotnet test`; for Microsoft.Testing.Platform projects they are passed to the test application (after `--`) |
| `coverageTools.node.extraArgs` | `[]` | Extra arguments for the Node test command (Jest, Vitest, or the test script run under c8) |
| `coverageTools.python.interpreter` | `""` (auto-detect) | Python interpreter used to run tests and convert `.coverage` files. Empty: the project's `.venv` or `venv`, then the interpreter selected in the Python extension, then `python3` (on Windows: `py`, `python`, `python3`) |
| `coverageTools.python.extraArgs` | `[]` | Extra arguments for the Python test runner (pytest or unittest) |
| `coverageTools.commands` | `{}` | Your own coverage command per project: maps a project directory, relative to the workspace folder, to a command line run there through the shell. `${coverageDir}` is replaced with a temporary directory where the command must write an Istanbul JSON, Cobertura or LCOV report. The directory becomes a project (full runs only) and replaces any project found inside it |

The globs of `coverageTools.watch.globs` can have 10,000 characters in all,
enough for some 400 of them, and so can those of `coverageTools.exclude`. The
ones there is no room for are left out, and the output says so.

## Requirements

- VS Code 1.90 or later.
- **.NET:** the .NET SDK. VSTest projects need nothing else.
  Microsoft.Testing.Platform projects need the code coverage extension: with
  MSTest.Sdk it is on by default; otherwise the project needs the
  `Microsoft.Testing.Extensions.CodeCoverage` package.
- **Node:** Node.js 18 or later for the bundled c8, and the project's own test
  tool. Vitest also needs its coverage provider (`@vitest/coverage-v8`).
- **Python:** `coverage` or `pytest-cov` in the project's environment.

## Known limitations

**Display and data**

- **Other extensions can take over the display.** If you run coverage through
  C# Dev Kit, the Jest extension, the Python extension or VS Code's own
  `Run Tests with Coverage`, VS Code switches to that run. Your accumulated
  coverage is still held; `Coverage Tools: Show Coverage` (or a click on the
  status bar item) brings it back.
- **Coverage can go stale.** If you edit a file after a run, the highlighted
  lines may no longer match until you run again. Native coverage behaves the
  same way.
- **Partial runs from the terminal count as full runs** and replace the
  project's data. Use the right-click menu for partial runs that add up.
- **Nothing is persisted.** Coverage starts empty every time VS Code starts,
  and reports already on disk are not loaded.
- **Old runs show today's lines.** Opening an earlier run from VS Code's Test
  Results history shows the current line-by-line detail, not the detail of
  that moment (the history would otherwise keep every old copy in memory).
- **Untrusted workspaces are read-only.** In a workspace you have not marked
  as trusted, the extension runs no commands. It only reads coverage reports
  that appear.
- **coverage.py data files are converted automatically.** In a trusted
  workspace, a coverage.py `.coverage` file that appears in the workspace is
  converted with the project's Python interpreter without any action from you.
- **`Run Tests with Coverage` is VS Code's, not ours.** Those entries belong
  to VS Code's test explorer and do not start Coverage Tools; use
  `Run Coverage Here`.

**Running**

- **.NET projects are never run in parallel with each other**, because their
  builds share the projects they reference. Parallel mode speeds up workspaces
  that mix stacks, or that have several Node or Python projects.
- **The parallel limits are estimates.** The extension cannot know how much a
  test run will need: it assumes 1.5 GB of memory per run. On macOS free
  memory cannot be read reliably, so half of the installed memory is assumed
  free and runs are not held back while they are under way.

**Node**

- **Node tools other than Jest and Vitest** run as a whole project only.
- **TypeScript run through tsx or ts-node under c8** counts a few extra
  functions and branches on line 1, and marks the `export function` line of a
  function that never ran as covered.
- **What c8 leaves out** is c8's own choice: its defaults, or the project's c8
  or nyc configuration. By default it counts spec files that are not in a
  `test` or `__tests__` folder; exclude them in `.c8rc.json` if you do not want them.
- **Very large selections on Windows.** Running a great many .NET or Python
  test files at once can exceed the Windows command-line length limit, because
  each one is passed on the command line; run the whole project or a smaller
  folder instead. A large selection of Jest or Vitest files is split into
  several runs.

**.NET**

- **Partial runs select test classes by name.** A run of one test file can
  also pick up a same-named class in another namespace (for example
  `Tests.CalcTests` and `UnitTests.CalcTests`).
- **Generic and inherited test classes.** A partial run of a generic test
  class can also run another class whose name starts the same. The tests of an
  abstract class run with the classes that derive from it: run the files of
  those classes, or their folder. A class that declares no test of its own
  counts as a test class when it has a base class and its name ends in `Test`,
  `Tests`, `Spec` or `Specs`, or when the name of its base class does
  (`StorageTestsBase` too); any other runs with the whole project only. With
  TUnit, what decides is the attribute `[InheritsTests]` on the class, whatever
  the names.
- **TUnit and the global namespace.** With TUnit, a partial run that includes
  a test class in the global namespace also runs same-named classes in every
  namespace.
- **Multi-targeted projects.** A VSTest project with several target
  frameworks produces one report per framework, and a run from the extension
  combines them; of a run made in the terminal only the newest is kept.
  Microsoft.Testing.Platform projects run their first target framework only.
- **Conditional runner settings.** Runner switches (such as
  `UseMicrosoftTestingPlatformRunner`) set inside a conditional group of
  `Directory.Build.props` are not seen.

**Custom commands**

- **A custom command on a folder that is not a project of its own**, inside a
  project the extension recognizes (for example a `legacy/` folder inside a
  Jest project), keeps that enclosing project. Its full run uses its own tool
  over the whole project and can still run tests inside the custom folder;
  only partial runs leave that folder out.

**Platforms**

- The extension is exercised end to end by automated tests on Linux. Its unit
  tests also run on Windows and macOS.

## What's included

| Feature |
|---------|
| Accumulated coverage in the native UI |
| Status bar total, matching the native percentage |
| Counts equal to those of the test tool |
| Show Coverage and Clear Coverage |
| Automatic detection of coverage reports (Cobertura, Istanbul JSON, LCOV, coverage.py data) |
| Run Coverage... (choose the projects to run) |
| Run All Coverage |
| Sequential runs by default; parallel runs sized to the machine |
| Run Coverage Here (Explorer right-click) |
| .NET support: VSTest |
| .NET support: Microsoft.Testing.Platform |
| Node support: Jest |
| Node support: Vitest |
| Node support: any other tool, through c8 |
| Python support: pytest and unittest |
| Custom command per project |
| Read-only mode in untrusted workspaces |

## Installation

- **From the Marketplace:** in VS Code, open the Extensions view and search
  for "Coverage Tools", or run `ext install DaniloFG.coverage-tools` from Quick
  Open (`Ctrl+P` / `Cmd+P`).
- **From a `.vsix` file:** download `coverage-tools-<version>.vsix` from the
  [GitHub Releases page](https://github.com/DaniloFG/CoverageTools/releases),
  then run **Extensions: Install from VSIX...** from the Command Palette and
  pick the file.

Maintainers: see [CONTRIBUTING.md](CONTRIBUTING.md#publishing) for how
releases are built and published.

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

[MIT](LICENSE)
