#Requires -Version 5.1
[CmdletBinding()]
param(
    [switch]$RunApproved,
    # Accept selector 01 or 02. Use only once both banks hold the same frame count.
    [switch]$AnyBank
)

$ErrorActionPreference = 'Stop'
Add-Type -Path @(
    (Join-Path $PSScriptRoot ModeQuery.cs)
    (Join-Path $PSScriptRoot GifModeCheckTransport.cs)
)
Import-Module (Join-Path $PSScriptRoot GifModeCheckSequence.psm1) -Force
Import-Module (Join-Path $PSScriptRoot LcdTrialHost.psm1) -Force
$allowed = if ($AnyBank) { [byte[]](1, 2) } else { [byte[]](1) }

$dryRun = Invoke-GifModeCheckSequence -Observe { 'Moving picture' } -AllowedSelectors $allowed -Exchange {
    param($Stage, [byte[]]$Frame, [bool]$Read)
    [AorusLcd.Diagnostics.ModeQuery]::CheckGifModeCheckFrame($Frame, $Read)
    $reply = switch ($Stage) {
        Firmware { 0xD6, 0x12, 1, 2 }
        { $_ -in 'StartingMode', 'VerifyRestore' } { 0xDE, 0x0B, 1, 2 }
        { $_ -in 'StartingBank', 'VerifyBank' } { 0xD8, 1, 1, 1 }
        VerifyGifMode { 0xDE, 6, 1, 2 }
    }
    [pscustomobject]@{ WriteStatus = 0; ReadStatus = 0; Reply = [byte[]]$reply }
}
if (!$dryRun.Restored) { throw 'Offline check failed.' }
Write-Host 'The GIF mode check passed offline frame validation.'
if (!$RunApproved) { return }

Assert-LcdInteractiveSession
Assert-LcdBusAvailable
Invoke-WithLcdMutex {
    Invoke-GifModeCheckSequence -AllowedSelectors $allowed -Observe {
        Read-LcdObservation 'AORUS GIF mode check' 'The LCD is now in GIF mode. What does it show?'
    } -Exchange {
        param($Stage, [byte[]]$Frame, [bool]$Read)
        Assert-LcdBusAvailable
        $result = [AorusLcd.Diagnostics.ModeQuery]::TransferGifModeCheckFrame($Frame, $Read)
        Write-LcdExchange $Stage $result
        return $result
    } | Format-List
}
