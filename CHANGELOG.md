# Changelog

All notable changes to Coverage Tools are recorded in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and the project follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## How to read this file

- **[Unreleased]** covers work that has not shipped in a version yet. It has
  three parts:
  - **Planned** — agreed on, not started.
  - **In progress** — being built now.
  - **Done** — finished and merged, waiting for the next release.
- Each released version lists its changes under the standard headings:
  **Added**, **Changed**, **Deprecated**, **Removed**, **Fixed**, **Security**.

## [Unreleased]

### Planned

- Nothing yet.

### In progress

- Nothing yet.

### Done

- Nothing yet.

## [0.1.3] - 2026-12-26

### Fixed

- VS Code no longer freezes when a C# test file has a string that begins with
  `@$"`.
- Running a C# test file or a folder with coverage no longer leaves out the
  test classes that come after a string such as `@""""`.
- These C# test classes were left out of such a run too, without a word, and no
  longer are:
  - Those after a string with another one in its braces, as
    `$"{(on ? "{" : "a")}"`, and those after text that looks like code in an
    `#if false` or in the name of a `#region`.
  - Those whose first line is there twice, on both sides of an `#if`, and those
    with braces or two constraints before their body, as
    `class A() : Base(new[] { 1 })`.
  - Those whose tests have an attribute such as `[SkippableFact]`, `[StaFact]`
    or `[TestCase<int>(1)]`: every attribute whose name ends in `Fact`,
    `Theory`, `Test`, `TestCase`, `TestCaseSource` or `TestMethod` counts now.
  - Those that only inherit their tests. A class with a base class counts as a
    test class, in the menu too, when its name or the name of its base class
    ends in `Test`, `Tests`, `Spec` or `Specs`. With TUnit it counts when it has
    `[InheritsTests]` instead, as TUnit runs inherited tests only there.
  - Those that are generic, when a class of the same name in another file runs
    with them.
- Running only the file of an abstract C# test class with coverage now says that
  its tests run with the classes that derive from it. It used to build the
  project and run no test.
- A C# file without tests no longer counts as a test file because of an index, a
  list or a pattern named `Test`, `Fact` or `Theory`, as in
  `{ [Kind.Test] = 1 }`.
- A partial run in which Microsoft.Testing.Platform finds no test says so. It
  used to say that tests failed.
- In a folder with projects of different stacks (say a `package.json` next to
  a `pyproject.toml` or a `.csproj`), each report now counts for the project
  whose tool wrote it, which the extension tells by the name of the report:
  - A run counts once, also when it writes its report in several formats.
  - Running a project again replaces its earlier coverage instead of adding to
    it.
  - The report of one project no longer takes the place of another's coverage,
    as `coverage.lcov` from pytest did with the coverage of Jest.
  - A report written in the terminal is no longer missed while the extension
    runs another project of the folder.
- A report written in the terminal while VS Code still looks for the projects, or
  before its project is known, now counts for that project. Its coverage used to
  stay beside that of later runs, so lines that were no longer covered still
  showed as covered until the coverage was cleared.
- Renaming, moving or deleting a folder with a dot in its name, such as
  `App.Tests`, now updates the list of projects. The project that was gone used to
  stay in it, where running it failed, and the new one was missing until the
  window was reloaded.
- The first test file of a Python project inside another one, and the folder of a
  command of `coverageTools.commands`, now show up in the list of projects as soon
  as they are there. They could be missing until the window was reloaded.
- A test file that appears while VS Code looks for the projects, as when you
  switch to a branch with a new project, is no longer left out of the menus and
  of the runs of its folder until it changes again.
- Opening a folder with hundreds of Python projects, or of commands in
  `coverageTools.commands`, no longer takes up to a quarter of a minute, and
  hundreds of globs in the settings no longer slow the look through its files.
- A report in a folder whose name begins with two dots no longer shows its
  coverage on a file of the same name elsewhere in the workspace.
- Running a folder with tens of thousands of Vitest test files no longer waits
  up to a minute before it starts.
- On Windows, running a Vitest file that was opened under another spelling of
  its path, such as `SRC` for `src`, no longer leaves out that very file.
- A run of pytest no longer measures more than the packages that `--cov=` names
  in `pytest.toml`, in `.pytest.toml` or below a header with a comment, such as
  `[pytest] ; ours`.
- A `--cov` that belongs to another tool in `pyproject.toml`, such as a task of
  Poe the Poet, no longer leaves a run of pytest without coverage.
- A `test` script that has the text `--test` elsewhere, too, as in
  `LABEL="my --test run" node --test`, no longer runs without coverage.
- A project in the root of a drive shows the drive as its name, no longer an
  empty one, and so does the heading above its projects in `Run Coverage...`.
- A small report that names thousands of source folders no longer keeps the disk
  busy for minutes: the files of a report are looked for in the first 100
  folders of its `<sources>`.
- A Cobertura report that gives the total of its lines as 0, or leaves it empty,
  shows its coverage. It used to load without a single line.
- A Cobertura report whose `<!DOCTYPE>` has a comment, or a `>` in quotes, is no
  longer taken for a file that is not a report.
- On Windows, a report that names its files without a drive, as `/src/a.cs`, shows
  its coverage also when the project is on another drive than VS Code.
- On Windows, a folder opened from a network drive, such as `Z:\repo`, shows its
  coverage on the files you opened also when the tool names them by the share,
  `\\server\share\repo`, as pytest-cov does. So does a folder opened through a
  link.
- A run whose report names only files that are not there keeps the earlier
  coverage and says so in the output. A full run used to empty it without a word.
- A report that names files in a folder you may not open, as one made in a
  container does with `/root/app/a.py`, shows its coverage, no longer an error.
- A report that lists the same file tens of thousands of times, as some do for
  generated code, no longer takes a minute to load.
- When several reports of a project arrive at almost the same time, the coverage
  shown is that of the last one. It could stay that of the first.
- Running thousands of selected test files no longer freezes VS Code, and neither
  does a folder with thousands of them that appears in a project, as with a
  checkout.
- Tests that write megabytes without a line break no longer keep VS Code busy, and
  what they write is shown as it comes, in pieces of 65,536 characters.
- The warning that some reports of a run could not be read gives the right number
  of them. With one of three unreadable, it said that 2 of 1 were loaded.

### Security

- On Windows, a coverage report can no longer make VS Code connect to a server of
  its choice, by naming a file such as `\\server\share\a.cs`. Such files are
  looked for only on a server where the report itself or a workspace folder is,
  by the path it was opened with or by its real one.
- On Windows, a program such as `python.exe` or `dotnet.exe` in the folder of a
  project no longer runs in place of the installed one.
- The settings of a repository can no longer freeze VS Code with a glob that
  takes ages to match, such as `*a*a*a*a*ab` in `coverageTools.exclude`, nor with
  very long ones. The globs of that setting, and those of
  `coverageTools.watch.globs`, can have 10,000 characters in all, enough for some
  400 globs. The ones there is no room for are left out, and the output says so.

## [0.1.2] - 2026-12-23

### Added

- The status bar tooltip shows the covered and total counts of each project.

### Changed

- Coverage counts are now exactly the ones your test tool reports, for .NET
  and Node:
  - .NET code made by source generators is no longer left out of the totals,
    and lines shared by several methods or classes (lambdas, properties,
    records) are counted as coverlet and Microsoft's collector count them.
  - `node --test` runs with Node's own coverage instead of c8 (Node 20.11 or
    later).
  - Functions with the same name on one line are no longer counted as one.
  - c8 uses its own defaults or the project's configuration instead of an
    exclude list of the extension.
  - A VSTest project with several target frameworks combines all its reports.
- The Test Coverage view and the status bar show the statement (line)
  percentage, which is the one the tools print, instead of VS Code's mix of
  statements, branches and functions. Set `testing.displayedCoveragePercent`
  to choose another.

## [0.1.1] - 2026-11-26

### Added

- `Run Coverage...` lists the test projects of the workspace and runs the
  ones you tick, so a workspace with many projects no longer has to run all
  of them. Nothing is ticked the first time; afterwards the projects run last
  time come ticked. It is now the button in the Testing view title.
- `Run All Coverage` is kept: Command Palette, the `...` menu of the Testing
  view, and a button in the `Run Coverage...` list.
- Sequential or parallel runs, chosen with `coverageTools.run.mode` or the
  switch button of the `Run Coverage...` list. Sequential stays the default,
  so that coverage runs do not take over the machine's processor and memory.
- Parallel runs adapt to the machine: at most half the processor cores (4 at
  most, or `coverageTools.run.maxParallel`), never more runs than the free
  memory holds, and no further run while memory is short. A machine with few
  cores or little memory runs in sequence in either mode. .NET projects always
  run one after another.

## [0.1.0] - 2026-11-25

### Added

- Accumulated coverage for every project in the workspace, shown through VS
  Code's native Test Coverage UI: per-file and per-folder percentages,
  coverage bars and line-by-line highlighting. Running one project updates
  only that project's numbers.
- `Run All Coverage` runs every test project in the workspace, one at a time,
  with progress and cancellation (Command Palette and Testing view title).
- `Run Coverage Here` in the Explorer right-click menu runs a test project,
  solution, folder or test file; it appears only where there are tests to run,
  and partial runs add to the project's coverage.
- Automatic detection of coverage reports written by runs made outside the
  extension (terminal, tasks, scripts): Cobertura, Istanbul JSON and LCOV,
  whatever tool wrote them, and coverage.py `.coverage` data files.
- .NET (C#) support for VSTest test projects, using the coverage collector
  the project already has, and for Microsoft.Testing.Platform test projects
  (MSTest, NUnit, xUnit v3, TUnit) through the platform's code coverage
  extension.
- Node support for Jest and Vitest, with or without a `test` script, and for
  any other tool (Mocha, AVA, `node --test`, …) through a bundled c8.
- Python support for pytest and `unittest`, through pytest-cov or
  coverage.py.
- Single projects and monorepos handled without configuration
  (`coverageTools.nestedProjects` for nested projects), and a custom coverage
  command per project (`coverageTools.commands`).
- A status bar item with the accumulated total, showing the same percentage
  as the root of the Test Coverage view, with a per-project tooltip; a click
  brings the accumulated coverage back after another extension's run.
- `Show Coverage` and `Clear Coverage` commands.
- Read-only behaviour in untrusted workspaces: no command runs, reports are
  still read.
- Lightweight operation: no work at startup or at rest, one file watcher per
  workspace folder, and report parsing off the main extension thread.
- Usage screenshots in the README, captured from the sample workspace.
- Automatic releases: every new version is published to the VS Code
  Marketplace (and Open VSX) and attached as a .vsix to its GitHub release.
