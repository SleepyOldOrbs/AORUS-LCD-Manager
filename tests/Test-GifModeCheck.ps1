#Requires -Version 5.1
$ErrorActionPreference = 'Stop'

# Compiles the transport and dry-runs the check without loading or calling NVIDIA's driver.
& (Join-Path $PSScriptRoot '../diagnostics/Invoke-GifModeCheck.ps1')

$script:allow = [byte[]](1)
$stages = @('Firmware', 'StartingMode', 'StartingBank', 'SelectGif', 'VerifyGifMode',
    'Observe', 'Restore', 'VerifyRestore', 'VerifyBank')
$reads = 'Firmware', 'StartingMode', 'StartingBank', 'VerifyGifMode', 'VerifyRestore', 'VerifyBank'

function Run-FakeCheck([string]$failStage, [string]$badReplyStage, [byte]$baseline = 0x0B, [byte]$bank = 1,
        [byte]$bankAfter = 1) {
    $calls = [Collections.Generic.List[string]]::new()
    $respond = {
        param($Stage, $Frame, $Read)
        $calls.Add($Stage)
        [AorusLcd.Diagnostics.ModeQuery]::CheckGifModeCheckFrame($Frame, $Read)
        $reply = switch ($Stage) {
            Firmware { 0xD6,0x12,1,2 }
            StartingMode { 0xDE,$baseline,1,2 }
            StartingBank { 0xD8,$bank,1,1 }
            VerifyGifMode { 0xDE,6,1,2 }
            VerifyRestore { 0xDE,$baseline,1,2 }
            VerifyBank { 0xD8,$bankAfter,1,1 }
        }
        if ([bool]$reply -ne $Read) { throw "$Stage has the wrong read behavior" }
        if ($Stage -eq $badReplyStage) { $reply = @(0,0,0,0) }
        if ($Stage -eq 'SelectGif' -and $Frame[5] -ne 6) { throw 'Wrong GIF selection' }
        if ($Stage -eq 'Restore' -and $Frame[5] -ne $baseline) { throw 'Wrong restore' }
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
        $result = Invoke-GifModeCheckSequence -Exchange $respond -Observe $observe -Wait {} -AllowedSelectors $script:allow
        $failed = $false
    }
    catch { $failed = $true }
    [pscustomobject]@{ Calls = $calls.ToArray(); Failed = $failed; Result = $result }
}

$ok = Run-FakeCheck '' ''
if ($ok.Failed -or ($ok.Calls -join ',') -ne ($stages -join ',') -or $ok.Result.Observation -ne 'Still picture') {
    throw 'Successful check did not follow the planned sequence'
}
$screen2 = Run-FakeCheck '' '' 0x02
if ($screen2.Failed -or $screen2.Result.StartingMode -ne 2) { throw 'Screen 2 baseline was not restored' }

# Before GIF mode is selected, any failure stops with nothing sent afterwards.
foreach ($stage in 'Firmware', 'StartingMode', 'StartingBank', 'SelectGif') {
    $write = Run-FakeCheck $stage ''
    $expected = $stages[0..([Array]::IndexOf($stages, $stage))]
    if (!$write.Failed -or ($write.Calls -join ',') -ne ($expected -join ',')) { throw "Continued after $stage failed" }
}
foreach ($stage in 'Firmware', 'StartingMode', 'StartingBank') {
    $bad = Run-FakeCheck '' $stage
    $expected = $stages[0..([Array]::IndexOf($stages, $stage))]
    if (!$bad.Failed -or ($bad.Calls -join ',') -ne ($expected -join ',')) { throw "Continued after a bad $stage reply" }
}
# Once GIF mode is selected, a failure or interruption still attempts the single restore.
foreach ($stage in 'VerifyGifMode', 'Observe') {
    $case = if ($stage -eq 'Observe') { Run-FakeCheck 'Observe' '' } else { Run-FakeCheck '' $stage }
    $expected = if ($stage -eq 'Observe') { $stages } else { @($stages | Where-Object { $_ -ne 'Observe' }) }
    if (!$case.Failed -or ($case.Calls -join ',') -ne ($expected -join ',')) { throw "Restore not attempted after $stage" }
}
foreach ($stage in 'Restore', 'VerifyRestore') {
    $case = if ($stage -eq 'Restore') { Run-FakeCheck 'Restore' '' } else { Run-FakeCheck '' 'VerifyRestore' }
    $expected = $stages[0..([Array]::IndexOf($stages, $stage))]
    if (!$case.Failed -or ($case.Calls -join ',') -ne ($expected -join ',')) { throw "Continued after $stage failed" }
}
$moved = Run-FakeCheck '' '' 0x0B 1 2
if (!$moved.Failed) { throw 'A changed selector must be reported as a failure' }
$wrongBank = Run-FakeCheck '' '' 0x0B 2
if (!$wrongBank.Failed -or ($wrongBank.Calls -join ',') -ne 'Firmware,StartingMode,StartingBank') {
    throw 'Selector 02 must stop before any screen selection'
}
# After the two-bank trial, either selector may be allowed explicitly.
$script:allow = [byte[]](1, 2)
$either = Run-FakeCheck '' '' 0x0B 2 2
if ($either.Failed -or $either.Result.GifBankSelector -ne 2) { throw 'Selector 02 was refused when both banks were allowed' }
$script:allow = [byte[]](1)

function Require-Rejection([byte[]]$Frame, [bool]$Read) {
    try { [AorusLcd.Diagnostics.ModeQuery]::CheckGifModeCheckFrame($Frame, $Read) }
    catch { if ($_.Exception.InnerException -is [ArgumentException]) { return }; throw }
    throw 'Transport accepted a request outside the check.'
}
foreach ($opcode in 0xAA, 0xF1, 0xF2, 0xE3, 0xE1, 0xE7, 0xF3, 0xFA) {
    $frame = [byte[]]::new(256)
    ([byte[]]($opcode, 0xCB, 0x55, 0xAC, 0x38, 1)).CopyTo($frame, 0)
    Require-Rejection $frame $false
    Require-Rejection $frame $true
}
$e5 = [byte[]]::new(256)
([byte[]](0xE5, 0xCB, 0x55, 0xAC, 0x38, 0x05)).CopyTo($e5, 0)
Require-Rejection $e5 $false
$e5[5] = 6; $e5[6] = 1
Require-Rejection $e5 $false
$e5[6] = 0
Require-Rejection $e5 $true
$query = [byte[]]::new(256)
([byte[]](0xD8, 0xCB, 0x55, 0xAC, 0x38)).CopyTo($query, 0)
Require-Rejection $query $false
Require-Rejection ([byte[]]::new(255)) $true

'Verified GIF mode check order, restore on failure or interruption, selector guards and transport limits offline.'
