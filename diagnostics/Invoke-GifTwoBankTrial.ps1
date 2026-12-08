#Requires -Version 5.1
[CmdletBinding()]
param([switch]$RunApproved)

$ErrorActionPreference = 'Stop'
Add-Type -Path @(
    (Join-Path $PSScriptRoot ModeQuery.cs)
    (Join-Path $PSScriptRoot GifTwoBankTrialTransport.cs)
)
Import-Module (Join-Path $PSScriptRoot GifTwoBankTrialSequence.psm1) -Force
Import-Module (Join-Path $PSScriptRoot LcdTrialHost.psm1) -Force

$dryRun = Invoke-GifTwoBankTrialSequence -Observe { 'Still picture' } -Wait {} -Exchange {
    param($Stage, [byte[]]$Frame, [bool]$Read)
    [AorusLcd.Diagnostics.ModeQuery]::CheckGifTwoBankTrialFrame($Frame, $Read)
    $reply = switch -Wildcard ($Stage) {
        Firmware { 0xD6, 0x12, 1, 2 }
        StartingMode { 0xDE, 0x0B, 1, 1 }
        VerifyRestore { 0xDE, 0x0B, 1, 1 }
        StartingBank { 0xD8, 1, 1, 1 }
        VerifyBankBank2 { 0xD8, 2, 2, 1 }
        VerifyBankBank1 { 0xD8, 1, 2, 2 }
        Verify*Mode* { 0xDE, 6, 1, 1 }
    }
    [pscustomobject]@{ WriteStatus = 0; ReadStatus = 0; Reply = [byte[]]$reply }
}
if (!$dryRun.Restored) { throw 'Offline trial checks failed.' }
Write-Host 'The fixed two-bank GIF sequence passed offline frame validation.'
if (!$RunApproved) { return }

Assert-LcdInteractiveSession
Assert-LcdBusAvailable
Invoke-WithLcdMutex {
    Invoke-GifTwoBankTrialSequence -Exchange {
        param($Stage, [byte[]]$Frame, [bool]$Read)
        Assert-LcdBusAvailable
        $result = [AorusLcd.Diagnostics.ModeQuery]::TransferGifTwoBankTrialFrame($Frame, $Read)
        Write-LcdExchange $Stage $result
        return $result
    } -Observe {
        Read-LcdObservation 'AORUS two-bank GIF trial' 'Both uploads finished. What does the graphics card LCD show now? A wrong or frozen picture is possible before the panel restarts.'
    } | Format-List
}
