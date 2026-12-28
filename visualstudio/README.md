# Coverage Tools for Visual Studio

**See the test coverage of your whole solution at once, in its own window and
next to your code.**

For Visual Studio 2022 and 2026. There is also
[Coverage Tools for VS Code](https://marketplace.visualstudio.com/items?itemName=DaniloFG.coverage-tools):
both run the same test commands and show the same counts.

## The problem

A coverage report is about one test run. In a solution with several test
projects, or with a front end and scripts next to the .NET code, every run
brings a report of its own, and none of them says where the whole solution
stands. To know that, you run everything again, or open one report after the
other.

## What Coverage Tools does

Coverage Tools is an **accumulator**. It keeps the coverage of every test
project of your solution in memory and shows all of it together, whatever mix
of .NET, Node and Python projects it has:

![The Coverage window under the editor: the total of the solution at the top, and each file of the .NET and Node projects with its bar, its percentage, its lines and its branches](images/window.png)

- **Accumulates across projects.** Running one project updates only that
  project's numbers. Everything else stays on screen.
- **Shows it line by line.** A stripe next to the text says which lines are
  covered, partially covered and not covered, and how often each one ran.
- **Runs the projects you choose.** `Run Coverage...` lists the test projects
  and runs the ones you tick. In a solution with dozens of projects you run the
  three you are working on, not all fifty.
- **Runs everything in one go, when you want that.** `Run All Coverage` runs
  every test project.
- **Runs just what you point at.** Right-click the solution, a project, a
  folder or a test file in the Solution Explorer to run coverage for it only.
  The menu item appears only where there are tests to run.
- **Picks up other coverage runs.** Run your tests with coverage from a
  terminal or a script, and the result is loaded as soon as the report is
  written.
- **Shows your tool's own numbers.** The covered and total counts are the ones
  in the report of your test tool.
- **Goes easy on your machine.** Projects run one at a time by default.
  Parallel runs are opt-in, and sized to the processor cores and free memory
  the computer actually has.
- **Stays until you replace it.** Coverage remains displayed until a new run
  updates it, you clear it or you close the solution. Nothing is saved between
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

For anything the table does not cover, give the extension a command of your
own for the folder: see `coverageTools.commands`, under Options.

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

A test run only produces data if it writes one of these. A plain
`dotnet test`, `yarn test` or `pytest` without coverage options is ignored,
and so is the `.coverage` data file of Python: ask for a report in text with
`pytest --cov --cov-report=xml`, or with `coverage xml` after `coverage run`.

### Which projects are found

- **With a solution open** (`.sln`, `.slnx` or a `.slnf` filter), the .NET
  test projects are the ones of the solution, wherever they are. Node and
  Python projects do not have to be in it: they are the ones under the folder
  of the solution.
- **With a folder open**, every test project under it.

They are found by reading files, without building anything, and the list
follows your changes. When test projects are nested, the inner ones are run by
default; set `coverageTools.nestedProjects` to `outer` if your root project
runs everything.

## Usage

1. **Choose what to run.** `Extensions > Coverage Tools > Run Coverage...`
   opens a dialog with the test projects. Tick the ones you want and run them.
   Nothing is ticked the first time; after that, the projects you ran last time
   come ticked. The dialog also has a button that runs every project and one
   that switches between one project at a time and several. With a single test
   project there is nothing to choose from: it just runs.

   ![The Run Coverage dialog, with two of the three test projects ticked](images/picker.png)

   **Or run everything.** `Run All Coverage`, in the same menu, runs every test
   project without asking.

   Before a run, the documents you changed are saved, as before a build, and a
   build under way is waited for. The progress is in the background tasks of
   the status bar, with a button to cancel it.

2. **Read the result.** The `Coverage` window lists every covered file of every
   project, by folder, with its percentage and bar, its lines and its branches.
   The total is at the top and in the title. Type in the filter to find files,
   and sort by name or by percentage to see the least covered first. The window
   is also in `View > Other Windows`, and its toolbar has the main commands.

3. **See it line by line.** Press Enter on a file, or double-click it, to open
   it at its first uncovered line. The stripe at the left of the text has the
   color of each line. From there, `Go to Next Uncovered Line` and
   `Go to Previous Uncovered Line` take you through the rest of the file.

   ![A C# file with the stripe next to its line numbers: green, yellow and red, and the tip of a line that says "Partially covered: 1 of 2 branches"](images/editor.png)

4. **Run one target.** Right-click the solution, a project, a folder or a test
   file in the Solution Explorer and choose `Run Coverage`. It works on several
   selected items too.

   ![The right-click menu of a test project in the Solution Explorer, with Run Coverage in it](images/solution-explorer.png)

5. **Or just use your terminal.** Run your tests with coverage as you always
   do. The window updates when the report is written.

When a run fails, a bar in the window says so, with a button that opens the
output: what the tools printed is in the `Coverage Tools` pane of the Output
window. No dialog interrupts you.

## Commands

They are in `Extensions > Coverage Tools`, except where the table says
otherwise.

| Command | What it does | Name, for a shortcut |
|---------|--------------|----------------------|
| `Run All Coverage` | Runs coverage for every test project | `CoverageTools.RunAll` |
| `Run Coverage...` | Lists the test projects and runs coverage for the ones you tick | `CoverageTools.ChooseProjects` |
| `Stop Coverage` | Stops every run under way and empties the queue | `CoverageTools.Stop` |
| `Clear Coverage` | Empties the accumulated coverage | `CoverageTools.Clear` |
| `Coverage Window` | Opens the window (it is in `View > Other Windows` too) | `CoverageTools.ShowWindow` |
| `Show Coverage in the Editor` | Shows or hides the marks in the editor | `CoverageTools.ToggleEditorMarks` |
| `Go to Next Uncovered Line` | Goes to the next group of uncovered lines of the file | `CoverageTools.NextUncoveredLine` |
| `Go to Previous Uncovered Line` | Goes to the previous one | `CoverageTools.PreviousUncoveredLine` |
| `Run Coverage` | In the right-click menu of the Solution Explorer: runs coverage for what is selected | `CoverageTools.RunHere` |

None of them has a keyboard shortcut until you choose one, in
`Tools > Options > Environment > Keyboard`, by the name in the last column.

## In the editor

| Color | The line | The tip says, for example |
|-------|----------|---------------------------|
| Green | ran | `Covered, 12 hits` |
| Yellow | ran, but not all of its branches did | `Partially covered: 1 of 2 branches` |
| Red | did not run | `Not covered` |

- The marks move with their lines as you edit.
- The lines can have the color in their background too. That is off by default;
  turn it on in `Tools > Options > Coverage Tools`.
- To change the colors, use `Tools > Options > Environment > Fonts and Colors`.

## The same numbers as your tools

The counts come from the report of your own test tool, and nothing is added,
merged or left out on the way.

| Tool | The percentage shown is its | Also shown |
|------|-----------------------------|------------|
| `dotnet test` with coverlet | Line | Branch |
| `dotnet test` or a test application with Microsoft's code coverage | Line | Branch |
| `node --test` | line % | branch % |
| Jest, Vitest, c8, nyc (JSON report) | % Stmts | % Branch |
| Any tool that writes LCOV | Lines | Branches |

- **Generated code counts** when the tool counts it (for example the code of a
  .NET source generator). Such files are listed although they are not on disk,
  so they cannot be opened. To leave them out, exclude them in the tool, and
  both numbers change together.
- **Rounding.** The window rounds to two decimals; coverlet and Istanbul cut
  (57.399% reads 57.40% in the window and 57.39% in coverlet). The counts are
  equal.
- **Several test projects over the same code** are combined, so a line counts
  as covered when any of them ran it. Cobertura reports say how many branches
  of a line ran, not which, so the combined branch count can be lower than the
  real one.

## How accumulation works

- A **full run of a project** replaces that project's data.
- A **partial run from the Solution Explorer** (a folder or a single test file)
  adds to that project's data, so nothing already covered is lost.
- A coverage run detected from outside the extension is treated as a full run
  of its project.

## Sequential or parallel

By default test projects run **in sequence**, one at a time. A test run is
heavy: it builds, starts test hosts or workers and often uses every core by
itself.

You can choose **parallel** runs instead, in the dialog of `Run Coverage...` or
with the `coverageTools.run.mode` setting. They are sized to the machine:

- **By processor.** At most half the cores run at a time, and never more than
  4 (or the number you set in `coverageTools.run.maxParallel`).
- **By memory.** There are never more runs than the free memory holds, at
  1.5 GB per run, measured before the runs start. While less than 1 GB is
  free, no further run starts next to the ones running.
- **On a small machine it is sequential anyway.** With one or two cores, or
  without memory to spare, parallel mode runs one project at a time.
- **.NET projects run one after another** in either mode. Each run builds the
  projects it references, and two builds of the same referenced project at
  once fail on locked files. In parallel mode they still overlap with Node and
  Python projects.

## Light on Visual Studio

- It loads in the background, after a solution or a folder is open.
- At rest it does nothing: no timer and no process of its own, only Windows
  telling it when a file changes.
- Finding the projects, reading the reports and adding them up happen outside
  the thread that draws Visual Studio.
- The window draws only the rows in sight, and the editor only the lines in
  sight.
- The extension itself uses no network, and has no telemetry.

## Options

`Tools > Options > Coverage Tools` has the settings below and what is shown in
the editor.

| Setting | Default | Purpose |
|---------|---------|---------|
| `coverageTools.run.mode` | `sequential` | Run test projects in sequence (`sequential`) or several at the same time (`parallel`) |
| `coverageTools.run.maxParallel` | `0` (automatic) | In parallel mode, the most test projects that run at the same time. `0` chooses it from the machine: half its processor cores, at most 4. Whatever the value, free memory still limits it |
| `coverageTools.watch.enabled` | `true` | Detect coverage reports written by runs made outside the extension |
| `coverageTools.watch.globs` | the six report patterns listed above | Glob patterns, relative to the folder of the solution or to the one that is open, of the coverage reports to detect |
| `coverageTools.exclude` | `**/node_modules/**`, `**/bin/**`, `**/obj/**`, `**/.venv/**`, `**/venv/**`, `**/.tox/**`, `**/.nox/**`, `**/.conda/**`, `**/site-packages/**`, `**/build/lib/**`, `**/__pycache__/**` | Paths ignored when looking for projects and reports |
| `coverageTools.nestedProjects` | `inner` | When test projects of the same ecosystem are nested, run the inner ones (`inner`) or the outer one (`outer`) |
| `coverageTools.dotnet.collector` | empty (chosen from the project's packages) | Forces the value passed to `--collect` for VSTest projects, for example `XPlat Code Coverage` |
| `coverageTools.dotnet.extraArgs` | none | Extra arguments for .NET test runs: for VSTest projects they are added to `dotnet test`; for Microsoft.Testing.Platform projects they are passed to the test application (after `--`) |
| `coverageTools.node.extraArgs` | none | Extra arguments for the Node test command (Jest, Vitest, or the test script run under c8) |
| `coverageTools.python.interpreter` | empty (detected) | Python interpreter used to run tests. Empty: the project's `.venv` or `venv`, then `py`, `python` and `python3` |
| `coverageTools.python.extraArgs` | none | Extra arguments for the Python test runner (pytest or unittest) |
| `coverageTools.commands` | none | Your own coverage command for a folder; see below |

The globs of `coverageTools.watch.globs` can have 10,000 characters in all,
enough for some 400 of them, and so can those of `coverageTools.exclude`. The
ones there is no room for are left out, and the output says so.

### Sharing them in the repository

A repository can set them for everyone, in the file `.vscode/settings.json` of
the folder where the solution is, or of the folder you open. VS Code uses the
same file and the same names, so whoever works with both editors writes them
once:

```json
{
  "coverageTools.run.mode": "parallel",
  "coverageTools.commands": {
    "tests/Billing.FSharp.Tests": "dotnet test --collect \"XPlat Code Coverage\" --results-directory \"${coverageDir}\""
  }
}
```

What the file sets is used instead of what is in `Tools > Options`. A value
that is not valid is ignored.

`coverageTools.commands` has a command line for each folder, by its path in the
repository, starting from the folder that has `.vscode`. It is run in that
folder, through the shell. `${coverageDir}` is replaced with a temporary folder,
where the command must write a report with one of these names:

- Cobertura: `coverage.xml`, `cobertura-coverage.xml` or one that ends in
  `.cobertura.xml`;
- LCOV: `lcov.info` or one that ends in `.lcov`;
- Istanbul JSON: `coverage-final.json`.

The folder becomes a project, which is always run as a whole, in place of any
project found inside it.

## Requirements

- Visual Studio 2022 or 2026, any edition, on x64 or ARM64.
- **.NET:** the .NET SDK, which comes with the .NET workloads of Visual Studio.
  VSTest projects need nothing else. Microsoft.Testing.Platform projects need
  the code coverage extension: with MSTest.Sdk it is on by default; otherwise
  the project needs the `Microsoft.Testing.Extensions.CodeCoverage` package.
- **Node:** Node.js 18 or later for the bundled c8, and the project's own test
  tool. Vitest also needs its coverage provider (`@vitest/coverage-v8`).
- **Python:** `coverage` or `pytest-cov` in the project's environment.

You only need the ones your solution uses.

## Known limitations

**Not supported**

- **Visual Studio 2019 and earlier.**
- **Test projects in the old .NET Framework format** (not SDK-style), which
  `dotnet test` does not build, and test projects in F# or Visual Basic. They
  are not found, but their folder can have a command of its own (see
  `coverageTools.commands`).
- **C++**, and coverage per test.

**Display and data**

- **Coverage can go stale.** If you edit a file after a run, its lines keep the
  colors of that run, the edited ones too, until you run again.
- **Partial runs from the terminal count as full runs** and replace the
  project's data. Use the Solution Explorer for partial runs that add up.
- **Nothing is saved.** Coverage starts empty every time you open a solution,
  and reports already on disk are not loaded.
- **Python's `.coverage` data files are not converted.** Reading one takes a
  Python interpreter, and the extension starts no program that you did not ask
  for.
- **Reports from another machine**, such as a build server or a container, are
  left out when none of their files is found on yours, and the output says so.
- **Test Explorer is separate.** A run made there is detected only if it writes
  one of the reports listed above.

**Running**

- **Running coverage runs code of the repository**: its build, its tests and the
  commands in its `.vscode/settings.json`. As with a build, do it only in
  repositories you trust. Nothing runs until you ask.
- **.NET projects are never run in parallel with each other**, because their
  builds share the projects they reference. Parallel mode speeds up solutions
  that mix stacks, or that have several Node or Python projects.
- **Building while coverage runs.** A run waits for the build that is under way.
  One that begins later can write to the same files: the run can fail, or covered
  code can come out as not covered. The window then says that a build began, so
  that you can run coverage again.
- **With a folder open instead of a solution**, the right-click menu of the
  Solution Explorer has no `Run Coverage`. Choose projects with
  `Run Coverage...` instead.
- **The parallel limits are estimates.** The extension cannot know how much a
  test run will need: it assumes 1.5 GB of memory per run.
- **Very large selections of Python tests.** What you select goes on one
  command line, which Windows limits to about 32,000 characters. For a folder
  with many hundreds of test files, run the whole project instead.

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

**Node**

- **Node tools other than Jest and Vitest** run as a whole project only.
- **TypeScript run through tsx or ts-node under c8** counts a few extra
  functions and branches on line 1, and marks the `export function` line of a
  function that never ran as covered.
- **What c8 leaves out** is c8's own choice: its defaults, or the project's c8
  or nyc configuration. By default it counts spec files that are not in a
  `test` or `__tests__` folder; exclude them in `.c8rc.json` if you do not want
  them.

**Platforms**

- The automated tests drive Visual Studio 2022 and 2026 on x64. On ARM64 the
  same package installs, and no automated test runs there.

## Installation

- **From Visual Studio:** open `Extensions > Manage Extensions`, search for
  "Coverage Tools" and install it. The installation ends after you close Visual
  Studio. The extension is also on the
  [Visual Studio Marketplace](https://marketplace.visualstudio.com/items?itemName=DaniloFG.coverage-tools-visual-studio).
- **From a `.vsix` file:** download `CoverageTools.VisualStudio.vsix` from the
  [GitHub Releases page](https://github.com/DaniloFG/CoverageTools/releases)
  (the releases named "Coverage Tools for Visual Studio"), close Visual Studio
  and double-click the file.

## Changelog, questions and source

- [Changelog](https://github.com/DaniloFG/CoverageTools/blob/main/visualstudio/CHANGELOG.md)
- [Questions and problems](https://github.com/DaniloFG/CoverageTools/issues)
- [Source code](https://github.com/DaniloFG/CoverageTools), and
  [how to contribute](https://github.com/DaniloFG/CoverageTools/blob/main/CONTRIBUTING.md)

## License

[MIT](https://github.com/DaniloFG/CoverageTools/blob/main/LICENSE)
