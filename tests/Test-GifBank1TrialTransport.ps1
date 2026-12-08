#Requires -Version 5.1
$ErrorActionPreference = 'Stop'

# The default invocation validates frames without loading or calling NVIDIA's driver.
& (Join-Path $PSScriptRoot '../diagnostics/Invoke-GifBank1Trial.ps1')

function Require-Rejection([byte[]]$Frame, [bool]$Read) {
    try { [AorusLcd.Diagnostics.ModeQuery]::CheckGifBank1TrialFrame($Frame, $Read) }
    catch {
        if ($_.Exception.InnerException -is [ArgumentException]) { return }
        throw
    }
    throw 'Transport accepted an unapproved request.'
}

$fixture = & (Join-Path $PSScriptRoot '../diagnostics/Prepare-GifBank1Trial.ps1')
foreach ($stage in 'Begin', 'Header', 'Page', 'Finish') {
    $frame = $fixture.$stage
    [AorusLcd.Diagnostics.ModeQuery]::CheckGifBank1TrialFrame($frame, $false)
    Require-Rejection $frame $true
    $frame[25] = $frame[25] -bxor 1
    Require-Rejection $frame $false
}

# Trial-1 header and page are not part of this trial.
$trial1 = & (Join-Path $PSScriptRoot '../diagnostics/Prepare-GifTrial.ps1')
Require-Rejection $trial1.Header $false
Require-Rejection $trial1.Page $false

# AA is accepted only as a zero-padded write.
$save = $fixture.Save
[AorusLcd.Diagnostics.ModeQuery]::CheckGifBank1TrialFrame($save, $false)
Require-Rejection $save $true
$save[5] = 1
Require-Rejection $save $false

$command = [byte[]]::new(256)
([byte[]](0xD8, 0xCB, 0x55, 0xAC, 0x38)).CopyTo($command, 0)
[AorusLcd.Diagnostics.ModeQuery]::CheckGifBank1TrialFrame($command, $true)
Require-Rejection $command $false
$command[1] = 0
Require-Rejection $command $true
$command[1] = 0xCB
$command[5] = 1
Require-Rejection $command $true
$command[0] = 0xE5
Require-Rejection $command $false
$command[5] = 2
[AorusLcd.Diagnostics.ModeQuery]::CheckGifBank1TrialFrame($command, $false)
Require-Rejection $command $true
foreach ($opcode in 0xE3, 0xE1, 0xE7, 0xF3, 0xFA) {
    $other = [byte[]]::new(256)
    ([byte[]]($opcode, 0xCB, 0x55, 0xAC, 0x38)).CopyTo($other, 0)
    Require-Rejection $other $false
}
Require-Rejection ([byte[]]::new(255)) $false

Write-Host 'Verified that changed frames, trial-1 frames, reversed directions and other commands are rejected offline.'
