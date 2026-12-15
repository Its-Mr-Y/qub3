# Run from extracted, independently verified package. No elevation required.
param([switch]$ReplaceExisting)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')
if (-not $env:LOCALAPPDATA) { throw 'LOCALAPPDATA is unavailable' }
Assert-Qub3RealDirectory $env:LOCALAPPDATA
Assert-Qub3RealDirectory $PSScriptRoot
$manifest = Get-Qub3Manifest (Join-Path $PSScriptRoot 'PACKAGE-MANIFEST.json')
$payload = Join-Path $PSScriptRoot 'QUB3-Native'
Assert-Qub3Tree $payload $manifest $false
$qub3Home = Join-Path $env:LOCALAPPDATA 'QUB3'
if (-not (Test-Path -LiteralPath $qub3Home)) { New-Item -ItemType Directory -Path $qub3Home | Out-Null }
Assert-Qub3RealDirectory $qub3Home
$target = Join-Path $qub3Home 'NativeClient'
$old = $null
if (Test-Path -LiteralPath $target) {
    if (-not $ReplaceExisting) { throw 'NativeClient exists. No files changed. Pass -ReplaceExisting to explicitly replace a verified prior installation.' }
    Assert-Qub3RealDirectory $target
    $old = Get-Qub3Manifest (Join-Path $target 'PACKAGE-MANIFEST.json')
    Assert-Qub3Tree $target $old $true # Refuse user files/modified executables, even with confirmation.
}
$stage = Join-Path $qub3Home ('.qub3-stage-' + [guid]::NewGuid().ToString('N'))
$previous = Join-Path $qub3Home ('.qub3-previous-' + [guid]::NewGuid().ToString('N'))
$previousMoved = $false
$targetMoved = $false
try {
    Copy-Item -LiteralPath $payload -Destination $stage -Recurse -ErrorAction Stop
    foreach ($file in @('Common.ps1', 'Uninstall.ps1', 'PACKAGE-MANIFEST.json')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination (Join-Path $stage $file)
    }
    Assert-Qub3Tree $stage $manifest $true
    if ($old) { Move-Item -LiteralPath $target -Destination $previous; $previousMoved = $true }
    Move-Item -LiteralPath $stage -Destination $target
    $targetMoved = $true
    if ($previousMoved) { Remove-Qub3VerifiedTree $previous $old; $previousMoved = $false }
    Write-Host "Installed $($manifest.buildId) at $target. No save/account directories touched."
} catch {
    if (-not $targetMoved -and $previousMoved -and -not (Test-Path -LiteralPath $target)) {
        Move-Item -LiteralPath $previous -Destination $target
    }
    if (Test-Path -LiteralPath $stage) {
        # Only remove a complete, verified staging tree; leave an imperfect stage for manual review.
        try { Remove-Qub3VerifiedTree $stage $manifest } catch { Write-Warning "Review incomplete staging folder: $stage" }
    }
    throw
}
