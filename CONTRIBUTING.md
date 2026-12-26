# Contributing to Coverage Tools

This is about the extension for VS Code. The one for Visual Studio is in `visualstudio/`, and
[a section of its own](#the-visual-studio-extension) has what is different there.

## Development

```sh
npm ci
npm run lint      # type-check and ESLint
npm run build     # bundle dist/extension.js and dist/worker.js
npm test          # unit tests
npm run test:e2e  # real tools on samples/ (run `node scripts/setup-samples.mjs` first)
npm run test:perf # the lightness budgets on the built bundle
npm run test:ui   # real VS Code driven by Playwright (needs a display; use xvfb-run on Linux)
npm run package   # release/coverage-tools-<version>.vsix
```

Node.js 22 is used everywhere (CI and the publishing workflow). CI runs lint, build, the bundle
size check and the unit tests on Linux, Windows and macOS; the end-to-end, performance and UI
tests and the packaging run on Linux.

## Publishing

Coverage Tools is published by the same workflow scheme as GitTools, under the same
Marketplace publisher (`DaniloFG`), so both extensions live on the same publisher page.

### Build the `.vsix` locally

`npm run package` builds the extension and writes `release/coverage-tools-<version>.vsix`
(`release/` is git-ignored). The package holds the bundle (`dist/*.js`), the production
dependencies (the bundled `c8` and its dependencies), the icon, `README.md`, `CHANGELOG.md`,
`LICENSE` and `package.json`; the README's links and images point at this repository.
Install it with `code --install-extension release/coverage-tools-<version>.vsix`, or in VS Code
with **Extensions: Install from VSIX...**. `npm run build` only compiles.

### When the workflow runs

The `.github/workflows/publish-extension.yml` workflow lints, builds, checks the bundle size,
tests, packages and publishes the extension to the VS Code Marketplace; users get the update
automatically. It runs:

- **on every merge to `main` that touches what goes into the extension**: `src/`, `media/`,
  `docs/images/`, `README.md`, `CHANGELOG.md`, `package.json`, `package-lock.json`, the build
  files (`esbuild.mjs`, `tsconfig.json`, `.vscodeignore`) and `scripts/`, except for those of
  the Visual Studio extension (`scripts/visualstudio-*` and `scripts/check-vsix.*`);
- **when a `v*` tag is pushed** (`git tag v0.5.1 && git push origin v0.5.1`), with the version
  of the tag;
- **manually**, from *Actions → Publish VS Code extension → Run workflow*, with an optional
  version. A manual run always releases under the tag `v<version>`, even when it is started
  from a tag.

Only one publication runs at a time; a second one waits for the first instead of cancelling it.

### How the version is chosen

1. The version typed in the manual run, if any.
2. Otherwise, on a tag push or a manual run from a tag, the tag without the `v` (`v0.5.1` →
   `0.5.1`).
3. Otherwise `scripts/extension-version.mjs` picks it: the `package.json` version when it is
   above the last `v*` tag, else the last tag with its last number + 1 (`v0.1.9` → `0.1.10`).
   So every merge publishes the next patch on its own; **for a minor or major, bump the version
   in `package.json` in the pull request**.

The version must be `x.y.z`; anything else fails the run. It is written into `package.json`
before packaging. If that version is already on the Marketplace, the workflow ends without
error and without a new release.

A merge that is run again after its release publishes nothing: its commit is already in the
last `v*` tag, and everyone would get the same code again with a new number. To publish a
released version where it is still missing, such as Open VSX after a failure there, run the
workflow manually from its tag.

The release notes come from `CHANGELOG.md`: the `## [<version>]` section when there is one,
otherwise the **Done** list under `## [Unreleased]`. With nothing to say, a patch version (last
number other than 0) publishes a "Maintenance release." note in every trigger (merge, tag or
manual run), while a minor or major version (last number 0) fails until the changelog has a
`## [<version>]` section that says what users get.

Every new publication creates the GitHub release `v<version>` with the `.vsix` attached, and
the `.vsix` is also kept as the `coverage-tools-vsix` artifact of the run. If a release is
missing after a successful Marketplace publish, push the tag `v<version>` by hand, on the commit
that was published; this works for an automatic patch even without a changelog section. Running
the workflow again, or manually with that version, does not create it. Do it **before the next
merge**: the next version comes from the tags, and without this one a merge gets the same number
again and publishes nothing. A failed Open VSX publication only shows a warning: it never blocks
the release.

`vsce` and `ovsx` are pinned in `devDependencies` and run with `npx --no-install`, so a
publication never downloads a different version of either tool.

### One-time setup

In the GitHub repository, open *Settings → Secrets and variables → Actions* and create:

- `VSCE_PAT`: a Personal Access Token from Azure DevOps with the scope
  **Marketplace → Manage**, for the publisher `DaniloFG` (the same publisher as GitTools,
  so the same token can be used for both repositories).
- `OVSX_PAT` (optional): an [Open VSX](https://open-vsx.org/) access token. With it, each
  version is also published to Open VSX (VSCodium, Cursor and other VS Code forks).

### Without the secret

If `VSCE_PAT` is not configured, the workflow still builds, tests and packages the extension,
shows a warning that nothing went to the Marketplace, and only attaches the `.vsix` to the
GitHub release `v<version>` (and to the run's artifacts). Once the secret is there, run the
workflow manually from that tag to publish the version. Without `OVSX_PAT`, Open VSX is skipped
silently; with it, a failure (for example an unclaimed `DaniloFG` namespace) is only a warning.

## The Visual Studio extension

`visualstudio/` holds the extension for Visual Studio 2022 and 2026. It is another program, in C#,
with a version, a changelog, a Marketplace page and workflows of its own. The VS Code extension
takes nothing from that folder.

| In `visualstudio/` | What it is |
| --- | --- |
| `src/CoverageTools.Core` | The engine: finds the projects, runs them, reads the reports and adds them up. No Visual Studio in it |
| `src/CoverageTools.VisualStudio` | The extension itself: commands, window, editor and options |
| `tests/CoverageTools.Core.Tests` | The tests of the engine, on any system |
| `tests/CoverageTools.VisualStudio.Tests` | The tests of the extension without Visual Studio, on Windows |
| `tests/CoverageTools.VisualStudio.IntegrationTests` | The tests that drive a real Visual Studio, on Windows |
| `tests/golden` | What ties the two engines (see below) |

### Build and test it

With the .NET 10 SDK, or the .NET 8 one from 8.0.300 on (the tests of the engine then run on .NET 8
only):

```sh
npm ci                                                           # c8, which the .vsix has inside
dotnet build visualstudio/CoverageTools.VisualStudio.sln         # everything compiles on Linux too
node scripts/setup-samples.mjs                                   # once, for the tests that run samples/
dotnet test visualstudio/tests/CoverageTools.Core.Tests          # any system
dotnet test visualstudio/tests/CoverageTools.VisualStudio.Tests  # Windows; elsewhere it runs nothing
```

Every pull request runs these tests on Linux and on Windows. One that touches `visualstudio/` also
runs `.github/workflows/visualstudio.yml`, which builds the `.vsix` and tests it in Visual Studio 2022
and 2026.

**The engine exists twice**, here in TypeScript (`src/`) and there in C#, and both must do the same.
A change to `src/` that changes a result comes with the golden files written again and with the same
change in C#, in the same pull request: see [the rule](visualstudio/tests/golden/README.md).

### Build the `.vsix` locally

On Windows:

```sh
npm ci
dotnet build visualstudio/src/CoverageTools.VisualStudio -c Release
node scripts/check-vsix.mjs visualstudio/src/CoverageTools.VisualStudio/bin/Release/net472/CoverageTools.VisualStudio.vsix
```

The build takes c8 and what it depends on from `node_modules/`, by `package-lock.json`, and stops when
something is missing there. `check-vsix` prints everything that would go wrong with the package and
what to do about it: its size (5 MB at most), a missing part of c8, license or icon, a wrong version or
range of Visual Studio, and files that must not be there, such as symbols, tests or assemblies that
Visual Studio already has. To install the file, close Visual Studio and double-click it.

The version is the one in the manifest of the package. For another one, run
`node scripts/visualstudio-version.mjs set <x.y.z>` before the build, and do not commit it unless you
are bumping the version.

### Publish it

`.github/workflows/publish-visualstudio.yml` tests the engine on Linux and on Windows, has
`visualstudio.yml` build the `.vsix` and test it in Visual Studio 2022 and 2026, checks that file and
publishes it to the Visual Studio Marketplace. A test that fails stops the publication. It runs:

- **on every merge to `main` that touches what goes into the extension or on its page**: in
  `visualstudio/`, `src/`, `images/`, `Directory.Build.*`, `publishManifest.json`, `README.md` and
  `CHANGELOG.md`; `LICENSE`; and `package-lock.json` and `scripts/visualstudio-c8.mjs`, which say what
  of c8 goes along;
- **when a `for-visual-studio-v*` tag is pushed**, with the version of the tag. The name does not
  start with `v` because every `v*` tag publishes the VS Code extension;
- **manually**, from *Actions → Publish Visual Studio extension → Run workflow*, with an optional
  version.

The version is chosen as [for VS Code](#how-the-version-is-chosen), from other places: the one in
`visualstudio/src/CoverageTools.VisualStudio/source.extension.vsixmanifest` when it is above the last
`for-visual-studio-v*` tag, else the last tag with its last number + 1. **For a minor or major, bump
the version in that manifest in the pull request**, and give it a section in
`visualstudio/CHANGELOG.md`. The release notes come from there, by the same rules.
`node scripts/visualstudio-version.mjs` prints the version that the next merge publishes.

The Marketplace page is `visualstudio/README.md`. The links on it have to be complete addresses, and
an image has to be in `assetFiles` of `visualstudio/publishManifest.json` too: `pathOnDisk` is where
it is, from `visualstudio/`, and `targetPath` is what the page calls it. `npm test` checks both.

Every publication creates the GitHub release `for-visual-studio-v<version>` with the `.vsix`
attached, which never takes the place of the VS Code extension as the latest release. The token is
the same `VSCE_PAT`; without it the workflow warns and only attaches the `.vsix` to the release.

If the Marketplace refuses the package, the log says what is wrong and nothing was published: fix it
in another merge, or replace the token and choose *Re-run failed jobs*, which sends the same package.
If the package was published and the release is missing, do that **before the next merge**, or push
the tag `for-visual-studio-v<version>` on that commit. The next version comes from the tags: without
this one, the next merge would publish the same number again, and the Marketplace would replace the
package without telling those who already have it.
