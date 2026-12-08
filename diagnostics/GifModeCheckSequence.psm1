function Invoke-GifModeCheckSequence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][scriptblock]$Exchange,
        [Parameter(Mandatory)][scriptblock]$Observe,
        [scriptblock]$Wait = { param([int]$Milliseconds) Start-Sleep -Milliseconds $Milliseconds },
        # Bank 1 only, unless both banks hold the same frame count (after the two-bank trial).
        [byte[]]$AllowedSelectors = @(1)
    )

    function Send-Step([string]$Stage, [byte[]]$Frame, [switch]$Read) {
        $result = & $Exchange $Stage $Frame $Read.IsPresent
        if ($null -eq $result -or $null -eq $result.WriteStatus -or $result.WriteStatus -ne 0) {
            throw "Write failed at $Stage. Check stopped."
        }
        if ($Read) {
            if ($result.ReadStatus -ne 0 -or $result.Reply.Length -ne 4 -or $result.Reply[0] -ne $Frame[0]) {
                throw "Unexpected read or reply at $Stage. Check stopped."
            }
            return ,([byte[]]$result.Reply)
        }
    }

    function Require-Mode([string]$Stage, [byte]$Expected) {
        $reply = Send-Step $Stage (New-CheckCommand 0xDE) -Read
        if ($reply[2] -ne 1 -or $reply[1] -ne $Expected) {
            throw "Screen or power state differs from expectation at $Stage. Check stopped."
        }
        return ,$reply
    }

    $firmware = Send-Step Firmware (New-CheckCommand 0xD6) -Read
    if ([BitConverter]::ToString($firmware) -ne 'D6-12-01-02') {
        throw 'The approved F1.2 firmware signature is absent.'
    }
    $baseline = Send-Step StartingMode (New-CheckCommand 0xDE) -Read
    if ($baseline[2] -ne 1 -or $baseline[1] -notin 0x02,0x0B) {
        throw 'The panel must start on in built-in screen 2 or the original loop.'
    }
    # The boot-time frame-0 offset comes from bank 1, so the other bank is checked only when requested.
    $bank = Send-Step StartingBank (New-CheckCommand 0xD8) -Read
    if ($bank[1] -notin $AllowedSelectors) {
        throw "GIF selector $($bank[1]) is not allowed for this check. Stopped before selecting a screen."
    }

    Send-Step SelectGif (New-CheckCommand 0xE5 0x06)
    # No upload is in progress, so any failure after the selection still attempts the single restore.
    try {
        $gifMode = Require-Mode VerifyGifMode 0x06
        $observation = & $Observe
    }
    finally {
        # Unsaved selection: no save command is part of this check.
        Send-Step Restore (New-CheckCommand 0xE5 $baseline[1])
        Require-Mode VerifyRestore $baseline[1] | Out-Null
        $after = Send-Step VerifyBank (New-CheckCommand 0xD8) -Read
        if ($after[1] -ne $bank[1]) { throw 'GIF selector changed during the check.' }
    }

    [pscustomobject]@{
        Observation = "$observation"
        StartingMode = $baseline[1]
        GifBankSelector = $bank[1]
        GifModeReply = [BitConverter]::ToString($gifMode)
        Restored = $true
    }
}

function New-CheckCommand([byte]$Opcode, [byte]$Argument = 0) {
    $frame = [byte[]]::new(256)
    ([byte[]]($Opcode, 0xCB, 0x55, 0xAC, 0x38, $Argument)).CopyTo($frame, 0)
    return ,$frame
}

Export-ModuleMember -Function Invoke-GifModeCheckSequence
