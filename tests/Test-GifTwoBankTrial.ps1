#Requires -Version 5.1
$ErrorActionPreference = 'Stop'

# Compiles the transport and dry-runs the trial without loading or calling NVIDIA's driver.
& (Join-Path $PSScriptRoot '../diagnostics/Invoke-GifTwoBankTrial.ps1')

$upload = { param($bank) "Begin$bank", "Header$bank", "Page$bank", "Finish$bank", "VerifyBank$bank", "VerifyPlaybackMode$bank" }
$stages = @('Firmware', 'StartingMode', 'StartingBank', 'SelectGif', 'VerifyGifMode') + (& $upload Bank2) +
    (& $upload Bank1) + @('Observe', 'Restore', 'VerifyRestore')
$reads = @($stages | Where-Object { $_ -in 'Firmware', 'StartingMode', 'StartingBank', 'VerifyGifMode', 'VerifyRestore' -or
    $_ -like 'Verify*Bank?' })

function Run-FakeTrial([string]$failStage, [string]$badReplyStage, [byte]$baseline = 0x0B, [byte]$startingBank = 1) {
    $calls = [Collections.Generic.List[string]]::new()
    $waits = [Collections.Generic.List[int]]::new()
    $respond = {
        param($Stage, $Frame, $Read)
        $calls.Add($Stage)
        [AorusLcd.Diagnostics.ModeQuery]::CheckGifTwoBankTrialFrame($Frame, $Read)
        $reply = switch -Wildcard ($Stage) {
            Firmware { 0xD6,0x12,1,2 }
            StartingMode { 0xDE,$baseline,1,1 }
            VerifyRestore { 0xDE,$baseline,1,1 }
            StartingBank { 0xD8,$startingBank,1,1 }
            VerifyBankBank2 { 0xD8,2,2,1 }
            VerifyBankBank1 { 0xD8,1,2,2 }
            Verify*Mode* { 0xDE,6,1,1 }
        }
        if ([bool]$reply -ne $Read) { throw "$Stage has the wrong read behavior" }
        if ($Stage -eq $badReplyStage) { $reply = @(0,0,0,0) }
        if ($Stage -eq 'SelectGif' -and $Frame[5] -ne 6) { throw 'Wrong GIF selection' }
        if ($Stage -eq 'Restore' -and $Frame[5] -ne $baseline) { throw 'Wrong restore' }
        if ($Stage -like 'Header*' -and $Frame[15] -ne 3) { throw 'Header does not request three frames' }
        [pscustomobject]@{
            WriteStatus = if ($Stage -eq $failStage) { -1 } else { 0 }
            ReadStatus = if ($Read) { 0 } else { $null }
            Reply = [byte[]]$reply
        }
    }
    $observe = {
        $calls.Add('Observe')
        if ($failStage -eq 'Observe') { throw 'Observation interrupted' }
        'Still picture'
    }
    try {
        $result = Invoke-GifTwoBankTrialSequence -Exchange $respond -Observe $observe -Wait { param($ms) $waits.Add($ms) }
        $failed = $false
    }
    catch { $failed = $true }
    [pscustomobject]@{ Calls = $calls.ToArray(); Waits = $waits.ToArray(); Failed = $failed; Result = $result }
}

$ok = Run-FakeTrial '' ''
if ($ok.Failed -or ($ok.Calls -join ',') -ne ($stages -join ',') -or
    ($ok.Waits -join ',') -ne '2000,500,1400,500,2000,500,1400,500' -or $ok.Result.ObservedBeforeRestart -ne 'Still picture') {
    throw 'Successful trial did not follow the planned sequence'
}
$screen2 = Run-FakeTrial '' '' 0x02
if ($screen2.Failed -or $screen2.Result.StartingMode -ne 2) { throw 'Screen 2 baseline was not restored' }

foreach ($stage in $stages | Where-Object { $_ -ne 'Observe' }) {
    $case = Run-FakeTrial $stage ''
    $expected = $stages[0..([Array]::IndexOf($stages, $stage))]
    if (!$case.Failed -or ($case.Calls -join ',') -ne ($expected -join ',')) {
        throw "Unexpected continuation or retry after $stage failed"
    }
}
foreach ($stage in $reads) {
    $case = Run-FakeTrial '' $stage
    $expected = $stages[0..([Array]::IndexOf($stages, $stage))]
    if (!$case.Failed -or ($case.Calls -join ',') -ne ($expected -join ',')) {
        throw "Unexpected continuation after an invalid $stage reply"
    }
}
$interrupted = Run-FakeTrial 'Observe' ''
if (!$interrupted.Failed -or ($interrupted.Calls -join ',') -ne ($stages -join ',')) {
    throw 'Lost observation should still restore the screen'
}
$wrongBank = Run-FakeTrial '' '' 0x0B 2
if (!$wrongBank.Failed -or ($wrongBank.Calls -join ',') -ne 'Firmware,StartingMode,StartingBank') {
    throw 'Selector 02 must stop the trial before any write'
}

function Require-Rejection([byte[]]$Frame, [bool]$Read) {
    try { [AorusLcd.Diagnostics.ModeQuery]::CheckGifTwoBankTrialFrame($Frame, $Read) }
    catch { if ($_.Exception.InnerException -is [ArgumentException]) { return }; throw }
    throw 'Transport accepted a request outside the trial.'
}
$fixture = & (Join-Path $PSScriptRoot '../diagnostics/Prepare-GifBank1Trial.ps1')
foreach ($frame in $fixture.Begin, $fixture.Header, $fixture.Page, $fixture.Finish) {
    [AorusLcd.Diagnostics.ModeQuery]::CheckGifTwoBankTrialFrame($frame, $false)
    Require-Rejection $frame $true
    $changed = [byte[]]$frame.Clone()
    $changed[25] = $changed[25] -bxor 1
    Require-Rejection $changed $false
}
Require-Rejection $fixture.Save $false
$trial1 = & (Join-Path $PSScriptRoot '../diagnostics/Prepare-GifTrial.ps1')
Require-Rejection $trial1.Header $false
Require-Rejection $trial1.Page $false
foreach ($opcode in 0xE3, 0xE1, 0xE7, 0xF3, 0xFA) {
    $other = [byte[]]::new(256)
    ([byte[]]($opcode, 0xCB, 0x55, 0xAC, 0x38)).CopyTo($other, 0)
    Require-Rejection $other $false
}

'Verified two-bank trial order, waits, selector guard, failures, restore and transport limits offline.'
