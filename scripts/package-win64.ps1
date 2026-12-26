<#
.SYNOPSIS
    Builds DaruLauncher.exe and packages DaruLauncher-v<Version>-Win64.zip
    including bin\larp.exe and bin\legacy\larp-legacy.exe (+ meshemu & presets).
#>
[CmdletBinding()]
param(
    [string]$Version = "1.2.2",
    [string]$OutZip = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$buildScript = Join-Path $repoRoot "launcher\build-gui.ps1"
& $buildScript

if ([string]::IsNullOrWhiteSpace($OutZip)) {
    $OutZip = Join-Path $repoRoot ("DaruLauncher-v{0}-Win64.zip" -f $Version)
}

$req = @(
    "DaruLauncher.exe",
    "bin\larp.exe",
    "bin\SDL3.dll",
    "bin\D3D12\D3D12Core.dll",
    "bin\legacy\larp-legacy.exe",
    "bin\legacy\meshemu\d3d12.dll"
)
foreach ($r in $req) {
    $full = Join-Path $repoRoot $r
    if (-not (Test-Path -LiteralPath $full)) {
        throw "Required release payload missing: $full"
    }
}

$stageRoot = Join-Path $repoRoot ("dist\DaruLauncher-v{0}-Win64" -f $Version)
if (Test-Path -LiteralPath $stageRoot) { Remove-Item -LiteralPath $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $stageRoot "bin") | Out-Null

Copy-Item -LiteralPath (Join-Path $repoRoot "DaruLauncher.exe") -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $repoRoot "README.md") -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $repoRoot "LICENSE") -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $repoRoot "CREDITS.md") -Destination $stageRoot
if (Test-Path -LiteralPath (Join-Path $repoRoot "NOTICE")) {
    Copy-Item -LiteralPath (Join-Path $repoRoot "NOTICE") -Destination $stageRoot
}
if (Test-Path -LiteralPath (Join-Path $repoRoot "presets")) {
    Copy-Item -LiteralPath (Join-Path $repoRoot "presets") -Destination (Join-Path $stageRoot "presets") -Recurse -Force
}

$binFiles = @("larp.exe", "SDL3.dll", "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll")
foreach ($bf in $binFiles) {
    $src = Join-Path $repoRoot ("bin\" + $bf)
    if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination (Join-Path $stageRoot "bin") }
}
foreach ($sub in @("D3D12", "shader-replace", "legacy")) {
    $src = Join-Path $repoRoot ("bin\" + $sub)
    if (Test-Path -LiteralPath $src) {
        Copy-Item -LiteralPath $src -Destination (Join-Path $stageRoot ("bin\" + $sub)) -Recurse -Force
    }
}

if (Test-Path -LiteralPath $OutZip) { Remove-Item -LiteralPath $OutZip -Force }
Compress-Archive -Path (Join-Path $stageRoot "*") -DestinationPath $OutZip -CompressionLevel Optimal
Remove-Item -LiteralPath $stageRoot -Recurse -Force

$fi = Get-Item -LiteralPath $OutZip
Write-Host ("Packaged {0} ({1:N1} MB)" -f $fi.FullName, ($fi.Length / 1MB)) -ForegroundColor Green
