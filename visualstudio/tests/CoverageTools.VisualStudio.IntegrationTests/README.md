# The tests in a real Visual Studio

They install the `.vsix` in a Visual Studio 2022 or 2026, open the solution of `Shop/` in it, and use the extension as a person does: menus, mouse and keyboard. What the window and the editor show is compared with the reports that the test tools write for the same projects, not with numbers written here.

- `Harness/` installs, opens, commands, reads and photographs Visual Studio. It knows nothing of xUnit nor of the extension.
- `Support/` is the extension seen by a test: its window, its marks in the editor, its dialog, its options.

## Running them

In a pull request that touches `visualstudio/`, `.github/workflows/visualstudio.yml` makes one `.vsix` and runs them in both versions, in about ten minutes each. On a Windows machine, in PowerShell:

```powershell
npm ci
dotnet build visualstudio/src/CoverageTools.VisualStudio -c Release
$env:COVERAGE_TOOLS_VSIX = "$pwd\visualstudio\src\CoverageTools.VisualStudio\bin\Release\net472\CoverageTools.VisualStudio.vsix"
dotnet test visualstudio/tests/CoverageTools.VisualStudio.IntegrationTests -c Release --logger "console;verbosity=normal"
```

| Environment variable | |
|---|---|
| `COVERAGE_TOOLS_VSIX` | The `.vsix` to install. The only one that is needed |
| `COVERAGE_TOOLS_VS_MAJOR` | `17` for 2022, `18` for 2026. The newest one installed, if it is not set |
| `COVERAGE_TOOLS_TEST_RESULTS` | Where logs and photographs go. `%TEMP%\CoverageTools.IntegrationTests`, if it is not set |
| `COVERAGE_TOOLS_SOLUTIONS` | The folder that the copy of the solution goes to. A new one in `%TEMP%`, if it is not set |
| `COVERAGE_TOOLS_SCREEN` | The size to give the screen, as `1920x1080`. Only for build machines: without it, the screen is left alone |

The tests use the mouse and the keyboard, so the machine is theirs while they run. The extension and the settings are in a hive of their own (`/rootSuffix`), which is deleted before each run: your own Visual Studio is not touched, except that the harness turns off the notices that Microsoft sends to some users (`RemoteSettings\TurnOffSwitch`, which has no place in a hive).

## When one fails

Look for `FAILED` and its name in the log. After it come the windows that were open, the text of the dialogs, the end of each output pane, the parts of the extension that the editor could not compose, and the errors of the activity log. If Visual Studio is gone, its exit code and what Windows wrote about the crash are there too. The photographs are `failed-<test>.png`, of Visual Studio, and `failed-<test>-screen.png`.

A Visual Studio that ends on its own fails the test that was using it, or the next one if none was, and is opened again for the others. There is one exception, once in a run: when it ends while it opens, before it begins to load the extension, no test fails. The log says so in capitals, with the cause, and the page of the run has a warning.

The page also has one when loading the extension keeps the UI thread busy for more than 50 ms, which is its budget. Only above 200 ms does a test fail, as the machines of GitHub are slow and shared.

In CI they are in the artifact of the version (`results-2022`, `results-2026`), with a `devenv.exe.<process>.dmp` if Visual Studio crashed, and also in the log of the job, in base64:

```sh
gh api repos/DaniloFG/CoverageTools/actions/jobs/<job>/logs > job.log
sed 's/^[^ ]* //; s/\r$//' job.log | awk '/^-----BEGIN IMAGE/ { name = $3; next } /^-----END IMAGE/ { name = ""; next } name { print > (name ".base64") }'
for f in *.base64; do base64 -d "$f" > "${f%.base64}"; done
```

## Writing one

```csharp
public sealed class WindowTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    [Fact]
    public void Clearing_the_coverage_empties_the_window() => App.Check(() =>
    {
        EnsureCoverage();
        App.ExecuteCommand(Ids.CommandSet, CommandIds.Clear);

        Eventually.Equal("Coverage", () => Window.Caption);
    });
}
```

- **`App.Check` around the body of every test.** It writes the report when the test fails, and closes the dialog or the menu that was left open, so that the tests after it do not fail for the same reason.
- **All of them share one Visual Studio**, which takes minutes to prepare, and run in no particular order: each opens what it needs and counts on nothing being closed. The solution is a copy, and tests may write to it. The classes, though, run by the name of their files: the first is one that needs a Visual Studio in which nothing has opened the window yet, and the last is the one that closes it.
- **Nothing is ready when a call returns.** `FindElement`, `WaitForOutput` and `SelectInSolutionExplorer` wait on their own, and say what there was instead when the time runs out. For anything else there are `Eventually` and `Wait.Until`. Never a fixed pause.
- **Values come out of `App.Dte(dte => …)`, never objects of Visual Studio.** It refuses calls while it is busy, and only the thread of `Dte` repeats them.
- **Not the middle of an element.** An item of a tree is as wide as the tree and as tall as all that is below it: the harness aims at its text.
- To find out what there is to look for: `HarnessLog.Write(string.Join("\n", element.DescribeTree()))`.

## Good to know

- A part of the editor that cannot be composed fails in silence: the marks just are not there. The reason is in `%LOCALAPPDATA%\Microsoft\VisualStudio\<hive>\ComponentModelCache\Microsoft.VisualStudio.Default.err`, and in the report of a test that fails.
- `Microsoft.VSSDK.BuildTools` 17.14 says that the build of an SDK-style project succeeded and makes no `.vsix`. The 18 that is used here makes one that installs in 2022 too.
- `dotnet test` leaves `MSBUILD…` and `DOTNET_…` variables that Visual Studio would inherit, and look for the SDK where they say. The harness takes them out.
- Not covered here: ARM64, editions other than Enterprise, a 2022 older than 17.14, and a theme other than the dark one.
