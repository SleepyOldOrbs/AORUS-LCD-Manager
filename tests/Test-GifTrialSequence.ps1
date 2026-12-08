$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot '../diagnostics/GifTrialSequence.psm1') -Force

$stages = @('Firmware', 'StartingMode', 'StartingBank', 'SelectGif', 'VerifyGifMode',
    'Begin', 'Header', 'Page', 'Finish', 'VerifyBank', 'VerifyPlaybackMode', 'Observe', 'Restore', 'VerifyRestore')

function Run-FakeTrial([string]$failStage, [string]$badReplyStage, [bool]$observed = $true, [byte]$baseline = 2) {
    $calls = [Collections.Generic.List[string]]::new()
    $delays = [Collections.Generic.List[int]]::new()
    $respond = {
        param($Stage, $Frame, $Read)
        $calls.Add($Stage)
        if ($Frame.Length -ne 256) { throw 'Invalid frame length' }
        $reply = switch ($Stage) {
            Firmware { 0xD6,0x12,1,2 }
            StartingMode { 0xDE,$baseline,1,0 }
            StartingBank { 0xD8,0x01,1,2 }
            VerifyGifMode { 0xDE,0x06,1,0 }
            VerifyBank { 0xD8,0x02,1,2 }
            VerifyPlaybackMode { 0xDE,0x06,1,0 }
            VerifyRestore { 0xDE,$baseline,1,0 }
        }
        if ([bool]$reply -ne $Read) { throw "$Stage has the wrong read behavior" }
        if ($Stage -eq $badReplyStage) { $reply = @(0,0,0,0) }
        if ($Stage -eq 'Restore' -and ($Frame[0] -ne 0xE5 -or $Frame[5] -ne $baseline)) { throw 'Wrong baseline restore' }
        if ($Stage -eq 'SelectGif' -and ($Frame[0] -ne 0xE5 -or $Frame[5] -ne 6)) { throw 'Wrong GIF selection' }
        [pscustomobject]@{
            WriteStatus = if ($Stage -eq $failStage) { -1 } else { 0 }
            ReadStatus = if ($Read) { 0 } else { $null }
            Reply = [byte[]]$reply
        }
    }
    $observe = {
        $calls.Add('Observe')
        if ($failStage -eq 'Observe') { throw 'Observation interrupted' }
        $observed
    }
    try {
        $result = Invoke-GifTrialSequence -Exchange $respond -Observe $observe -Wait { param($ms) $delays.Add($ms) }
        $failed = $false
    }
    catch {
        $failed = $true
        if (!$failStage -and !$badReplyStage) { throw }
    }
    return [pscustomobject]@{ Calls=$calls.ToArray(); Delays=$delays.ToArray(); Failed=$failed; Result=$result }
}

$success = Run-FakeTrial '' ''
if (($success.Calls -join ',') -ne ($stages -join ',') -or
    ($success.Delays -join ',') -ne '2000,500,1400,500' -or $success.Failed -or
    !$success.Result.ObservedPlayback -or !$success.Result.Restored) {
    throw 'Successful trial did not follow the verified sequence'
}
foreach ($stage in $stages | Where-Object { $_ -ne 'Observe' }) {
    $case = Run-FakeTrial $stage ''
    $expected = $stages[0..([Array]::IndexOf($stages, $stage))]
    if (!$case.Failed -or ($case.Calls -join ',') -ne ($expected -join ',')) {
        throw "Unexpected continuation or retry after $stage failed"
    }
}

foreach ($stage in 'Firmware','StartingMode','StartingBank','VerifyGifMode','VerifyBank','VerifyPlaybackMode','VerifyRestore') {
    $case = Run-FakeTrial '' $stage
    $expected = $stages[0..([Array]::IndexOf($stages, $stage))]
    if (!$case.Failed -or ($case.Calls -join ',') -ne ($expected -join ',')) {
        throw "Unexpected continuation after an invalid $stage reply"
    }
}
$no = Run-FakeTrial '' '' $false
if ($no.Result.ObservedPlayback -or !$no.Result.Restored) { throw 'Visual absence should still restore the verified baseline' }
$originalLoop = Run-FakeTrial '' '' $true 0x0B
if (!$originalLoop.Result.Restored -or $originalLoop.Result.StartingMode -ne 0x0B) { throw 'Original loop was not restored' }
$interrupted = Run-FakeTrial 'Observe' ''
if (!$interrupted.Failed -or ($interrupted.Calls -join ',') -ne ($stages -join ',')) {
    throw 'Lost operator observation should still restore the verified baseline'
}
'Verified trial order, pacing, baseline restore and transfer/response failures without contacting a GPU.'
