param([string]$Vsix)
# Where the installer spends its time: every process that comes and goes while it runs, and what the installer itself does.
. (Join-Path $PSScriptRoot 'common.ps1')
$instance = & $vswhere -latest -prerelease -products '*' -format json | ConvertFrom-Json | ForEach-Object { $_ }
$ide = Join-Path $instance.installationPath 'Common7\IDE'
$suffix = 'ProbeInstaller'
$local = "$env:LOCALAPPDATA\Microsoft\VisualStudio\$(([version]$instance.installationVersion).Major).0_$($instance.instanceId)$suffix"
$log = "probe-installer-$([guid]::NewGuid().ToString('N')).log"
Say "$($instance.displayName) $($instance.installationVersion)"

$known = @{}
Get-CimInstance Win32_Process | ForEach-Object { $known[[int]$_.ProcessId] = $_ }
$arguments = '/quiet', "/instanceIds:$($instance.instanceId)", "/rootSuffix:$suffix", "/logFile:$log", (Resolve-Path $Vsix).Path
Say "VSIXInstaller $($arguments -join ' ')"
$start = Get-Date
$script:clock.Restart()
$installer = Start-Process -FilePath (Join-Path $ide 'VSIXInstaller.exe') -ArgumentList $arguments -PassThru
$null = $installer.Handle
$reported = 0
while (-not $installer.HasExited -and $script:clock.Elapsed.TotalSeconds -lt 420) {
    $current = @{}
    foreach ($process in Get-CimInstance Win32_Process) { $current[[int]$process.ProcessId] = $process }
    foreach ($id in $current.Keys) {
        if (-not $known.ContainsKey($id)) {
            $process = $current[$id]
            $line = "$($process.CommandLine)"
            Say "  + $($process.Name) ($id) of $($process.ParentProcessId): $($line.Substring(0, [Math]::Min(500, $line.Length)))"
        }
    }
    foreach ($id in $known.Keys) {
        if (-not $current.ContainsKey($id)) {
            $process = $known[$id]
            Say ('  - {0} ({1}) after {2:0.0} s of processor' -f $process.Name, $id, (($process.KernelModeTime + $process.UserModeTime) / 1e7))
        }
    }
    $known = $current
    if ($script:clock.Elapsed.TotalSeconds - $reported -ge 10) {
        $reported = $script:clock.Elapsed.TotalSeconds
        $busy = $current.Values | Where-Object { $_.ProcessId -eq $installer.Id -or $_.Name -match 'devenv|VSIX|setup|ServiceHub' }
        foreach ($process in $busy) {
            Say ('    {0} ({1}): {2:0.0} s of processor, read {3:0} MB, wrote {4:0} MB, {5} threads' -f $process.Name, $process.ProcessId,
                (($process.KernelModeTime + $process.UserModeTime) / 1e7), ($process.ReadTransferCount / 1MB), ($process.WriteTransferCount / 1MB), $process.ThreadCount)
        }
    }
    Start-Sleep -Milliseconds 700
}
Say "exit code $($installer.ExitCode)"

Section 'Log of the installer'
Get-Content (Join-Path $env:TEMP $log) | ForEach-Object { [Console]::Out.WriteLine("    $_") }

Section 'What was written in the hive, by time'
Get-ChildItem $local -Recurse -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 60 | ForEach-Object {
    [Console]::Out.WriteLine(('    {0,6:0.0} s {1} {2}' -f ($_.LastWriteTime - $start).TotalSeconds, $_.FullName.Substring($local.Length), $_.Length))
}

Section 'Files of the instance written meanwhile'
Get-ChildItem $ide, "$env:ProgramData\Microsoft\VisualStudio", $env:TEMP -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -gt $start } | Sort-Object LastWriteTime | Select-Object -First 60 | ForEach-Object {
    [Console]::Out.WriteLine(('    {0,6:0.0} s {1} {2}' -f ($_.LastWriteTime - $start).TotalSeconds, $_.FullName, $_.Length))
}
