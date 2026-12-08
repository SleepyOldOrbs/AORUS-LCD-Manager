#Requires -Version 5.1
$ErrorActionPreference = 'Stop'

# Compiles the transport and dry-runs the test without loading or calling NVIDIA's driver.
& (Join-Path $PSScriptRoot '../diagnostics/Invoke-TelemetryTrial.ps1')

# The frame decoded by tests/Verify-F12Telemetry.py in firmware emulation as 43, 1824, 37, 900, 1200, 40, 60, 131.
$emulated = 'E3-CB-55-AC-38-2B-07-20-25-03-84-04-B0-28-00-3C-00-83'
$frame = New-SensorFrame -Temperature 43 -Clock 1824 -Load 37 -Fan 900 -MemoryClock 1200 -MemoryLoad 40 -Fps 60 -Power 131
if ([BitConverter]::ToString($frame, 0, 18) -ne $emulated -or $frame.Length -ne 256 -or
    @($frame[18..255] | Where-Object { $_ -ne 0 }).Count) {
    throw 'Sensor frame differs from the emulated E3 layout'
}
foreach ($bad in @{ Temperature = 256 }, @{ Load = 101 }, @{ Power = 1000 }, @{ Clock = -1 }) {
    $values = @{ Temperature = 40; Clock = 300; Load = 1; Power = 20 }
    foreach ($key in $bad.Keys) { $values[$key] = $bad[$key] }
    try { New-SensorFrame @values | Out-Null; throw 'accepted' }
    catch { if ($_.Exception.Message -eq 'accepted') { throw "Out-of-range $($bad.Keys) accepted" } }
}

function Run-FakeTest([string]$failStage, [string]$badReplyStage, [string]$changeAt, [byte]$startMode = 6, [byte]$startBank = 1) {
    $calls = [Collections.Generic.List[string]]::new()
    $state = @{ Changed = $false }
    $respond = {
        param($Stage, $Frame, $Read)
        $calls.Add($Stage)
        [AorusLcd.Diagnostics.ModeQuery]::CheckTelemetryTrialFrame($Frame, $Read)
        if ($Stage -eq $changeAt) { $state.Changed = $true }
        $reply = switch -Wildcard ($Stage) {
            Firmware { 0xD6, 0x12, 1, 2 }
            *Mode { 0xDE, $(if ($state.Changed) { 2 } else { $startMode }), 1, 1 }
            *Bank { 0xD8, $startBank, 1, 2 }
            *Overlay { 0xDF, 0x81, 5, 0 }
        }
        if ([bool]$reply -ne $Read) { throw "$Stage has the wrong read behavior" }
        if ($Stage -eq $badReplyStage) { $reply = @(0, 0, 0, 0) }
        if ($Stage -eq 'Synthetic' -and [BitConverter]::ToString($Frame, 0, 18) -ne
            'E3-CB-55-AC-38-2A-04-D2-38-03-15-09-29-43-00-00-00-7B') { throw 'Wrong synthetic frame' }
        if ($Stage -like 'Live*' -and ($Frame[5] -ne 38 -or $Frame[17] -ne 17 -or $Frame[9] -ne 0 -or $Frame[15] -ne 0)) {
            throw 'Wrong live frame'
        }
        [pscustomobject]@{
            WriteStatus = if ($Stage -eq $failStage) { -1 } else { 0 }
            ReadStatus = if ($Read) { 0 } else { $null }
            Reply = [byte[]]$reply
        }
    }
    $note = { param($Stage, $Prompt) $calls.Add("Note:$Stage"); "noted $Stage" }
    $wait = { param($ms) $calls.Add("Wait$ms") }
    try {
        $result = Invoke-TelemetryTrialSequence -Exchange $respond -Note $note -Wait $wait -LiveSeconds 3 `
            -Sample { @{ Temperature = 38; Clock = 360; Load = 1; Power = 16.6 } }
        $failed = $false
    }
    catch { $failed = $true }
    [pscustomobject]@{ Calls = $calls.ToArray(); Failed = $failed; Result = $result }
}

$state = { param($prefix) "${prefix}Mode", "${prefix}Bank", "${prefix}Overlay" }
$expected = @('Note:BeforeFeed', 'Firmware') + (& $state Starting) + @('Save', 'Wait2000') + (& $state AfterSave) +
    @('Synthetic', 'Wait1000') + (& $state AfterSynthetic) + @('Note:Synthetic') +
    @('Live0', 'Wait1000', 'Live1', 'Wait1000', 'Live2', 'Wait1000') + (& $state AfterLive) + @('Note:Live')

$ok = Run-FakeTest '' '' ''
if ($ok.Failed -or ($ok.Calls -join ',') -ne ($expected -join ',') -or $ok.Result.LiveFrames -ne 3 -or
    $ok.Result.LastLive -ne '38 C  360 MHz  1 %  17 W' -or $ok.Result.Synthetic -ne 'noted Synthetic') {
    throw "Successful test did not follow the plan: $($ok.Calls -join ',')"
}

# Wrong starting state: queries only.
foreach ($case in (Run-FakeTest '' '' '' 0x0B 1), (Run-FakeTest '' '' '' 6 2)) {
    if (!$case.Failed -or $case.Calls -contains 'Save' -or @($case.Calls | Where-Object { $_ -like 'Live*' -or $_ -eq 'Synthetic' }).Count) {
        throw 'A wrong starting state reached a write'
    }
}
# Every write and read failure stops at once.
foreach ($stage in @($expected | Where-Object { $_ -notlike 'Note:*' -and $_ -notlike 'Wait*' })) {
    $isRead = $stage -eq 'Firmware' -or $stage -like '*Mode' -or $stage -like '*Bank' -or $stage -like '*Overlay'
    $case = if ($isRead) { Run-FakeTest '' $stage '' } else { Run-FakeTest $stage '' '' }
    if (!$case.Failed -or $case.Calls[-1] -ne $stage) { throw "Continued after $stage failed" }
}
# A state change after the save, the synthetic frame or the live feed stops before any further E3.
foreach ($at in 'Save', 'Synthetic', 'Live1') {
    $case = Run-FakeTest '' '' $at
    $after = [Array]::IndexOf($case.Calls, $at)
    $laterFeeds = @($case.Calls[($after + 1)..($case.Calls.Count - 1)] | Where-Object { $_ -like 'Live*' -or $_ -eq 'Synthetic' })
    if (!$case.Failed -or ($at -ne 'Live1' -and $laterFeeds.Count)) { throw "State change after $at was not caught" }
}

function Require-Rejection([byte[]]$Frame, [bool]$Read) {
    try { [AorusLcd.Diagnostics.ModeQuery]::CheckTelemetryTrialFrame($Frame, $Read) }
    catch { if ($_.Exception.InnerException -is [ArgumentException]) { return }; throw }
    throw 'Transport accepted a request outside the test.'
}
foreach ($opcode in 0xE5, 0xF1, 0xF2, 0xE1, 0xE7, 0xF3, 0xFA, 0xEA) {
    $other = [byte[]]::new(256)
    ([byte[]]($opcode, 0xCB, 0x55, 0xAC, 0x38, 1)).CopyTo($other, 0)
    Require-Rejection $other $false
}
$sensor = New-SensorFrame -Temperature 40 -Clock 300 -Load 1 -Power 20
Require-Rejection $sensor $true
$sensor[18] = 1
Require-Rejection $sensor $false
$save = [byte[]]::new(256)
([byte[]](0xAA, 0xCB, 0x55, 0xAC, 0x38)).CopyTo($save, 0)
[AorusLcd.Diagnostics.ModeQuery]::CheckTelemetryTrialFrame($save, $false)
$save[5] = 1
Require-Rejection $save $false
$query = [byte[]]::new(256)
([byte[]](0xDF, 0xCB, 0x55, 0xAC, 0x38)).CopyTo($query, 0)
[AorusLcd.Diagnostics.ModeQuery]::CheckTelemetryTrialFrame($query, $true)
Require-Rejection $query $false

'Verified E3 layout, telemetry test order, state guards, failure stops and transport limits offline.'
