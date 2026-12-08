function Invoke-GifTrialSequence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][scriptblock]$Exchange,
        [Parameter(Mandatory)][scriptblock]$Observe,
        [scriptblock]$Wait = { param([int]$Milliseconds) Start-Sleep -Milliseconds $Milliseconds }
    )

    $trial = & (Join-Path $PSScriptRoot Prepare-GifTrial.ps1)
    $modeQuery = New-TrialCommand 0xDE
    $bankQuery = New-TrialCommand 0xD8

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
        $reply = Send-Step $Stage $modeQuery -Read
        if ($reply[2] -ne 1 -or $reply[1] -ne $Expected) {
            throw "Screen or power state differs from expectation at $Stage. Trial stopped."
        }
    }

    $firmware = Send-Step Firmware (New-TrialCommand 0xD6) -Read
    if ([BitConverter]::ToString($firmware) -ne 'D6-12-01-02') {
        throw 'The approved F1.2 firmware signature is absent.'
    }

    $baseline = Send-Step StartingMode $modeQuery -Read
    if ($baseline[2] -ne 1 -or $baseline[1] -notin 0x02,0x0B) {
        throw 'The panel must start on in built-in screen 2 or the original loop.'
    }

    $bank = Send-Step StartingBank $bankQuery -Read
    if ($bank[1] -ne 1) {
        throw 'The alternate upload bank is not selected.'
    }

    Send-Step SelectGif (New-TrialCommand 0xE5 0x06)
    Require-Mode VerifyGifMode 0x06
    & $Wait 2000
    Send-Step Begin $trial.Begin
    & $Wait 500
    Send-Step Header $trial.Header
    & $Wait 1400
    Send-Step Page $trial.Page
    & $Wait 500
    Send-Step Finish $trial.Finish

    # A failed or ambiguous upload stops before restoration. An incomplete receiver can interpret a command as data.
    $bank = Send-Step VerifyBank $bankQuery -Read
    if ($bank[1] -ne 2) {
        throw 'The expected bank change was not confirmed after the upload.'
    }
    Require-Mode VerifyPlaybackMode 0x06

    try { $confirmed = & $Observe }
    finally {
        Send-Step Restore (New-TrialCommand 0xE5 $baseline[1])
        Require-Mode VerifyRestore $baseline[1]
    }

    [pscustomobject]@{
        ObservedPlayback = $confirmed -eq $true
        Restored = $true
        StartingMode = $baseline[1]
        GifBankSelector = $bank[1]
    }
}

function New-TrialCommand([byte]$Opcode, [byte]$Argument = 0) {
    $frame = [byte[]]::new(256)
    ([byte[]]($Opcode, 0xCB, 0x55, 0xAC, 0x38, $Argument)).CopyTo($frame, 0)
    return ,$frame
}

Export-ModuleMember -Function Invoke-GifTrialSequence
