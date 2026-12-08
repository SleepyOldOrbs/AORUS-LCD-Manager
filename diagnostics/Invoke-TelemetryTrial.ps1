#Requires -Version 5.1
[CmdletBinding()]
param([switch]$RunApproved)

$ErrorActionPreference = 'Stop'
Add-Type -Path @(
    (Join-Path $PSScriptRoot ModeQuery.cs)
    (Join-Path $PSScriptRoot TelemetryTrialTransport.cs)
)
Import-Module (Join-Path $PSScriptRoot TelemetryTrialSequence.psm1) -Force
Import-Module (Join-Path $PSScriptRoot LcdTrialHost.psm1) -Force

$offlineExchange = {
    param($Stage, [byte[]]$Frame, [bool]$Read)
    [AorusLcd.Diagnostics.ModeQuery]::CheckTelemetryTrialFrame($Frame, $Read)
    $reply = switch -Wildcard ($Stage) {
        Firmware { 0xD6, 0x12, 1, 2 }
        *Mode { 0xDE, 6, 1, 1 }
        *Bank { 0xD8, 1, 1, 2 }
        *Overlay { 0xDF, 0x81, 5, 0 }
    }
    [pscustomobject]@{ WriteStatus = 0; ReadStatus = 0; Reply = [byte[]]$reply }
}
$dryRun = Invoke-TelemetryTrialSequence -Exchange $offlineExchange -Wait {} -LiveSeconds 2 -Note { 'offline' } `
    -Sample { @{ Temperature = 38; Clock = 360; Load = 1; Power = 16.6 } }
if ($dryRun.LiveFrames -ne 2) { throw 'Offline telemetry checks failed.' }
Write-Host 'The telemetry sequence passed offline frame validation.'
if (!$RunApproved) { return }

# The exact board, read through the driver's own tool once per second.
function Get-GpuSample {
    $line = & nvidia-smi --query-gpu=pci.device_id,pci.sub_device_id,temperature.gpu,clocks.gr,utilization.gpu,power.draw `
        --format=csv,noheader,nounits
    $rows = @($line | Where-Object { $_ -match '^0x2C0210DE, 0x418C1458,' })
    if ($LASTEXITCODE -ne 0 -or $rows.Count -ne 1) { throw 'nvidia-smi did not report exactly one target GPU.' }
    $values = $rows[0].Split(',') | ForEach-Object { $_.Trim() }
    @{ Temperature = [int]$values[2]; Clock = [int]$values[3]; Load = [int]$values[4]
       Power = [double]::Parse($values[5], [Globalization.CultureInfo]::InvariantCulture) }
}

Assert-LcdInteractiveSession
Assert-LcdBusAvailable
[void](Get-GpuSample)
Invoke-WithLcdMutex {
    Invoke-TelemetryTrialSequence -Sample { Get-GpuSample } -Report { param($Text) Write-Host $Text } `
        -Note { param($Stage, $Prompt) Read-LcdNote "AORUS telemetry test: $Stage" $Prompt } -Exchange {
            param($Stage, [byte[]]$Frame, [bool]$Read)
            Assert-LcdBusAvailable
            $result = [AorusLcd.Diagnostics.ModeQuery]::TransferTelemetryTrialFrame($Frame, $Read)
            Write-LcdExchange $Stage $result
            return $result
        } | Format-List
}
