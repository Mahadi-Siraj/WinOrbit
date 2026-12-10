# Backs up or restores the user's WinOrbit settings, data and themes around a real-machine test (AGENTS.md rule).
#   .\tools\user-data.ps1 -Backup  -To <folder>
#   .\tools\user-data.ps1 -Restore -To <folder>     # stops WinOrbit first, then restarts the installed copy
param([switch]$Backup, [switch]$Restore, [Parameter(Mandatory)][string]$To)
$ErrorActionPreference = 'Stop'
$app = Join-Path $env:APPDATA 'WinOrbit'
$installed = Join-Path $env:LOCALAPPDATA 'Programs\WinOrbit\WinOrbit.exe'
if ($Backup -eq $Restore) { throw 'Use exactly one of -Backup or -Restore.' }
if ($Backup) {
    New-Item -ItemType Directory -Force $To | Out-Null
    foreach ($f in 'settings.json', 'data.json') { if (Test-Path "$app\$f") { Copy-Item "$app\$f" $To -Force } }
    if (Test-Path "$app\themes") { Remove-Item "$To\themes" -Recurse -Force -ErrorAction SilentlyContinue; Copy-Item "$app\themes" "$To\themes" -Recurse }
    "backed up to $To"
} else {
    if (-not (Test-Path "$To\settings.json")) { throw "No backup in $To." }
    Get-Process WinOrbit -ErrorAction SilentlyContinue | Stop-Process; Start-Sleep 1
    foreach ($f in 'settings.json', 'data.json') { if (Test-Path "$To\$f") { Copy-Item "$To\$f" $app -Force } }
    if (Test-Path "$To\themes") { Remove-Item "$app\themes" -Recurse -Force -ErrorAction SilentlyContinue; Copy-Item "$To\themes" "$app\themes" -Recurse }
    "restored from $To"
    if (Test-Path $installed) { Start-Process $installed '--startup'; 'restarted the installed copy' }
}
