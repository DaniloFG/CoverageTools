param([string]$Results, [string]$Solution)
. (Join-Path $PSScriptRoot 'common.ps1')
New-Item -ItemType Directory -Force $Results | Out-Null
$instance = & $vswhere -latest -prerelease -products '*' -format json | ConvertFrom-Json | ForEach-Object { $_ }
$ide = Join-Path $instance.installationPath 'Common7\IDE'
$devenv = Join-Path $ide 'devenv.exe'
$hive = 'ProbeFirst'
$local = "$env:LOCALAPPDATA\Microsoft\VisualStudio\$(([version]$instance.installationVersion).Major).0_$($instance.instanceId)$hive"
Say "$($instance.displayName) $($instance.installationVersion)"
[Native]::Resize(1920, 1080) | Out-Null

function Chain([int]$id) {
    for ($depth = 0; $depth -lt 6 -and $id; $depth++) {
        $process = Get-CimInstance Win32_Process -Filter "ProcessId=$id"
        if (-not $process) { break }
        $line = "$($process.CommandLine)"
        Say "      $(' ' * $depth)$($process.Name) ($id): $($line.Substring(0, [Math]::Min(400, $line.Length)))"
        if ($process.Name -eq 'devenv.exe') { break }
        $id = $process.ParentProcessId
    }
}

# Every window of every program, as it comes and goes, until the process ends or the time is up.
function Follow([Diagnostics.Process]$process, [string]$prefix, [int]$seconds) {
    $started = [Diagnostics.Stopwatch]::StartNew(); $known = @{}; $photos = 0
    foreach ($window in [Native]::Windows(0)) { $known[($window -split ' ')[0]] = $window }
    while ($started.Elapsed.TotalSeconds -lt $seconds -and -not $process.HasExited) {
        $current = @{}
        foreach ($window in [Native]::Windows(0)) { if ($window -notmatch ' \d+x[0-2]( |$)| [0-2]x\d+( |$)') { $current[($window -split ' ')[0]] = $window } }
        $changed = $false
        foreach ($handle in $current.Keys) {
            if (-not $known.ContainsKey($handle)) {
                $changed = $true
                Say "  + $([int]$started.Elapsed.TotalSeconds) s $($current[$handle])"
                if ($current[$handle] -match '^\S+ (\w[\w.]*)\((\d+)\)' -and $Matches[1] -ne 'devenv') { Chain ([int]$Matches[2]) }
            }
        }
        foreach ($handle in @($known.Keys)) { if (-not $current.ContainsKey($handle)) { if ($known[$handle] -match 'devenv' -or $changed) { Say "  - $([int]$started.Elapsed.TotalSeconds) s $($known[$handle])" } } }
        $known = $current
        if ($changed -and $photos -lt 9) { Start-Sleep -Milliseconds 1200; $photos++; Photo (Join-Path $Results "$prefix-$photos-$([int]$started.Elapsed.TotalSeconds)s.png") }
        Start-Sleep -Milliseconds 700
    }
    if ($process.HasExited) { Say "exited with $($process.ExitCode) after $([int]$started.Elapsed.TotalSeconds) s"; return }
    $process.Refresh()
    Say "still running after $([int]$started.Elapsed.TotalSeconds) s: $($process.Threads.Count) threads, $([int]$process.TotalProcessorTime.TotalSeconds) s of processor, responding=$($process.Responding)"
}

function Start-Devenv([string[]]$arguments) {
    Say "devenv $($arguments -join ' ')"
    $process = Start-Process -FilePath $devenv -ArgumentList $arguments -PassThru
    $null = $process.Handle
    return $process
}

function Children([int]$id) {
    Get-CimInstance Win32_Process -Filter "ParentProcessId=$id" | ForEach-Object { Say "    child $($_.Name) ($($_.ProcessId))" }
}

function Snapshot([string]$name) {
    $file = Join-Path $Results "$name.reg"
    & reg.exe load HKU\ProbeHive (Join-Path $local 'privateregistry.bin') 2>&1 | ForEach-Object { Say "  load: $_" }
    & reg.exe export HKU\ProbeHive $file /y 2>&1 | Out-Null
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    & reg.exe unload HKU\ProbeHive 2>&1 | ForEach-Object { Say "  unload: $_" }
    $values = @{}; $key = ''
    foreach ($line in [IO.File]::ReadLines($file)) {
        if ($line.StartsWith('[')) { $key = $line } elseif ($line -match '^("(?:[^"\\]|\\.)*"|@)=(.*)$') { $values["$key $($Matches[1])"] = $Matches[2] }
    }
    Say "  $name has $($values.Count) values"
    return $values
}

Section 'Settings before the first start'
$edit = Join-Path $ide 'VsRegEdit.exe'
& $edit set $instance.installationPath $hive HKCU 'ApplicationPrivateSettings\Microsoft\VisualStudio' RoamingEnabled string '1*System.Boolean*False'
& $edit set $instance.installationPath $hive HKCU 'FeatureFlags\Setup\BackgroundDownload' Value dword 0
& $edit set $instance.installationPath $hive HKCU 'Text Editor' 'Report Exceptions' dword 0
& reg.exe add 'HKCU\Software\Microsoft\VisualStudio\RemoteSettings' /f /t REG_DWORD /v TurnOffSwitch /d 1

Section 'First start: reset and exit'
$log = Join-Path $Results 'reset-activity.xml'
$process = Start-Devenv @('/rootSuffix', $hive, '/resetsettings', 'General.vssettings', '/command', 'File.Exit', '/log', "`"$log`"")
Follow $process 'reset' 150
if (-not $process.HasExited) { Children $process.Id; KillTree $process.Id; Start-Sleep -Seconds 2 }
Tail $log 12
Get-ChildItem $local | ForEach-Object { Say "  $($_.Name) $($_.Length)" }
$before = Snapshot 'before'

Section 'Second start: the solution'
$log = Join-Path $Results 'open-activity.xml'
$process = Start-Devenv @("`"$Solution`"", '/rootSuffix', $hive, '/log', "`"$log`"")
Follow $process 'open' 130
Photo (Join-Path $Results 'open-end.png')
$process.Refresh()
Say "close the main window: $($process.CloseMainWindow())"
Follow $process 'close' 90
if (-not $process.HasExited) { Children $process.Id; KillTree $process.Id; Start-Sleep -Seconds 2 }
Get-ChildItem $local | ForEach-Object { Say "  $($_.Name) $($_.Length)" }
foreach ($file in Get-ChildItem $local -Filter '*.json') { Say "content of $($file.Name)"; Get-Content $file.FullName -TotalCount 80 | ForEach-Object { [Console]::Out.WriteLine("    $_") } }

Section 'What the second start left in the registry'
$after = Snapshot 'after'
foreach ($name in ($after.Keys | Sort-Object)) {
    if ($after[$name] -ne $before[$name] -and $name -notmatch '_Config\\|MRU|\\Cache|Telemetry|WindowLayout|\\FontAndColors|Menus|CLSID') {
        $line = "$name = $($after[$name])"
        [Console]::Out.WriteLine('    ' + $line.Substring(0, [Math]::Min(300, $line.Length)))
    }
}

Section 'The installer, on a hive that has already been started'
$vsix = Get-ChildItem $Results -Recurse -Filter '*.vsix' | Select-Object -First 1
if ($vsix) { $null = Run (Join-Path $ide 'VSIXInstaller.exe') @('/quiet', "/instanceIds:$($instance.instanceId)", "/rootSuffix:$hive", '/logFile:probe-second.log', "`"$($vsix.FullName)`"") 240 }
