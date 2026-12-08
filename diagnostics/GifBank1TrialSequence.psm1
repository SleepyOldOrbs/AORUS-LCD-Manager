function Invoke-GifBank1TrialSequence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][scriptblock]$Exchange,
        [Parameter(Mandatory)][scriptblock]$Observe,
        [scriptblock]$Wait = { param([int]$Milliseconds) Start-Sleep -Milliseconds $Milliseconds }
    )

    $trial = & (Join-Path $PSScriptRoot Prepare-GifBank1Trial.ps1)
    $step = New-Bank1StepRunner $Exchange

    Assert-Bank1Firmware $step
    $baseline = & $step StartingMode (New-Bank1Command 0xDE) -Read
    if ($baseline[2] -ne 1 -or $baseline[1] -notin 0x02,0x0B) {
        throw 'The panel must start on in built-in screen 2 or the original loop.'
    }

    # Selector 02 routes the GIF header to bank 1 at address 0. Selector 01 means a cold boot restored
    # the header-time save from trial 1, and the upload would go to bank 2 instead.
    $bank = & $step StartingBank (New-Bank1Command 0xD8) -Read
    if ($bank[1] -ne 2) {
        throw 'GIF selector 02 is required to route the upload to bank 1. Trial stopped before any write.'
    }

    & $step SelectGif (New-Bank1Command 0xE5 0x06)
    Assert-Bank1Mode $step VerifyGifMode 0x06
    & $Wait 2000
    & $step Begin $trial.Begin
    & $Wait 500
    & $step Header $trial.Header
    & $Wait 1400
    & $step Page $trial.Page
    & $Wait 500
    & $step Finish $trial.Finish

    # A failed or ambiguous upload stops before any further command.
    $bank = & $step VerifyBank (New-Bank1Command 0xD8) -Read
    if ($bank[1] -ne 1) {
        throw 'The expected change to bank 1 was not confirmed after the upload.'
    }
    Assert-Bank1Mode $step VerifyPlaybackMode 0x06

    # AA persists the live configuration, including mode 06 and selector 01. The firmware saves
    # asynchronously, so nothing that changes the configuration is sent until the wait has passed.
    & $step Save $trial.Save
    & $Wait 2000
    Assert-Bank1Mode $step VerifySavedMode 0x06

    try { $observed = & $Observe }
    finally {
        # Unsaved: the cold boot restores the saved GIF mode.
        & $step Restore (New-Bank1Command 0xE5 $baseline[1])
        Assert-Bank1Mode $step VerifyRestore $baseline[1]
    }

    [pscustomobject]@{
        ObservedBeforeReboot = $observed -eq $true
        Saved = $true
        Restored = $true
        StartingMode = $baseline[1]
        GifBankSelector = $bank[1]
    }
}

function Invoke-GifBank1PostBootCheck {
    [CmdletBinding()]
    param([Parameter(Mandatory)][scriptblock]$Exchange)

    # Read-only: three queries after the owner's cold boot.
    $step = New-Bank1StepRunner $Exchange
    Assert-Bank1Firmware $step
    $mode = & $step BootMode (New-Bank1Command 0xDE) -Read
    $bank = & $step BootBank (New-Bank1Command 0xD8) -Read
    [pscustomobject]@{
        Mode = $mode[1]
        On = $mode[2] -eq 1
        GifBankSelector = $bank[1]
        MatchesSavedTrial = $mode[2] -eq 1 -and $mode[1] -eq 0x06 -and $bank[1] -eq 1
        ModeReply = [BitConverter]::ToString($mode)
        BankReply = [BitConverter]::ToString($bank)
    }
}

function New-Bank1StepRunner([scriptblock]$Exchange) {
    return {
        param([string]$Stage, [byte[]]$Frame, [switch]$Read)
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
    }.GetNewClosure()
}

function Assert-Bank1Firmware([scriptblock]$Step) {
    $firmware = & $Step Firmware (New-Bank1Command 0xD6) -Read
    if ([BitConverter]::ToString($firmware) -ne 'D6-12-01-02') {
        throw 'The approved F1.2 firmware signature is absent.'
    }
}

function Assert-Bank1Mode([scriptblock]$Step, [string]$Stage, [byte]$Expected) {
    $reply = & $Step $Stage (New-Bank1Command 0xDE) -Read
    if ($reply[2] -ne 1 -or $reply[1] -ne $Expected) {
        throw "Screen or power state differs from expectation at $Stage. Trial stopped."
    }
}

function New-Bank1Command([byte]$Opcode, [byte]$Argument = 0) {
    $frame = [byte[]]::new(256)
    ([byte[]]($Opcode, 0xCB, 0x55, 0xAC, 0x38, $Argument)).CopyTo($frame, 0)
    return ,$frame
}

Export-ModuleMember -Function Invoke-GifBank1TrialSequence, Invoke-GifBank1PostBootCheck
