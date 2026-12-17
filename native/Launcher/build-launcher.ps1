param(
  [string]$OutExe = (Join-Path $PSScriptRoot "QUB3-Launcher.exe")
)
$ErrorActionPreference = "Stop"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "Missing .NET 4.8 C# compiler at $csc" }
$src = Join-Path $PSScriptRoot "Program.cs"
$ico = Join-Path $PSScriptRoot "QUB3.ico"
$png = Join-Path $PSScriptRoot "QUB3-Icon.png"
$rewards = Join-Path $PSScriptRoot "tester-rewards.png"
$v33 = Join-Path $PSScriptRoot "v33-megastructure.jpg"
$fishing = Join-Path $PSScriptRoot "cloud-fishing.png"
$unity = Join-Path $PSScriptRoot "unity-port.png"
& $csc /nologo /target:winexe /optimize+ /platform:x64 `
  "/out:$OutExe" `
  "/win32icon:$ico" `
  "/resource:$png,QUB3-Icon.png" `
  "/resource:$rewards,tester-rewards.png" `
  "/resource:$v33,v33-megastructure.jpg" `
  "/resource:$fishing,cloud-fishing.png" `
  "/resource:$unity,unity-port.png" `
  /reference:System.dll `
  /reference:System.Core.dll `
  /reference:System.Drawing.dll `
  /reference:System.Windows.Forms.dll `
  /reference:System.Net.Http.dll `
  /reference:System.Security.dll `
  /reference:System.IO.Compression.dll `
  /reference:System.IO.Compression.FileSystem.dll `
  /reference:Microsoft.CSharp.dll `
  "$src"
if ($LASTEXITCODE -ne 0) { throw "Launcher compile failed (exit $LASTEXITCODE)" }
Write-Host "LAUNCHER_BUILT=$OutExe SIZE=$((Get-Item $OutExe).Length)B"
