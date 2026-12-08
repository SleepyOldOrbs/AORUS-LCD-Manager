#Requires -Version 5.1
[CmdletBinding(DefaultParameterSetName = 'Offline')]
param(
    [Parameter(ParameterSetName = 'Trial')][switch]$RunApproved,
    [Parameter(ParameterSetName = 'PostBoot')][switch]$PostBootCheck
)

$ErrorActionPreference = 'Stop'
Add-Type -Path @(
    (Join-Path $PSScriptRoot ModeQuery.cs)
    (Join-Path $PSScriptRoot GifBank1TrialTransport.cs)
)
Import-Module (Join-Path $PSScriptRoot GifBank1TrialSequence.psm1) -Force

$offlineExchange = {
    param($Stage, [byte[]]$Frame, [bool]$Read)
    [AorusLcd.Diagnostics.ModeQuery]::CheckGifBank1TrialFrame($Frame, $Read)
    $reply = switch ($Stage) {
        Firmware { 0xD6, 0x12, 1, 2 }
        { $_ -in 'StartingMode', 'VerifyRestore' } { 0xDE, 0x02, 1, 1 }
        StartingBank { 0xD8, 2, 2, 1 }
        VerifyBank { 0xD8, 1, 2, 1 }
        { $_ -in 'VerifyGifMode', 'VerifyPlaybackMode', 'VerifySavedMode', 'BootMode' } { 0xDE, 6, 1, 1 }
        BootBank { 0xD8, 1, 2, 1 }
    }
    [pscustomobject]@{ WriteStatus = 0; ReadStatus = 0; Reply = [byte[]]$reply }
}
$dryRun = Invoke-GifBank1TrialSequence -Exchange $offlineExchange -Observe { $true } -Wait {}
$dryBoot = Invoke-GifBank1PostBootCheck -Exchange $offlineExchange
if (!$dryRun.Saved -or !$dryRun.Restored -or !$dryBoot.MatchesSavedTrial) { throw 'Offline trial checks failed.' }
Write-Host 'The fixed bank-1 GIF sequence and post-boot check passed offline frame validation.'
if (!$RunApproved -and !$PostBootCheck) { return }

function Assert-BusAvailable {
    $service = Get-Service -ErrorAction Stop | Where-Object Name -eq 'OpenRGB'
    if ($service -and $service.Status -ne 'Stopped') {
        throw 'OpenRGB service must be stopped before the GIF trial.'
    }
    $conflicts = Get-Process -ErrorAction Stop | Where-Object ProcessName -in @(
        'OpenRGB', 'GCC', 'AorusLcd', 'AorusLcdService', 'AorusLcdManager', 'RGBFusion', 'rgbctrl'
    )
    if ($conflicts) { throw 'Close the other GPU lighting or LCD tool before the GIF trial.' }
}

function Confirm-Playback {
    $dialog = [System.Windows.Forms.Form]::new()
    $timer = [System.Windows.Forms.Timer]::new()
    try {
        $dialog.Text = 'AORUS bank-1 GIF trial'
        $dialog.ClientSize = [System.Drawing.Size]::new(440, 130)
        $dialog.StartPosition = 'CenterScreen'
        $dialog.FormBorderStyle = 'FixedDialog'
        $dialog.MaximizeBox = $false
        $dialog.MinimizeBox = $false
        $dialog.TopMost = $true
        $label = [System.Windows.Forms.Label]::new()
        $label.SetBounds(16, 12, 408, 56)
        $label.Text = 'Note what the graphics card LCD shows now. Is it cycling green and blue (red may appear once)? A wrong or frozen picture is expected before the reboot. Screen 2 returns after 25 seconds.'
        $yes = [System.Windows.Forms.Button]::new()
        $yes.SetBounds(16, 80, 195, 32)
        $yes.Text = 'Yes, colours cycle'
        $yes.DialogResult = 'Yes'
        $no = [System.Windows.Forms.Button]::new()
        $no.SetBounds(229, 80, 195, 32)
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
$liveExchange = {
    param($Stage, [byte[]]$Frame, [bool]$Read)
    Assert-BusAvailable
    $result = [AorusLcd.Diagnostics.ModeQuery]::TransferGifBank1TrialFrame($Frame, $Read)
    $reply = if ($result.Reply) { [BitConverter]::ToString($result.Reply) }
    Write-Host ('{0:o} {1} write={2} read={3} reply={4}' -f [DateTime]::UtcNow, $Stage,
        $result.WriteStatus, $result.ReadStatus, $reply)
    return $result
}
$bus = [Threading.Mutex]::new($false, 'Local\AorusLcdManager.ModeControl')
$held = $false
try {
    try { $held = $bus.WaitOne(0) }
    catch [Threading.AbandonedMutexException] {
        $held = $true
        throw 'A previous LCD operation ended unexpectedly. Inspect the screen before any further panel access.'
    }
    if (!$held) { throw 'Another AORUS LCD Manager operation is in progress.' }

    if ($PostBootCheck) {
        Invoke-GifBank1PostBootCheck -Exchange $liveExchange | Format-List
    }
    else {
        Invoke-GifBank1TrialSequence -Exchange $liveExchange -Observe { Confirm-Playback } | Format-List
    }
}
finally {
    if ($held) { $bus.ReleaseMutex() }
    $bus.Dispose()
}
