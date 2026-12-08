#Requires -Version 5.1
[CmdletBinding()]
param([switch]$RunApproved)

$ErrorActionPreference = 'Stop'
Add-Type -Path @(
    (Join-Path $PSScriptRoot ModeQuery.cs)
    (Join-Path $PSScriptRoot GifTrialTransport.cs)
)
Import-Module (Join-Path $PSScriptRoot GifTrialSequence.psm1) -Force

$offlineExchange = {
    param($Stage, [byte[]]$Frame, [bool]$Read)
    [AorusLcd.Diagnostics.ModeQuery]::CheckGifTrialFrame($Frame, $Read)
    $reply = switch ($Stage) {
        Firmware { 0xD6, 0x12, 1, 2 }
        { $_ -in 'StartingMode', 'VerifyRestore' } { 0xDE, 0x0B, 1, 0 }
        StartingBank { 0xD8, 1, 1, 2 }
        VerifyBank { 0xD8, 2, 1, 2 }
        { $_ -in 'VerifyGifMode', 'VerifyPlaybackMode' } { 0xDE, 6, 1, 0 }
    }
    [pscustomobject]@{ WriteStatus = 0; ReadStatus = 0; Reply = [byte[]]$reply }
}
$dryRun = Invoke-GifTrialSequence -Exchange $offlineExchange -Observe { $true } -Wait {}
if (!$dryRun.Restored -or !$dryRun.ObservedPlayback) { throw 'Offline trial checks failed.' }
Write-Host 'The fixed GIF sequence passed offline frame validation.'
if (!$RunApproved) { return }

function Assert-BusAvailable {
    $service = Get-Service -ErrorAction Stop | Where-Object Name -eq 'OpenRGB'
    if ($service -and $service.Status -ne 'Stopped') {
        throw 'OpenRGB service must be stopped before the GIF trial.'
    }
    $conflicts = Get-Process -ErrorAction Stop | Where-Object ProcessName -in @(
        'OpenRGB', 'GCC', 'AorusLcd', 'AorusLcdService', 'RGBFusion', 'rgbctrl'
    )
    if ($conflicts) { throw 'Close the other GPU lighting or LCD tool before the GIF trial.' }
}

function Confirm-Playback {
    $dialog = [System.Windows.Forms.Form]::new()
    $timer = [System.Windows.Forms.Timer]::new()
    try {
        $dialog.Text = 'AORUS GIF trial'
        $dialog.ClientSize = [System.Drawing.Size]::new(420, 115)
        $dialog.StartPosition = 'CenterScreen'
        $dialog.FormBorderStyle = 'FixedDialog'
        $dialog.MaximizeBox = $false
        $dialog.MinimizeBox = $false
        $dialog.TopMost = $true
        $label = [System.Windows.Forms.Label]::new()
        $label.SetBounds(16, 16, 388, 40)
        $label.Text = 'Are blue-teal and amber alternating on the graphics card LCD? The previous screen will return after 25 seconds.'
        $yes = [System.Windows.Forms.Button]::new()
        $yes.SetBounds(16, 64, 185, 32)
        $yes.Text = 'Yes, colours alternate'
        $yes.DialogResult = 'Yes'
        $no = [System.Windows.Forms.Button]::new()
        $no.SetBounds(212, 64, 192, 32)
        $no.Text = 'No or unsure'
        $no.DialogResult = 'Cancel'
        $dialog.CancelButton = $no
        $dialog.Controls.AddRange(@($label, $yes, $no))
        $timer.Interval = 25000
        $timer.Add_Tick({ $dialog.Close() })
        $timer.Start()
        return $dialog.ShowDialog() -eq 'Yes'
    }
    finally {
        $timer.Dispose()
        $dialog.Dispose()
    }
}

if (![Environment]::UserInteractive -or [Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') {
    throw 'Run the authorized trial in an interactive, STA PowerShell session.'
}
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Assert-BusAvailable
$bus = [Threading.Mutex]::new($false, 'Local\AorusLcdManager.ModeControl')
$held = $false
try {
    try { $held = $bus.WaitOne(0) }
    catch [Threading.AbandonedMutexException] {
        $held = $true
        throw 'A previous LCD operation ended unexpectedly. Inspect the screen before any further panel access.'
    }
    if (!$held) { throw 'Another AORUS LCD Manager operation is in progress.' }

    Invoke-GifTrialSequence -Exchange {
        param($Stage, [byte[]]$Frame, [bool]$Read)
        Assert-BusAvailable
        $result = [AorusLcd.Diagnostics.ModeQuery]::TransferGifTrialFrame($Frame, $Read)
        $reply = if ($result.Reply) { [BitConverter]::ToString($result.Reply) }
        Write-Host ('{0:o} {1} write={2} read={3} reply={4}' -f [DateTime]::UtcNow, $Stage,
            $result.WriteStatus, $result.ReadStatus, $reply)
        return $result
    } -Observe { Confirm-Playback }
}
finally {
    if ($held) { $bus.ReleaseMutex() }
    $bus.Dispose()
}
