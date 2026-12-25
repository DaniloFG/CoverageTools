# Driving a real Visual Studio

What it took to install an extension of ours in Visual Studio 2022 and 2026, command it, read it and photograph it on the machines of GitHub, and how to write tests on top of that. Temporary, like `visualstudio/probe/`: both go away when the tests of the extension take the place of the probe. What has to outlive them is in the comments of the [harness](tests/CoverageTools.VisualStudio.IntegrationTests/Harness).

| | |
|---|---|
| `tests/CoverageTools.VisualStudio.IntegrationTests/Harness/` | The harness. It stays. It knows nothing of xUnit nor of the extension |
| `probe/ProbeExtension/` | A small extension made like the real one: a package that loads in the background, commands, a window, a margin, loose files |
| `probe/ProbeTests/` | The tests of the probe and of the harness. They compile the harness with the packages of the real project |
| `.github/workflows/visualstudio.yml` | One job makes the `.vsix`; one job for each version of Visual Studio installs it and runs the tests |

## What is proven

Of commit 3d6949e, in both versions, twice: runs [51456124956](https://github.com/DaniloFG/CoverageTools/actions/runs/51456124956) (jobs 159010354270, of 2022, and 159010354164, of 2026) and [51456117700](https://github.com/DaniloFG/CoverageTools/actions/runs/51456117700) (159010183626 and 159010183763).

| | Test |
|---|---|
| One `.vsix`, made once with `dotnet build`, installs in both without a window: exit code 0, and it is in its folder | The fixture |
| Files that go with it keep their folders | `LooseContentIsInstalled` |
| The package loads by itself, in the background | `ThePackageLoadsByItself` |
| A command runs by its name, by its GUID and id, and from the Extensions menu, and what it writes is read | `AMenuCommandWritesToTheOutputPane`, `TheMenuIsUnderExtensions` |
| The window opens docked at the bottom; its text is read, its button pressed, its box filled, its rows double-clicked and walked with the keyboard | `TheWindowOpensAndAnswersAClick`, `TheWindowTakesTheMouseAndTheKeyboard` |
| A command of Solution Explorer runs on the solution, a project, a folder and a file, is not there for "Dependencies", and is in the menu of the right button | `ACommandRunsOnWhatIsSelectedInSolutionExplorer`, `TheCommandIsInTheContextMenuOfAFile` |
| The margin is beside the lines of a C# file, and UI Automation reads it | `TheMarginIsBesideTheLinesOfAFile` |
| A dialog that nobody answers is photographed, described and closed, and the next test finds Visual Studio free | `ADialogThatNobodyAnswersIsReportedAndClosed` |
| Killing what the harness opened leaves the other processes alone | `KillingATreeLeavesOtherProcessesAlone` |
| Nothing opens by itself in the 4 minutes after the start | A test of that commit only: it took 4 minutes |

**Not proven**: anything on arm64, which the manifest accepts; an edition that is not Enterprise; a 2022 older than 17.14; a folder open without a solution; a theme that is not the dark one; a session that is not of an administrator.

## Running it

In CI, every push to a pull request that touches `visualstudio/` runs it, and so does every push to `main` that does. It tests the extension. To test the probe instead, for a change to the harness, set the three variables at the top of the workflow:

| Variable | | For the extension, as it is now | For the probe |
|---|---|---|---|
| `EXTENSION` | The folder of the project that makes the `.vsix` | `visualstudio/src/CoverageTools.VisualStudio` | `visualstudio/probe/ProbeExtension` |
| `TESTS` | The folder of the tests | `visualstudio/tests/CoverageTools.VisualStudio.IntegrationTests` | `visualstudio/probe/ProbeTests` |
| `VSIX` | The name of the file in `bin/Release/net472/` | `CoverageTools.VisualStudio.vsix` | `CoverageTools.Probe.vsix` |

On a Windows machine, in PowerShell:

```powershell
dotnet build visualstudio/probe/ProbeExtension -c Release
dotnet build visualstudio/probe/ProbeTests -c Release
$env:COVERAGE_TOOLS_VSIX = "$pwd\visualstudio\probe\ProbeExtension\bin\Release\net472\CoverageTools.Probe.vsix"
dotnet test visualstudio/probe/ProbeTests -c Release --no-build --logger "console;verbosity=normal"
```

| Environment variable | |
|---|---|
| `COVERAGE_TOOLS_VSIX` | The `.vsix` to install. The only one that is needed |
| `COVERAGE_TOOLS_VS_MAJOR` | `17` for 2022, `18` for 2026. The newest one installed, if it is not set |
| `COVERAGE_TOOLS_TEST_RESULTS` | Where logs and photographs go. `%TEMP%\CoverageTools.IntegrationTests`, if it is not set |
| `COVERAGE_TOOLS_SCREEN` | The size to give the screen, as `1920x1080`. Only for build machines: without it, the screen is left alone |
| `COVERAGE_TOOLS_SOLUTIONS` | The folder that the copy of the solution goes to, for photographs, which show it: `C:\src` in CI. A new one in `%TEMP%`, if it is not set |

The tests use the mouse and the keyboard, so the machine is theirs while they run. Everything is done in a hive of its own (`/rootSuffix`), which is deleted before each run. Two things reach further: `RemoteSettings\TurnOffSwitch`, a value of the user that has no place in a hive, and the installer, which ends by running `devenv /updateconfiguration` without naming the hive.

**What a run leaves** in the results folder: `harness.log` (the same lines that the console shows), `VSIXInstaller.log`, `ActivityLog.xml` and the photographs. In CI they are the artifact `results-2022` or `results-2026`, with a `devenv.exe.<process>.dmp` if Visual Studio crashed, to open in another one.

**When a test fails**, look for `FAILED` and its name in the log. After it come the windows that were open, the text of the dialogs, what was closed, the end of each output pane, the parts of the extension that the editor could not compose, and the activity log: its errors and its end. If Visual Studio is gone, its exit code and what Windows wrote about the crash are there too. The photographs are `failed-<test>.png`, of Visual Studio, and `failed-<test>-screen.png`.

The photographs are also in the log of the job, in base64, for where artifacts cannot be downloaded:

```sh
gh api repos/DaniloFG/CoverageTools/actions/jobs/<job>/logs > job.log
sed 's/^[^ ]* //; s/\r$//' job.log | awk '/^-----BEGIN IMAGE/ { name = $3; next } /^-----END IMAGE/ { name = ""; next } name { print > (name ".base64") }'
for f in *.base64; do base64 -d "$f" > "${f%.base64}"; done
```

## Writing a test

Visual Studio opens once for the whole run: it takes minutes to prepare and seconds to open. A fixture holds it, and every class that needs it joins the same collection.

```csharp
[assembly: CollectionBehavior(DisableTestParallelization = true)]

public sealed class SampleFixture()
    : VisualStudioFixture("the Id in the manifest", new Guid(Ids.PackageString), rootSuffix: "CoverageTools", solutionPath);

[CollectionDefinition(Name)]
public sealed class SampleCollection : ICollectionFixture<SampleFixture>
{
    public const string Name = "Visual Studio";
}

[Collection(SampleCollection.Name)]
public sealed class WindowTests(SampleFixture fixture)
{
    private readonly VisualStudioApp app = fixture.App;

    [Fact]
    public void The_window_shows_the_total() => app.Check(() =>
    {
        app.ExecuteCommand(Ids.CommandSet, CommandIds.ShowWindow);

        Assert.StartsWith("Total: ", app.FindElement(AutomationIds.Total).Text());
        app.Screenshot("window");
    });
}
```

- **`app.Check` around the body of every test.** It is what writes the report when the test fails (photographs, windows, output, activity log) and closes the dialog or the menu that was left open, so that the tests after it do not fail for the same reason.
- **The fixture copies the folder of the solution** and opens the copy (`fixture.SolutionDirectory`): tests may write to it. The names of the folders above it change from run to run.
- **Tests run in no particular order**, in the same Visual Studio: each opens what it needs, and counts on nothing being closed. The classes, though, have always run by the name of their files.
- **A test may end Visual Studio**: `app.Quit(limit)` gives the exit code, and the next test that takes `fixture.App` opens another one, with an `ActivityLog-2.xml`. It takes half a minute, so its place is the last class. One that needs a Visual Studio in which nothing was opened yet is in the first.
- **A Visual Studio that ends on its own fails the test that was using it**, or the next one if none was, and the one after that has another. There is one exception, once in a run: when it ends while it opens and its activity log has nothing about the package yet, nothing of the extension had run, and it is opened again. The log says so in capitals, with the cause, and the page of the run has a warning.
- **The project of the tests needs nothing that it does not have.** The tests run in 64 bits, and the attribute above turns the parallelism off without a file of settings.
- **Nothing is ready when the call returns.** `FindElement`, `WaitForOutput`, `WaitForPackage` and `SelectInSolutionExplorer` wait on their own, and say what there was instead when the time runs out. For anything else there is `Wait.Until`.

| To | |
|---|---|
| Run a command | `app.ExecuteCommand("Name.OfCommand")`, or `app.ExecuteCommand(commandSet, id)`. `app.IsCommandAvailable(commandSet, id)` asks its `BeforeQueryStatus` first |
| Run it on an item | `app.SelectInSolutionExplorer("Project", "Folder", "File.cs")`; with no names, the solution |
| Select several items together | `app.SelectAllInSolutionExplorer([["Project"], ["Project", "Folder", "File.cs"]])` |
| See it in the context menu | `app.FindElement(ControlType.TreeItem, "File.cs").RightClick()`, then `app.FindElement(ControlType.MenuItem, "Run Coverage")` |
| Read what was written | `app.WaitForOutput("Coverage Tools", text, limit)`, `app.ReadOutputPane(name)` |
| Read the window or the margin | `app.FindElement(automationId)`, `.Find(…)` below it, `.Text()` |
| Operate it | `.Click()` does it without the mouse. `.DoubleClick()`, `.RightClick()` and `.Press(Keys.Down, Keys.Enter)` are the real ones, and `.SetText(…)` fills a box |
| Find out what there is to look for | `HarnessLog.Write(string.Join("\n", element.DescribeTree()))` |
| Open a file | `app.OpenDocument(path, line)` |
| Build a project | `app.Build("Project")`, which returns once that ends, with how many failed |
| Close and open the solution | `app.CloseSolution()`, `app.OpenSolution(path)` |
| Read a tip | `.HoverAt(place)` on what has it, and then `app.FindElement` for a `ControlType.ToolTip` |
| Read a colour | `Photo.ColorsAt(places)` |
| See what is running | `app.Processes`: all that came from Visual Studio, even after it has ended, with parents and command lines |
| Run a tool as in a terminal | `ProcessTree.Run(file, arguments, limit, directory)` |
| Ask anything else of the automation object | `app.Dte(dte => …)`. Let values out of it, never objects of Visual Studio: outside that thread nothing repeats the calls that it refuses |
| Photograph | `app.Screenshot("name")`: the file and a line in the log |
| Photograph a smaller window | `app.Screenshot("name", new Size(1280, 800), arrange)`. `arrange` opens what the photo is of, once the window has that size. For a page, where the letters of a window as large as the screen are too small |
| Make a docked window larger or smaller | `DockedWindow.SetHeight` and `SetWidth`, in `Support/`, which drag the edge between it and the editor |

## The commands that work

They are the same in both versions; the paths are those of 2022.

```text
"C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe" -all -prerelease -format xml -utf8
…\Common7\IDE\VSIXInstaller.exe /quiet /instanceIds:a2dbe8bd /rootSuffix:CoverageProbe /logFile:CoverageTools-….log D:\…\CoverageTools.Probe.vsix
…\Common7\IDE\VsRegEdit.exe set "C:\Program Files\Microsoft Visual Studio\2022\Enterprise" CoverageProbe HKCU ApplicationPrivateSettings\Microsoft\VisualStudio RoamingEnabled string 1*System.Boolean*False
…\Common7\IDE\devenv.exe /rootSuffix CoverageProbe /resetsettings General.vssettings /command File.Exit
…\Common7\IDE\devenv.exe C:\…\Sample.sln /rootSuffix CoverageProbe /log D:\…\results\ActivityLog.xml
```

The order matters: install, write the settings, reset, open. `/logFile` is a name, never a path, and the file appears in `%TEMP%`. `/log` comes last, with its file.

| Setting, in the hive | Value | Without it |
|---|---|---|
| `ApplicationPrivateSettings\Microsoft\VisualStudio`, `RoamingEnabled` | string `1*System.Boolean*False` | Settings would come from the cloud |
| `FeatureFlags\Setup\BackgroundDownload`, `Value` | dword 0 | Updates would be downloaded during the tests |
| `Text Editor`, `Report Exceptions` | dword 0 | An error of an extension in the editor would open a dialog |
| `FeatureFlags\Shell\EnableWhatsNew`, `Value` | dword 0 | The page with the news opens over the editor |
| `FeatureFlags\VS\Copilot\BadgeTip`, `Value` | dword 0 | A tip opens in the top right corner |
| `Copilot\Experiments`, `ChatWindowAutoShown` | dword 1 | The chat opens over Solution Explorer |
| `Software\Microsoft\VisualStudio\RemoteSettings` of the user, `TurnOffSwitch` | dword 1 | Notices aimed at some users would come |

The first three and the last are what the tests of Roslyn set, and nothing was tried without them. The others were found here: what they prevent was seen.

## What went wrong, and what was done about it

**The package**

- `Microsoft.VSSDK.BuildTools` 17.14 with an SDK-style project says that the build succeeded and makes no `.vsix`, with `dotnet build` and with the MSBuild of Visual Studio alike. 18.13.1091 makes it with both, on either machine, and what it makes installs in 2022 too. Check that the file is there.
- `dotnet build` is enough. It only works on Windows: the compiler of the `.vsct` and the packager are programs of the .NET Framework. Elsewhere the C# is compiled.

**The first start**

- A hive that is new stops at "Sign in to Visual Studio", with nobody to answer. `/resetsettings` with `/command File.Exit` goes through it.
- `/resetsettings` right after the installer takes 55 to 90 s. On a hive that the installer had not touched it was still running after two and a half minutes, in both versions: hence the order.
- Once, in 2026, it was still running after 4 minutes, with no window left. The harness gives it 30 s without a window and ends it. The next start was as good as any.
- Once, a 2022 ended 12 s after it was told to open the solution, with 0xC0000374, a heap that something had written over, and before it loaded the extension (job 159778921073). Why is not known: since then the harness writes down what Windows says about a crash, and opens it again.
- In 2022, a minute and a half after the start, a page asked for a work account. It belongs to no process of Visual Studio, which does not answer while the page is open: 50 s in the middle of whichever test is running. It came after the chat of Copilot and, with the settings above, never again.
- `dotnet test` leaves `MSBUILD…` and `DOTNET_…` variables in the environment of the tests, and Visual Studio would inherit them and look for the SDK where they say. The harness takes them out.
- So it does with `CI` and `GITHUB_ACTIONS`: with them, Microsoft.Testing.Platform writes the codes of colours to an output that shows them as text.

**The automation object**

- Calls come back with `RPC_E_CALL_REJECTED` while Visual Studio is busy. Only a message filter in a single-threaded apartment can repeat them, so every call goes through one thread that has it.
- While a modal dialog is open, a call does not fail: it does not return. Each has a limit of 2 minutes, after which the report photographs the dialog, writes down its text and closes it.
- `Help.About` is the dialog that the tests of the harness open **on purpose**, to see that this works: "About Microsoft Visual Studio" (2022) or "Visual Studio 2026" in the log of a run that passed is that test.
- A pane of the Output window that nothing was written to has no document, and answers `E_FAIL`.
- It takes no height for a window that is docked: `E_FAIL`. The edge between the window and the editor is dragged with the mouse.
- "Dependencies" is `*Dependencies` to the automation model. `SelectInSolutionExplorer` takes the name on the screen.
- `UIHierarchyItem.Select` with `vsUISelectionTypeToggle` adds an item to those that are selected, but takes the solution out. A click with the Ctrl key adds it to any.
- `Command.IsAvailable` may still be what it was a moment ago. It is read until it is what is expected.
- `ActivityLog.xml` is not well formed until Visual Studio ends, begins with a comment that has an error as an example, and is kept open: it is read entry by entry, sharing it for writing.

**The mouse**

- A context menu is opened with the real right button. Before pressing any, the harness makes sure that what is under the pointer is the window of the element: a notice is on top of it now and then.
- An item of a WPF tree is as wide as the tree, and as tall as all that is below it: a click in its middle hits nothing. The harness aims at its text.
- A list of WPF keeps the row that has the keyboard when it is scrolled out of sight, and UI Automation gives it in no particular place: only what is inside the list, by its height on the screen, is what a person sees.
- A row of a property grid, as in Tools > Options, is a `TreeItem` with an edge to drag in its middle. Two clicks on its name, at the left, change a value that is on or off.
- Menus are windows of their own. One that a failed test leaves open takes the next click, so the report closes it with Escape.
- A menu that has no room opens with the mouse over any of its commands, and if that one has a menu, it opens too, half a second later.
- An item of Solution Explorer is shown in the editor a moment after it gets selected, in front of the file that was there.

**The machine**

- Its screen is 1024x768, too small to read anything. `ChangeDisplaySettings` gives it 1920x1080.
- `%TEMP%` comes as `C:\Users\RUNNER~1\…`, and Visual Studio answers with the long name. The harness opens the solution by the long one.
- The processes are held in a job of Windows: whatever Visual Studio started ends with the tests, and nothing else does.

## What the extension has to do

- **A path of Solution Explorer comes from `IVsProject.GetMkDocument`**, not from `IVsHierarchy.GetCanonicalName`, which is all in lower case in an SDK-style project. A folder comes with `\` at the end.
- **The solution itself is no hierarchy**: `IVsMonitorSelection.GetCurrentSelection` gives null, with `VSITEMID_ROOT`. Its path is that of `IVsSolution.GetSolutionInfo`.
- `Assembly.Location` of an extension is in lower case too. It is fine to open files with, not to show or to compare.
- **The row that is selected in a plain WPF tree is white on white** in the dark theme, as in the window of the probe: the colours of the selection come from the theme too, `TreeViewColors.SelectedItemActiveBrushKey` and `SelectedItemActiveTextBrushKey`.
- `[ProvideToolWindow]` without a style makes a window that floats. `Style = VsDockStyle.Tabbed, Window = ToolWindowGuids80.ErrorList` puts it with the ones at the bottom.
- A margin is a `FrameworkElement`: UI Automation only sees it if it overrides `OnCreateAutomationPeer`.
- **A MEF part that cannot be composed fails in silence**: the margin just is not there. The reason is in `%LOCALAPPDATA%\Microsoft\VisualStudio\<hive>\ComponentModelCache\Microsoft.VisualStudio.Default.err`, which `Hive.ReadCompositionErrors` reads, and in the report of a test that fails. The lines with nothing but `- C:\….dll` in that file are the list of all the assemblies, not errors.
- A `.gitignore` with `bin/` hides `c8/bin/`, and the `.vsix` goes without it: the probe has an exception for it.

## 2022 and 2026

| | 2022 | 2026 |
|---|---|---|
| Machine | `windows-2022`: Windows Server 2022, 4 processors, 16 GB | `windows-2025`: Windows Server 2025, 4 processors, 16 GB. `windows-latest` and `windows-2025-vs2026` are the same image today |
| Visual Studio | Enterprise 17.14.46 (17.14.37930.15) | Enterprise 18.13.0 (18.13.12503.80) |
| Workload for extensions | 17.14.36015.10, SDK 17.14.36510.44 | 18.9.11915.232, SDK 18.13.12501.278 |
| Automation object | `!VisualStudio.DTE.17.0:<process>` | `!VisualStudio.DTE.18.0:<process>` |
| Page for a work account | In all 3 runs without the settings | Never |
| Windows open after the reset | Solution Explorer | Solution Explorer, Git Changes |
| Notice of an update, a few seconds in a corner | Always | Always |
| Tools > Options | A dialog | A document. For an extension with a `DialogPage` it has a link, "General", that opens the dialog of 2022 |
| The line of the caret, in an editor | Has a frame around it | Is washed from side to side, over the margins of the extensions too |

Nothing in the extension nor in the tests asks which version it is.

## Where the time goes

Seconds, in the nine runs since the order is install, settings, reset, open (17 installations that ended):

| | 2022 | 2026 |
|---|---|---|
| Make the `.vsix`, once for both | | 48 to 73 |
| Build the tests | 21 to 29 | 24 to 35 |
| Install the extension | 206 to 297, median 216 | 151 to 223, median 169 |
| Settings and first start | 58 to 81, median 60 | 55 to 88, median 70 |
| Open the solution | 15 to 27, median 19 | 5 to 8, median 6 |
| The 15 tests | 45 to 50 | 45 to 60 |
| Close | 1 to 2 | 1 to 12 |
| **The whole job** | **About 7 minutes** | **About 6 minutes** |

- **Most of the installation is not about our hive.** Watched once in each version: in 2022 the extension was in place, and the log said `completed successfully`, after 52 s of 228; in 2026, after 46 s of 163. The rest is `devenv /updateconfiguration`, which the installer runs without `/rootSuffix`, and which writes nothing in our hive. The harness waits for it because the exit code comes after it. How much there is to gain by not waiting is not known: the first `devenv` of a new machine is slow whatever it does, and this one spares ours that.
- That step once took more than the 5 minutes that the harness gave the installer, on a 2022 (job 159009685428). The limit is 10 minutes since.
- Each test takes from a tenth of a second to 10 s. The limits are for when something is wrong: 10 minutes to install, 5 to start, 3 to load the solution, 2 for a call, 30 s for something to appear on the screen.
