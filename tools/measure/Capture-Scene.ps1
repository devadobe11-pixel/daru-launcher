[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateScript({ Test-Path -LiteralPath $_ -PathType Leaf })]
    [string] $PresentMon,

    [Parameter(Mandatory = $true)]
    [ValidateRange(1, 2147483647)]
    [int] $ProcessId,

    [Parameter(Mandatory = $true)]
    [ValidateRange(1, 86400)]
    [int] $Seconds,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$')]
    [string] $Tag,

    [string] $OutputDirectory = (Join-Path $PSScriptRoot 'out')
)

$ErrorActionPreference = 'Stop'

$target = Get-Process -Id $ProcessId -ErrorAction Stop
$presentMonPath = (Resolve-Path -LiteralPath $PresentMon).Path
$outputPath = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $outputPath | Out-Null

$csvPath = Join-Path $outputPath "$Tag.presentmon.csv"
$consolePath = Join-Path $outputPath "$Tag.presentmon-console.log"
if ((Test-Path -LiteralPath $csvPath) -or (Test-Path -LiteralPath $consolePath)) {
    throw "Capture output already exists for tag '$Tag'; choose a new tag."
}

$captureArgs = @(
    '--process_id', [string]$ProcessId,
    '--timed', [string]$Seconds,
    '--terminate_after_timed',
    '--v2_metrics',
    '--output_file', $csvPath,
    '--no_console_stats'
)

Write-Host "Capturing PID $ProcessId ($($target.ProcessName)) for $Seconds seconds."
Write-Host "CSV: $csvPath"
Write-Host 'Keep the same scene and settings throughout the capture.'

& $presentMonPath @captureArgs 2>&1 | Tee-Object -FilePath $consolePath
$exitCode = $LASTEXITCODE
if ($null -eq $exitCode) { $exitCode = 0 }
if ($exitCode -ne 0) {
    throw "PresentMon exited with code $exitCode. Raw console output: $consolePath"
}
if (-not (Test-Path -LiteralPath $csvPath -PathType Leaf)) {
    throw "PresentMon exited successfully but did not create the CSV: $csvPath"
}
if ((Get-Item -LiteralPath $csvPath).Length -eq 0) {
    throw "PresentMon created an empty CSV: $csvPath"
}

Write-Host 'Raw capture complete. No performance verdict or summary was generated.'
