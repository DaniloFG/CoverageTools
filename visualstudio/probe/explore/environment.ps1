param([string]$Results, [string]$Solution)
. (Join-Path $PSScriptRoot 'common.ps1')
New-Item -ItemType Directory -Force $Results | Out-Null

Section 'Machine'
$system = Get-CimInstance Win32_OperatingSystem
Say "$($system.Caption) $($system.Version), $env:NUMBER_OF_PROCESSORS processors, $([int]($system.TotalVisibleMemorySize / 1MB)) GB, free disk: $((Get-PSDrive -PSProvider FileSystem | ForEach-Object { "$($_.Name) $([int]($_.Free / 1GB)) GB" }) -join ', ')"
Say "ImageOS=$env:ImageOS ImageVersion=$env:ImageVersion"
Say "TEMP=$env:TEMP RUNNER_TEMP=$env:RUNNER_TEMP LOCALAPPDATA=$env:LOCALAPPDATA"
Say "PowerShell $($PSVersionTable.PSVersion), .NET Framework release $((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release)"

Section 'Visual Studio (vswhere)'
& $vswhere -all -prerelease -products '*' -format json
Section 'Packages for extensions and .NET'
& $vswhere -all -prerelease -products '*' -include packages -format json | ConvertFrom-Json | ForEach-Object { $_ } | ForEach-Object {
    Say "$($_.displayName) $($_.installationVersion) $($_.instanceId)"
    $_.packages | Where-Object { $_.id -match 'VSSDK|VisualStudioExtension|Component\.CoreEditor$|Workload\.|TestTools|CodeCoverage|Copilot|IntelliCode' -and $_.type -match 'Workload|Component|Product' } | ForEach-Object { Say "  $($_.type) $($_.id) $($_.version)" }
}
Section 'Programs'
foreach ($path in (& $vswhere -all -prerelease -products '*' -property installationPath)) {
    foreach ($file in 'Common7\IDE\devenv.exe', 'Common7\IDE\devenv.com', 'Common7\IDE\VSIXInstaller.exe', 'Common7\IDE\VsRegEdit.exe', 'Common7\IDE\VSRegEdit.exe.config', 'MSBuild\Current\Bin\MSBuild.exe', 'MSBuild\Current\Bin\amd64\MSBuild.exe', 'VSSDK\VisualStudioIntegration\Tools\Bin\VsixPublisher.exe', 'MSBuild\Microsoft\VisualStudio\v17.0\VSSDK\Microsoft.VsSDK.targets', 'MSBuild\Microsoft\VisualStudio\v18.0\VSSDK\Microsoft.VsSDK.targets', 'Common7\IDE\Profiles\General.vssettings') {
        $full = Join-Path $path $file
        if (Test-Path $full) { Say "$full $((Get-Item $full).VersionInfo.FileVersion)" } else { Say "MISSING $full" }
    }
}
Say 'dotnet:'
& dotnet --list-sdks
Get-ChildItem "$env:LOCALAPPDATA\Microsoft\VisualStudio" -ErrorAction SilentlyContinue | ForEach-Object { Say "hive $($_.FullName) $($_.LastWriteTime)" }

Section 'Session'
$identity = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
Say "interactive=$([Environment]::UserInteractive) session=$((Get-Process -Id $PID).SessionId) console session=$([Native]::WTSGetActiveConsoleSessionId()) remote=$([Windows.Forms.SystemInformation]::TerminalServerSession) station=$([Native]::Station()) administrator=$($identity.IsInRole('Administrators')) UAC=$((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System').EnableLUA)"
& query.exe session 2>&1 | ForEach-Object { Say "  $_" }
Say "explorer: $((Get-Process explorer -ErrorAction SilentlyContinue | ForEach-Object { $_.Id }) -join ',')"
Say "screen $([Windows.Forms.SystemInformation]::VirtualScreen), work area $([Windows.Forms.Screen]::PrimaryScreen.WorkingArea)"
Say "modes: $([Native]::Modes() -join ' ')"
Say "adapter: $((Get-CimInstance Win32_VideoController | ForEach-Object { "$($_.Name) $($_.CurrentHorizontalResolution)x$($_.CurrentVerticalResolution)" }) -join '; ')"
Say 'visible windows:'
[Native]::Windows(0) | ForEach-Object { Say "  $_" }
Photo (Join-Path $Results 'desktop.png')
Say "resize to 1920x1080: $([Native]::Resize(1920, 1080)) (0 is success), screen now $([Windows.Forms.Screen]::PrimaryScreen.Bounds)"
Photo (Join-Path $Results 'desktop-resized.png')

foreach ($instance in (& $vswhere -latest -prerelease -products '*' -format json | ConvertFrom-Json | ForEach-Object { $_ })) {
    $ide = Join-Path $instance.installationPath 'Common7\IDE'
    Section 'devenv /?'
    & (Join-Path $ide 'devenv.com') '/?' 2>&1 | ForEach-Object { [Console]::Out.WriteLine("    $_") }
    Section 'VsRegEdit without arguments'
    & (Join-Path $ide 'VsRegEdit.exe') 2>&1 | ForEach-Object { [Console]::Out.WriteLine("    $_") }

    Section 'VSIXInstaller /? (a window)'
    $usage = Start-Process -FilePath (Join-Path $ide 'VSIXInstaller.exe') -ArgumentList '/?' -PassThru
    Start-Sleep -Seconds 12
    Get-Process VSIXInstaller -ErrorAction SilentlyContinue | ForEach-Object { [Native]::Windows($_.Id) } | ForEach-Object { Say "  $_"; ReadWindow ($_ -split ' ')[0] }
    Photo (Join-Path $Results 'vsixinstaller-usage.png')
    KillTree $usage.Id

    Section 'First start of a new hive, nothing prepared'
    $log = Join-Path $Results 'fresh-activity.xml'
    $devenv = Start-Process -FilePath (Join-Path $ide 'devenv.exe') -ArgumentList "`"$Solution`"", '/rootSuffix', 'ProbeFresh', '/log', "`"$log`"" -PassThru
    $null = $devenv.Handle
    Watch $devenv 'fresh' 240 "'Sample" 40
    KillTree $devenv.Id
    ActivityErrors $log
}
