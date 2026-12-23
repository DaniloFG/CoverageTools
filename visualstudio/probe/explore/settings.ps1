# Runs in PowerShell 7: the registrations of the settings are JSON with comments.
param([string]$Results)
$ErrorActionPreference = 'Continue'
$instance = & (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe') -latest -prerelease -products '*' -format json | ConvertFrom-Json
$ide = Join-Path $instance.installationPath 'Common7\IDE'
$interesting = 'whats.?new|startup|copilot|sign.?in|account|notif|mcp|azure|intellicode|roam|sync|update|download|telemetry|welcome|badge'
"$($instance.displayName) $($instance.installationVersion)"

'=== Settings'
$files = Get-ChildItem $ide -Recurse -Filter '*registration.json' -ErrorAction SilentlyContinue
"$($files.Count) registration files"
foreach ($file in $files) {
    try { $json = Get-Content $file.FullName -Raw | ConvertFrom-Json -AsHashtable -Depth 60 } catch { "unreadable $($file.FullName): $_"; continue }
    if (-not $json.properties) { continue }
    foreach ($name in $json.properties.Keys) {
        if ($name -match $interesting) {
            $value = $json.properties[$name]
            "$name | $($value.type) | default $($value.default | ConvertTo-Json -Compress -Depth 5) | $($value.title) | $($value.migration | ConvertTo-Json -Compress -Depth 20) | $($file.Name)"
        }
    }
}

'=== Files about news, Copilot and Azure'
Get-ChildItem $ide -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'whatsnew|azmcp|mcp.*\.json$|IdentityProxy|\.mcp' } | Select-Object -First 60 | ForEach-Object { "$($_.FullName.Substring($ide.Length)) $($_.Length)" }

'=== Text in the programs that show the news'
Get-ChildItem $ide -Recurse -File -Include '*WhatsNew*.dll' -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch 'resources' } | Select-Object -First 5 | ForEach-Object {
    "--- $($_.FullName)"
    $bytes = [IO.File]::ReadAllBytes($_.FullName)
    foreach ($shift in 0, 1) {
        [regex]::Matches([Text.Encoding]::Unicode.GetString($bytes, $shift, $bytes.Length - $shift), '[\x20-\x7e]{6,200}') | ForEach-Object { $_.Value } | Where-Object { $_ -match 'show|whats|setting|option|open|\\|update' } | Select-Object -Unique -First 80
    }
}

'=== Registrations in pkgdef'
Get-ChildItem $ide -Recurse -Filter '*.pkgdef' -ErrorAction SilentlyContinue | Select-String -Pattern 'WhatsNew|What.s New|FeatureFlags\\.*(Copilot|Mcp|Azure|SignIn|WhatsNew)' | Select-Object -First 80 | ForEach-Object { "$($_.Path.Substring($ide.Length)):$($_.LineNumber): $($_.Line)" }

'=== What the image itself has in its hives'
foreach ($hive in Get-ChildItem "$env:LOCALAPPDATA\Microsoft\VisualStudio" -Directory) {
    "--- $($hive.Name)"
    Get-ChildItem $hive.FullName | ForEach-Object { "  $($_.Name) $($_.Length)" }
    foreach ($file in Get-ChildItem $hive.FullName -Filter '*.json') { "  content of $($file.Name):"; Get-Content $file.FullName -TotalCount 60 }
}
