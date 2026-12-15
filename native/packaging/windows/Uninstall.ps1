# Per-user uninstall: remove only verified package files, never saves/account data.
param([switch]$ConfirmRemove)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')
if (-not $ConfirmRemove) { throw 'No files changed. Pass -ConfirmRemove to uninstall the verified NativeClient directory.' }
if (-not $env:LOCALAPPDATA) { throw 'LOCALAPPDATA is unavailable' }
Assert-Qub3RealDirectory $env:LOCALAPPDATA
$qub3Home = Join-Path $env:LOCALAPPDATA 'QUB3'
Assert-Qub3RealDirectory $qub3Home
$target = Join-Path $qub3Home 'NativeClient'
Assert-Qub3RealDirectory $target
$actualScript = [System.IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
if (-not [string]::Equals($actualScript, [System.IO.Path]::GetFullPath($target).TrimEnd('\'), [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'Run the installed NativeClient/Uninstall.ps1, not a script from another directory.'
}
$manifest = Get-Qub3Manifest (Join-Path $target 'PACKAGE-MANIFEST.json')
Remove-Qub3VerifiedTree $target $manifest
Write-Host 'Removed verified NativeClient files. Other LocalAppData/QUB3 content retained.'
