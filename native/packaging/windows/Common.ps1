Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-Qub3RealDirectory([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Container)) { throw "Missing directory: $Path" }
    $item = Get-Item -LiteralPath $Path -Force
    if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Junction/reparse directory refused: $Path"
    }
}
function Assert-Qub3Relative([string]$Relative) {
    if ([string]::IsNullOrWhiteSpace($Relative) -or $Relative.StartsWith('/') -or
        $Relative.Contains('\') -or $Relative.Contains(':') -or
        $Relative -match '[\x00-\x1f]' -or $Relative -match '(^|/)\.\.?(/|$)') {
        throw "Unsafe package relative path: $Relative"
    }
    foreach ($part in $Relative.Split('/')) {
        if (-not $part -or $part.EndsWith('.') -or $part.EndsWith(' ') -or
            $part.StartsWith('.') -or $part -match '^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)') {
            throw "Unsafe Windows filename: $Relative"
        }
    }
}
function Get-Qub3Manifest([string]$ManifestFile) {
    if (-not (Test-Path -LiteralPath $ManifestFile -PathType Leaf)) { throw 'Missing package manifest' }
    $m = Get-Content -LiteralPath $ManifestFile -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($m.schema -ne 1 -or $m.product -cne 'QUB3-Native' -or
        $m.sourceCommit -cnotmatch '^[a-f0-9]{40}$' -or
        $m.receiptSha256 -cnotmatch '^[a-f0-9]{64}$' -or
        -not $m.files -or -not $m.installerScripts) { throw 'Invalid package manifest' }
    foreach ($property in @($m.files.PSObject.Properties) + @($m.installerScripts.PSObject.Properties)) {
        Assert-Qub3Relative $property.Name
        $hash = if ($property.Name -in @('Uninstall.ps1', 'Common.ps1')) {
            $property.Value
        } else {
            $property.Value.sha256
        }
        if ($hash -cnotmatch '^[a-f0-9]{64}$') { throw 'Invalid manifest hash' }
    }
    if (@($m.installerScripts.PSObject.Properties.Name | Where-Object { $_ -notin @('Uninstall.ps1','Common.ps1') }).Count -ne 0 -or
        @($m.installerScripts.PSObject.Properties).Count -ne 2) { throw 'Unexpected installer script inventory' }
    return $m
}
function Assert-Qub3Tree([string]$Root, $Manifest, [bool]$Installed) {
    Assert-Qub3RealDirectory $Root
    $expected = @{}
    foreach ($p in $Manifest.files.PSObject.Properties) {
        Assert-Qub3Relative $p.Name
        if ($expected.ContainsKey($p.Name)) { throw 'Case-colliding manifest entries' }
        $expected[$p.Name] = $p.Value.sha256
    }
    if ($Installed) {
        foreach ($p in $Manifest.installerScripts.PSObject.Properties) {
            if ($expected.ContainsKey($p.Name)) { throw 'Installer script name collision' }
            $expected[$p.Name] = $p.Value
        }
        if ($expected.ContainsKey('PACKAGE-MANIFEST.json')) { throw 'Manifest name collision' }
        $expected['PACKAGE-MANIFEST.json'] = 'manifest'
    }
    $seen = @{}
    function Walk-Qub3Tree([string]$Dir, [string]$Prefix) {
        foreach ($item in Get-ChildItem -LiteralPath $Dir -Force) {
            $name = if ($Prefix) { "$Prefix/$($item.Name)" } else { $item.Name }
            Assert-Qub3Relative $name
            if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Junction/link refused: $name"
            }
            if ($item.PSIsContainer) { Walk-Qub3Tree $item.FullName $name; continue }
            if ($seen.ContainsKey($name) -or -not $expected.ContainsKey($name)) {
                throw "Unexpected or duplicate package file: $name"
            }
            $seen[$name] = $true
            if ($name -ne 'PACKAGE-MANIFEST.json') {
                $hash = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                if ($hash -cne $expected[$name]) { throw "Modified package file: $name" }
            }
        }
    }
    Walk-Qub3Tree $Root ''
    if ($seen.Count -ne $expected.Count) { throw 'Missing package file(s)' }
}
function Remove-Qub3VerifiedTree([string]$Root, $Manifest) {
    Assert-Qub3Tree $Root $Manifest $true
    function Remove-Qub3Children([string]$Dir) {
        foreach ($item in Get-ChildItem -LiteralPath $Dir -Force) {
            if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'New junction/link refused during removal' }
            if ($item.PSIsContainer) { Remove-Qub3Children $item.FullName }
            Remove-Item -LiteralPath $item.FullName -Force
        }
    }
    Remove-Qub3Children $Root
    Remove-Item -LiteralPath $Root -Force
}
