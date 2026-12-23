param([string]$Results, [string]$Probe, [string]$Solution)
. (Join-Path $PSScriptRoot 'common.ps1')
New-Item -ItemType Directory -Force $Results | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem

$instance = & $vswhere -latest -prerelease -products '*' -format json | ConvertFrom-Json | ForEach-Object { $_ }
$ide = Join-Path $instance.installationPath 'Common7\IDE'
$msbuild = Join-Path $instance.installationPath 'MSBuild\Current\Bin\amd64\MSBuild.exe'
Say "$($instance.displayName) $($instance.installationVersion)"

$packages = @()
foreach ($tools in '18.13.1091', '17.14.2142') {
    foreach ($engine in 'dotnet', 'msbuild') {
        Section "Build with $engine and BuildTools $tools"
        $folder = Join-Path $env:RUNNER_TEMP "build-$engine-$tools"
        Copy-Item $Probe $folder -Recurse
        $project = Join-Path $folder 'ProbeExtension\ProbeExtension.csproj'
        $started = [Diagnostics.Stopwatch]::StartNew()
        if ($engine -eq 'dotnet') {
            & dotnet build $project -c Release -nologo -v m "-p:VssdkBuildToolsVersion=$tools"
        } else {
            & $msbuild $project /restore /nologo /v:m /p:Configuration=Release "/p:VssdkBuildToolsVersion=$tools"
        }
        $code = $LASTEXITCODE
        $vsix = Get-ChildItem $folder -Recurse -Filter '*.vsix' | Select-Object -First 1
        Say ("RESULT {0} {1}: exit code {2}, {3:0.0} s, {4}" -f $engine, $tools, $code, $started.Elapsed.TotalSeconds, $(if ($vsix) { "$($vsix.Name) $($vsix.Length) bytes" } else { 'NO VSIX' }))
        if ($vsix) {
            $zip = [IO.Compression.ZipFile]::OpenRead($vsix.FullName)
            foreach ($entry in $zip.Entries) { Say "    $($entry.FullName) $($entry.Length)" }
            foreach ($name in 'extension.vsixmanifest', 'CoverageTools.Probe.pkgdef', 'manifest.json') {
                $entry = $zip.GetEntry($name)
                if ($entry) { $reader = New-Object IO.StreamReader $entry.Open(); Say "--- $name"; [Console]::Out.WriteLine($reader.ReadToEnd()); $reader.Dispose() }
            }
            $zip.Dispose()
            if ($code -eq 0) { $packages += $vsix.FullName; Copy-Item $vsix.FullName (Join-Path $Results "$engine-$tools.vsix") }
        }
    }
}

if (-not $packages) { Say 'Nothing to install.'; exit 1 }

Section 'Install in a hive that does not exist yet'
[Native]::Resize(1920, 1080) | Out-Null
$hive = "ProbeA"
$null = Run (Join-Path $ide 'VSIXInstaller.exe') @('/quiet', "/instanceIds:$($instance.instanceId)", "/rootSuffix:$hive", '/logFile:probe-install.log', "`"$($packages[0])`"") 240
Get-ChildItem $env:TEMP -Filter '*.log' | Sort-Object LastWriteTime -Descending | Select-Object -First 8 | ForEach-Object { Say "  log $($_.FullName) $($_.Length) $($_.LastWriteTime)" }
Tail (Join-Path $env:TEMP 'probe-install.log') 80
$local = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\VisualStudio" -Directory | Where-Object { $_.Name -like "*$hive" }
foreach ($folder in $local) {
    Say "hive $($folder.FullName)"
    Get-ChildItem $folder.FullName | ForEach-Object { Say "  $($_.Name) $($_.Length)" }
    Get-ChildItem (Join-Path $folder.FullName 'Extensions') -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { Say "  $($_.FullName.Substring($folder.FullName.Length)) $($_.Length)" }
}

Section 'Prepare the hive'
$edit = Join-Path $ide 'VsRegEdit.exe'
foreach ($value in @(
    @('ApplicationPrivateSettings\Microsoft\VisualStudio', 'RoamingEnabled', 'string', '1*System.Boolean*False'),
    @('FeatureFlags\Setup\BackgroundDownload', 'Value', 'dword', '0'),
    @('Text Editor', 'Report Exceptions', 'dword', '0'))) {
    $started = [Diagnostics.Stopwatch]::StartNew()
    $output = & $edit set $instance.installationPath $hive HKCU $value[0] $value[1] $value[2] $value[3] 2>&1
    Say ("VsRegEdit {0}\{1}: exit code {2}, {3:0.0} s: {4}" -f $value[0], $value[1], $LASTEXITCODE, $started.Elapsed.TotalSeconds, ($output -join ' | '))
}
& reg.exe add 'HKCU\Software\Microsoft\VisualStudio\RemoteSettings' /f /t REG_DWORD /v TurnOffSwitch /d 1
$reset = Run (Join-Path $ide 'devenv.exe') @('/rootSuffix', $hive, '/resetsettings', 'General.vssettings', '/command', 'File.Exit') 240
if (-not $reset.HasExited) { Photo (Join-Path $Results 'reset-stuck.png'); foreach ($window in [Native]::Windows($reset.Id)) { ReadWindow ($window -split ' ')[0] }; KillTree $reset.Id }

Section 'Open the solution with the extension'
$log = Join-Path $Results 'prepared-activity.xml'
$devenv = Start-Process -FilePath (Join-Path $ide 'devenv.exe') -ArgumentList "`"$Solution`"", '/rootSuffix', $hive, '/log', "`"$log`"" -PassThru
$null = $devenv.Handle
Watch $devenv 'prepared' 240 "'Sample" 40
KillTree $devenv.Id
ActivityErrors $log
