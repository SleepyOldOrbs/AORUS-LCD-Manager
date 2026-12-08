function Invoke-GifTwoBankTrialSequence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][scriptblock]$Exchange,
        [Parameter(Mandatory)][scriptblock]$Observe,
        [scriptblock]$Wait = { param([int]$Milliseconds) Start-Sleep -Milliseconds $Milliseconds }
    )

    # The same three-frame payload goes to both banks, so the boot-time frame-0 offset
    # (2 + 10 x bank-1 frame count) suits whichever bank the selector names after the next panel restart.
    $trial = & (Join-Path $PSScriptRoot Prepare-GifBank1Trial.ps1)

    function Send-Step([string]$Stage, [byte[]]$Frame, [switch]$Read) {
        $result = & $Exchange $Stage $Frame $Read.IsPresent
        if ($null -eq $result -or $null -eq $result.WriteStatus -or $result.WriteStatus -ne 0) {
            throw "Write failed at $Stage. Trial stopped."
        }
        if ($Read) {
            if ($result.ReadStatus -ne 0 -or $result.Reply.Length -ne 4 -or $result.Reply[0] -ne $Frame[0]) {
                throw "Unexpected read or reply at $Stage. Trial stopped."
            }
            return ,([byte[]]$result.Reply)
        }
    }

    function Require-Mode([string]$Stage, [byte]$Expected) {
        $reply = Send-Step $Stage (New-TwoBankCommand 0xDE) -Read
        if ($reply[2] -ne 1 -or $reply[1] -ne $Expected) {
            throw "Screen or power state differs from expectation at $Stage. Trial stopped."
        }
    }

    function Send-Upload([string]$Bank, [byte]$ExpectedSelector) {
        & $Wait 2000
        Send-Step "Begin$Bank" $trial.Begin
        & $Wait 500
        Send-Step "Header$Bank" $trial.Header
        & $Wait 1400
        Send-Step "Page$Bank" $trial.Page
        & $Wait 500
        Send-Step "Finish$Bank" $trial.Finish
        # A failed or ambiguous upload stops before any further command.
        $selector = Send-Step "VerifyBank$Bank" (New-TwoBankCommand 0xD8) -Read
        if ($selector[1] -ne $ExpectedSelector) {
            throw "The expected selector $ExpectedSelector was not confirmed after the $Bank upload."
        }
        Require-Mode "VerifyPlaybackMode$Bank" 0x06
    }

    $firmware = Send-Step Firmware (New-TwoBankCommand 0xD6) -Read
    if ([BitConverter]::ToString($firmware) -ne 'D6-12-01-02') {
        throw 'The approved F1.2 firmware signature is absent.'
    }
    $baseline = Send-Step StartingMode (New-TwoBankCommand 0xDE) -Read
    if ($baseline[2] -ne 1 -or $baseline[1] -notin 0x02,0x0B) {
        throw 'The panel must start on in built-in screen 2 or the original loop.'
    }
    # Selector 01 routes the first header to bank 2; its finish selects 02, which routes the second to bank 1.
    $bank = Send-Step StartingBank (New-TwoBankCommand 0xD8) -Read
    if ($bank[1] -ne 1) {
        throw 'GIF selector 01 is required for the two-bank order. Stopped before any write.'
    }

    Send-Step SelectGif (New-TwoBankCommand 0xE5 0x06)
    Require-Mode VerifyGifMode 0x06
    Send-Upload Bank2 2
    Send-Upload Bank1 1

    try { $observed = & $Observe }
    finally {
        # Unsaved; the next panel restart applies the boot offset from the new bank-1 table.
        Send-Step Restore (New-TwoBankCommand 0xE5 $baseline[1])
        Require-Mode VerifyRestore $baseline[1]
    }

    [pscustomobject]@{
        ObservedBeforeRestart = "$observed"
        Restored = $true
        StartingMode = $baseline[1]
        GifBankSelector = 1
    }
}

function New-TwoBankCommand([byte]$Opcode, [byte]$Argument = 0) {
    $frame = [byte[]]::new(256)
    ([byte[]]($Opcode, 0xCB, 0x55, 0xAC, 0x38, $Argument)).CopyTo($frame, 0)
    return ,$frame
}

Export-ModuleMember -Function Invoke-GifTwoBankTrialSequence
