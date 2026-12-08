#Requires -Version 5.1
[CmdletBinding()]
param([switch]$RunApproved)

$ErrorActionPreference = 'Stop'
Add-Type -Path @(
    (Join-Path $PSScriptRoot ModeQuery.cs)
    (Join-Path $PSScriptRoot GifModeCheckTransport.cs)
)
Import-Module (Join-Path $PSScriptRoot GifModeCheckSequence.psm1) -Force

$dryRun = Invoke-GifModeCheckSequence -Observe { 'Moving picture' } -Exchange {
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

function Assert-BusAvailable {
    $service = Get-Service -ErrorAction Stop | Where-Object Name -eq 'OpenRGB'
    if ($service -and $service.Status -ne 'Stopped') {
        throw 'OpenRGB service must be stopped before the GIF mode check.'
    }
    $conflicts = Get-Process -ErrorAction Stop | Where-Object ProcessName -in @(
        'OpenRGB', 'GCC', 'AorusLcd', 'AorusLcdService', 'AorusLcdManager', 'RGBFusion', 'rgbctrl'
    )
    if ($conflicts) { throw 'Close the other GPU lighting or LCD tool before the GIF mode check.' }
}

function Read-Observation {
    $dialog = [System.Windows.Forms.Form]::new()
    $timer = [System.Windows.Forms.Timer]::new()
    try {
        $dialog.Text = 'AORUS GIF mode check'
        $dialog.ClientSize = [System.Drawing.Size]::new(470, 120)
        $dialog.StartPosition = 'CenterScreen'
        $dialog.FormBorderStyle = 'FixedDialog'
        $dialog.MaximizeBox = $false
        $dialog.MinimizeBox = $false
        $dialog.TopMost = $true
        $label = [System.Windows.Forms.Label]::new()
        $label.SetBounds(16, 12, 438, 44)
        $label.Text = 'The LCD is now in GIF mode. What does it show? The previous screen returns after 25 seconds.'
        $dialog.Controls.Add($label)
        $x = 16
        foreach ($choice in 'Moving picture', 'Still picture', 'Blank, white or garbled') {
            $button = [System.Windows.Forms.Button]::new()
            $button.SetBounds($x, 70, 140, 32)
            $button.Text = $choice
            $button.Tag = $choice
            $button.Add_Click({ param($sender) $dialog.Tag = $sender.Tag; $dialog.Close() })
            $dialog.Controls.Add($button)
            $x += 149
        }
        $dialog.Tag = 'No answer'
        $timer.Interval = 25000
        $timer.Add_Tick({ $dialog.Close() })
        $timer.Start()
        [void]$dialog.ShowDialog()
        return $dialog.Tag
    }
    finally {
        $timer.Dispose()
        $dialog.Dispose()
    }
}

if (![Environment]::UserInteractive -or [Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') {
    throw 'Run the authorized check in an interactive, STA PowerShell session.'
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

    Invoke-GifModeCheckSequence -Observe { Read-Observation } -Exchange {
        param($Stage, [byte[]]$Frame, [bool]$Read)
        Assert-BusAvailable
        $result = [AorusLcd.Diagnostics.ModeQuery]::TransferGifModeCheckFrame($Frame, $Read)
        $reply = if ($result.Reply) { [BitConverter]::ToString($result.Reply) }
        Write-Host ('{0:o} {1} write={2} read={3} reply={4}' -f [DateTime]::UtcNow, $Stage,
            $result.WriteStatus, $result.ReadStatus, $reply)
        return $result
    } | Format-List
}
finally {
    if ($held) { $bus.ReleaseMutex() }
    $bus.Dispose()
}
