# Saves a picture of one WinOrbit window (found by its exact title) without capturing anything else on screen.
#   .\tools\winshot.ps1 -Title 'WinOrbit' -Out shot.png
#   .\tools\winshot.ps1 -Title 'WinOrbit game bar' -Out bar.png -Rect   # also prints the window's position
# Window titles: 'WinOrbit' (main window), 'WinOrbit Island', 'WinOrbit game bar'.
param([string]$Title = 'WinOrbit', [string]$Out = 'shot.png', [switch]$Rect)
$ErrorActionPreference = 'Stop'
if (-not ('WinShot' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'WinShot.cs') -ReferencedAssemblies System.Drawing.Common,System.Drawing.Primitives,System.Private.Windows.Core,System.Private.Windows.GdiPlus,System.Runtime,System.Runtime.InteropServices,System.Private.CoreLib,System.Collections
}
[WinShot]::Aware()
$h = [WinShot]::Find($Title)
if ($h -eq [IntPtr]::Zero) { throw "No visible window titled '$Title'." }
$full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
if (-not [WinShot]::Save($h, $full)) { throw "Capture failed." }
if ($Rect) { "rect: " + [WinShot]::RectOf($h) }
$full
