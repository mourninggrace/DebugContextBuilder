#Requires -Version 7
<#
.SYNOPSIS
    Creates (or refreshes) the "Debug Context Builder.lnk" desktop shortcut that
    points at the single-file published exe in publish\.

.DESCRIPTION
    Run after `dotnet publish ... -o publish` (step 12 in AGENTS.md). The shortcut
    gets the app icon from the exe itself, opens in the publish folder (so relative
    sidecar files resolve), and is verified after creation by resolving its target.
#>
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$exePath  = Join-Path $repoRoot 'publish\DebugContextBuilder.exe'
$lnkPath  = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Debug Context Builder.lnk'

if (-not (Test-Path $exePath)) {
    throw "Published exe not found: $exePath — run dotnet publish first."
}

$shell = New-Object -ComObject WScript.Shell   # .NET Framework COM; works fine in pwsh 7
$lnk = $shell.CreateShortcut($lnkPath)
$lnk.TargetPath       = $exePath
$lnk.WorkingDirectory = Split-Path -Parent $exePath
$lnk.IconLocation     = "$exePath,0"
$lnk.Description      = 'Debug Context Builder — highlight an error, press Ctrl+Shift+D'
$lnk.WindowStyle      = 1
$lnk.Save()

# Verify: the shortcut must resolve back to the exe we intended.
$resolved = $shell.CreateShortcut($lnkPath)
if ($resolved.TargetPath -ne $exePath) {
    throw "Shortcut verification failed: target is '$($resolved.TargetPath)', expected '$exePath'."
}
Write-Host "OK: $lnkPath -> $exePath"