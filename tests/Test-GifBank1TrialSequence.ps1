$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot '../diagnostics/GifBank1TrialSequence.psm1') -Force

$stages = @('Firmware', 'StartingMode', 'StartingBank', 'SelectGif', 'VerifyGifMode',
    'Begin', 'Header', 'Page', 'Finish', 'VerifyBank', 'VerifyPlaybackMode',
    'Save', 'VerifySavedMode', 'Observe', 'Restore', 'VerifyRestore')
$reads = 'Firmware','StartingMode','StartingBank','VerifyGifMode','VerifyBank','VerifyPlaybackMode','VerifySavedMode','VerifyRestore'

function Run-FakeTrial([string]$failStage, [string]$badReplyStage, [bool]$observed = $true, [byte]$baseline = 2,
        [byte]$startingBank = 2) {
    $calls = [Collections.Generic.List[string]]::new()
    $delays = [Collections.Generic.List[string]]::new()
    $respond = {
        param($Stage, $Frame, $Read)
        $calls.Add($Stage)
        if ($Frame.Length -ne 256) { throw 'Invalid frame length' }
        $reply = switch ($Stage) {
            Firmware { 0xD6,0x12,1,2 }
            StartingMode { 0xDE,$baseline,1,2 }
            StartingBank { 0xD8,$startingBank,2,1 }
            VerifyGifMode { 0xDE,0x06,1,2 }
            VerifyBank { 0xD8,0x01,2,1 }
            VerifyPlaybackMode { 0xDE,0x06,1,1 }
            VerifySavedMode { 0xDE,0x06,1,1 }
            VerifyRestore { 0xDE,$baseline,1,1 }
        }
        if ([bool]$reply -ne $Read) { throw "$Stage has the wrong read behavior" }
        if ($Stage -eq $badReplyStage) { $reply = @(0,0,0,0) }
        if ($Stage -eq 'Restore' -and ($Frame[0] -ne 0xE5 -or $Frame[5] -ne $baseline)) { throw 'Wrong baseline restore' }
        if ($Stage -eq 'SelectGif' -and ($Frame[0] -ne 0xE5 -or $Frame[5] -ne 6)) { throw 'Wrong GIF selection' }
        if ($Stage -eq 'Save' -and $Frame[0] -ne 0xAA) { throw 'Wrong save command' }
        if ($Stage -eq 'Header' -and $Frame[15] -ne 3) { throw 'Header does not request three frames' }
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
    $wait = { param($ms) $calls.Add("Wait$ms"); $delays.Add($ms) }
    try {
        $result = Invoke-GifBank1TrialSequence -Exchange $respond -Observe $observe -Wait $wait
        $failed = $false
    }
    catch {
        $failed = $true
        if (!$failStage -and !$badReplyStage -and $startingBank -eq 2) { throw }
    }
    $exchanges = @($calls | Where-Object { $_ -notlike 'Wait*' })
    return [pscustomobject]@{ Calls=$exchanges; All=$calls.ToArray(); Delays=$delays.ToArray(); Failed=$failed; Result=$result }
}

$success = Run-FakeTrial '' ''
if (($success.Calls -join ',') -ne ($stages -join ',') -or
    ($success.Delays -join ',') -ne '2000,500,1400,500,2000' -or $success.Failed -or
    !$success.Result.ObservedBeforeReboot -or !$success.Result.Saved -or !$success.Result.Restored -or
    $success.Result.GifBankSelector -ne 1) {
    throw 'Successful trial did not follow the planned sequence'
}
# Nothing reaches the panel between the save and the end of the post-save wait.
$saveAt = [Array]::IndexOf($success.All, 'Save')
if ($success.All[$saveAt + 1] -ne 'Wait2000') { throw 'The save is not followed by its settling wait' }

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

# A cold boot since trial 1 restores selector 01; the trial must stop before writing.
$rebooted = Run-FakeTrial '' '' $true 2 1
if (!$rebooted.Failed -or ($rebooted.Calls -join ',') -ne 'Firmware,StartingMode,StartingBank') {
    throw 'Selector 01 must stop the trial before any write'
}
$no = Run-FakeTrial '' '' $false
if ($no.Result.ObservedBeforeReboot -or !$no.Result.Restored) { throw 'A negative observation should still restore the screen' }
$originalLoop = Run-FakeTrial '' '' $true 0x0B
if (!$originalLoop.Result.Restored -or $originalLoop.Result.StartingMode -ne 0x0B) { throw 'Original loop was not restored' }
$interrupted = Run-FakeTrial 'Observe' ''
if (!$interrupted.Failed -or ($interrupted.Calls -join ',') -ne ($stages -join ',')) {
    throw 'Lost operator observation should still restore the screen'
}

# Post-boot check sends three queries and nothing else.
$bootCalls = [Collections.Generic.List[string]]::new()
$boot = Invoke-GifBank1PostBootCheck -Exchange {
    param($Stage, $Frame, $Read)
    $bootCalls.Add("$Stage/$('{0:X2}' -f $Frame[0])/$Read")
    $reply = switch ($Stage) { Firmware { 0xD6,0x12,1,2 } BootMode { 0xDE,6,1,1 } BootBank { 0xD8,1,2,1 } }
    [pscustomobject]@{ WriteStatus = 0; ReadStatus = 0; Reply = [byte[]]$reply }
}
if (($bootCalls -join ',') -ne 'Firmware/D6/True,BootMode/DE/True,BootBank/D8/True' -or !$boot.MatchesSavedTrial) {
    throw 'Post-boot check must send only the three queries'
}
$other = Invoke-GifBank1PostBootCheck -Exchange {
    param($Stage, $Frame, $Read)
    $reply = switch ($Stage) { Firmware { 0xD6,0x12,1,2 } BootMode { 0xDE,2,1,1 } BootBank { 0xD8,2,2,1 } }
    [pscustomobject]@{ WriteStatus = 0; ReadStatus = 0; Reply = [byte[]]$reply }
}
if ($other.MatchesSavedTrial) { throw 'Post-boot check accepted a configuration other than the saved trial' }

'Verified bank-1 trial order, save settling, selector guard, restore and post-boot queries without contacting a GPU.'
