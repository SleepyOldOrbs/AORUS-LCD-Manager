# First live telemetry test on F1.2. See docs/Legacy-LCD.md, "Plan: first live telemetry test (E3)".

function New-TelemetryCommand([byte]$Opcode) {
    $frame = [byte[]]::new(256)
    ([byte[]]($Opcode, 0xCB, 0x55, 0xAC, 0x38)).CopyTo($frame, 0)
    return ,$frame
}

# E3 layout decoded at 0x7EF4: temp, clock (BE), load, fan RPM (BE), memory clock (BE), memory load, FPS (BE), power W (BE).
function New-SensorFrame {
    param([int]$Temperature, [int]$Clock, [int]$Load, [int]$Fan = 0, [int]$MemoryClock = 0, [int]$MemoryLoad = 0,
        [int]$Fps = 0, [int]$Power)
    foreach ($pair in @(@('Temperature', $Temperature, 255), @('Load', $Load, 100), @('MemoryLoad', $MemoryLoad, 100),
            @('Clock', $Clock, 65535), @('Fan', $Fan, 65535), @('MemoryClock', $MemoryClock, 65535),
            @('Fps', $Fps, 65535), @('Power', $Power, 999))) {
        if ($pair[1] -lt 0 -or $pair[1] -gt $pair[2]) { throw "$($pair[0]) $($pair[1]) is outside 0-$($pair[2])." }
    }
    $frame = New-TelemetryCommand 0xE3
    $frame[5] = $Temperature
    $frame[6] = $Clock -shr 8; $frame[7] = $Clock -band 0xFF
    $frame[8] = $Load
    $frame[9] = $Fan -shr 8; $frame[10] = $Fan -band 0xFF
    $frame[11] = $MemoryClock -shr 8; $frame[12] = $MemoryClock -band 0xFF
    $frame[13] = $MemoryLoad
    $frame[14] = $Fps -shr 8; $frame[15] = $Fps -band 0xFF
    $frame[16] = $Power -shr 8; $frame[17] = $Power -band 0xFF
    return ,$frame
}

function Invoke-TelemetryTrialSequence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][scriptblock]$Exchange,
        # Returns @{ Temperature; Clock; Load; Power } from the target GPU.
        [Parameter(Mandatory)][scriptblock]$Sample,
        # Called with a stage name and prompt; returns the owner's note.
        [Parameter(Mandatory)][scriptblock]$Note,
        [scriptblock]$Wait = { param([int]$Milliseconds) Start-Sleep -Milliseconds $Milliseconds },
        [scriptblock]$Report = { param($Text) },
        [int]$LiveSeconds = 30
    )

    function Send-Step([string]$Stage, [byte[]]$Frame, [switch]$Read) {
        $result = & $Exchange $Stage $Frame $Read.IsPresent
        if ($null -eq $result -or $null -eq $result.WriteStatus -or $result.WriteStatus -ne 0) {
            throw "Write failed at $Stage. Test stopped."
        }
        if ($Read) {
            if ($result.ReadStatus -ne 0 -or $result.Reply.Length -ne 4 -or $result.Reply[0] -ne $Frame[0]) {
                throw "Unexpected read or reply at $Stage. Test stopped."
            }
            return ,([byte[]]$result.Reply)
        }
    }

    # Screen and power (DE bytes 1-2), GIF selector (D8 byte 1) and every DF byte must stay as they were.
    function Get-State([string]$Stage) {
        $mode = Send-Step "${Stage}Mode" (New-TelemetryCommand 0xDE) -Read
        $bank = Send-Step "${Stage}Bank" (New-TelemetryCommand 0xD8) -Read
        $overlay = Send-Step "${Stage}Overlay" (New-TelemetryCommand 0xDF) -Read
        '{0:X2}{1:X2}/{2:X2}/{3}' -f $mode[1], $mode[2], $bank[1], [BitConverter]::ToString($overlay, 1)
    }
    function Assert-State([string]$Stage, [string]$Expected) {
        $state = Get-State $Stage
        if ($state -ne $Expected) { throw "Panel state changed at $Stage ($Expected -> $state). Test stopped." }
    }

    $notes = [ordered]@{}
    $notes.BeforeFeed = & $Note 'BeforeFeed' 'Nothing has been sent yet. Which GPU readings does the LCD show now, and do they match the GPU telemetry tab?'

    $firmware = Send-Step Firmware (New-TelemetryCommand 0xD6) -Read
    if ([BitConverter]::ToString($firmware) -ne 'D6-12-01-02') { throw 'The approved F1.2 firmware signature is absent.' }
    $baseline = Get-State Starting
    if (!$baseline.StartsWith('0601/01/')) {
        throw "The panel must be on in GIF mode 06 with selector 01 (found $baseline). Stopped before any write."
    }

    # Align the saved block with the live state, so the first E3's configuration reload changes nothing.
    Send-Step Save (New-TelemetryCommand 0xAA)
    & $Wait 2000
    Assert-State AfterSave $baseline

    Send-Step Synthetic (New-SensorFrame -Temperature 42 -Clock 1234 -Load 56 -Fan 789 -MemoryClock 2345 -MemoryLoad 67 -Fps 0 -Power 123)
    & $Wait 1000
    Assert-State AfterSynthetic $baseline
    $notes.Synthetic = & $Note 'Synthetic' 'Test values sent: 42 C, 1234 MHz, 56 %, 123 W. Watch the LCD for 30 seconds. Which of these appear?'

    $sent = [Collections.Generic.List[string]]::new()
    for ($second = 0; $second -lt $LiveSeconds; $second++) {
        $gpu = & $Sample
        $power = [int][Math]::Round([double]$gpu.Power)
        $frame = New-SensorFrame -Temperature $gpu.Temperature -Clock $gpu.Clock -Load $gpu.Load -Power $power
        Send-Step "Live$second" $frame
        $line = '{0} C  {1} MHz  {2} %  {3} W' -f $gpu.Temperature, $gpu.Clock, $gpu.Load, $power
        $sent.Add($line)
        & $Report "Sent $($second + 1)/${LiveSeconds}: $line"
        & $Wait 1000
    }
    Assert-State AfterLive $baseline
    $notes.Live = & $Note 'Live' "Live readings were sent each second; the last was $($sent[-1]). Did the LCD follow them?"

    [pscustomobject]@{
        State = $baseline
        LiveFrames = $sent.Count
        LastLive = $sent[-1]
        BeforeFeed = $notes.BeforeFeed
        Synthetic = $notes.Synthetic
        Live = $notes.Live
    }
}

Export-ModuleMember -Function Invoke-TelemetryTrialSequence, New-SensorFrame
