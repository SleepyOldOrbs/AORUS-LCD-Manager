#Requires -Version 5.1
$ErrorActionPreference = 'Stop'

# The default invocation validates frames without loading or calling NVIDIA's driver.
& (Join-Path $PSScriptRoot '../diagnostics/Invoke-GifTrial.ps1')

function Require-Rejection([byte[]]$Frame, [bool]$Read) {
    try { [AorusLcd.Diagnostics.ModeQuery]::CheckGifTrialFrame($Frame, $Read) }
    catch {
        if ($_.Exception.InnerException -is [ArgumentException]) { return }
        throw
    }
    throw 'Transport accepted an unapproved request.'
}

$fixture = & (Join-Path $PSScriptRoot '../diagnostics/Prepare-GifTrial.ps1')
foreach ($stage in 'Begin', 'Header', 'Page', 'Finish') {
    $frame = $fixture.$stage
    Require-Rejection $frame $true
    $frame[25] = $frame[25] -bxor 1
    Require-Rejection $frame $false
}

$command = [byte[]]::new(256)
([byte[]](0xD8, 0xCB, 0x55, 0xAC, 0x38)).CopyTo($command, 0)
Require-Rejection $command $false
$command[1] = 0
Require-Rejection $command $true
$command[1] = 0xCB
$command[5] = 1
Require-Rejection $command $true
$command[0] = 0xE5
Require-Rejection $command $false
$command[5] = 2
[AorusLcd.Diagnostics.ModeQuery]::CheckGifTrialFrame($command, $false)
Require-Rejection $command $true
$command[0] = 0xAA
Require-Rejection $command $false
Require-Rejection ([byte[]]::new(255)) $false

Write-Host 'Verified that changed frames, reversed directions and commands outside the trial are rejected offline.'
