# Changelog

All notable changes to Coverage Tools for Visual Studio are recorded in this
file. The VS Code extension has [its own](https://github.com/DaniloFG/CoverageTools/blob/main/CHANGELOG.md).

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

## [0.1.0] - 2026-12-26

### Added

- Accumulated coverage for every test project of the solution or folder that
  is open, in Visual Studio 2022 and 2026, on x64 and ARM64. Running one
  project updates only that project's numbers.
- The `Coverage` window: the total, and every covered file by folder with its
  percentage and bar, lines and branches. It can be filtered, sorted by name or
  by percentage, and opens a file at its first uncovered line.
- Marks in the editor: a stripe with the color of each line (covered, partially
  covered, not covered) and a tip with how often it ran. A background for the
  lines is optional, and the colors can be changed in `Fonts and Colors`.
- `Go to Next Uncovered Line` and `Go to Previous Uncovered Line`.
- `Run All Coverage` and `Run Coverage...`, which lists the test projects and
  runs the ones you tick; `Stop Coverage` and `Clear Coverage`.
- With a solution open, `Run Coverage` in the right-click menu of the Solution
  Explorer, for the solution, projects, folders and test files. It appears only
  where there are tests to run, and partial runs add to the project's coverage.
- .NET (C#) support for VSTest test projects, using the coverage collector the
  project already has, and for Microsoft.Testing.Platform test projects
  (MSTest, NUnit, xUnit v3, TUnit).
- Node support for Jest, Vitest and `node --test`, and for any other tool
  (Mocha, AVA, Jasmine, …) through a bundled c8.
- Python support for pytest and `unittest`, through pytest-cov or coverage.py.
- Coverage counts that are exactly the ones your test tool reports.
- Automatic detection of coverage reports written by runs made outside the
  extension (a terminal, a script): Cobertura, Istanbul JSON and LCOV.
- Sequential runs by default, and parallel runs sized to the processor cores
  and free memory of the machine.
- Options in `Tools > Options > Coverage Tools`. A repository can set them for
  everyone in `.vscode/settings.json`, with the names that the VS Code
  extension uses, and give a folder a coverage command of its own.
- Progress in the background tasks of the status bar, with a button to cancel
  it, and what the tools print in the `Coverage Tools` pane of the Output
  window.
- Lightweight operation: nothing runs at rest, no network access and no
  telemetry.
