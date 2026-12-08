# Host-side helpers shared by the interactive LCD diagnostics. No panel access.

function Assert-LcdBusAvailable {
    $service = Get-Service -ErrorAction Stop | Where-Object Name -eq 'OpenRGB'
    if ($service -and $service.Status -ne 'Stopped') {
        throw 'OpenRGB service must be stopped before LCD diagnostics.'
    }
    $conflicts = Get-Process -ErrorAction Stop | Where-Object ProcessName -in @(
        'OpenRGB', 'GCC', 'AorusLcd', 'AorusLcdService', 'AorusLcdManager', 'RGBFusion', 'rgbctrl'
    )
    if ($conflicts) { throw 'Close the other GPU lighting or LCD tool before LCD diagnostics.' }
}

function Assert-LcdInteractiveSession {
    if (![Environment]::UserInteractive -or [Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') {
        throw 'Run the authorized diagnostic in an interactive, STA PowerShell session.'
    }
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
}

# Returns the chosen answer, or 'No answer' after 25 seconds.
function Read-LcdObservation([string]$Title, [string]$Prompt) {
    $dialog = [System.Windows.Forms.Form]::new()
    $timer = [System.Windows.Forms.Timer]::new()
    try {
        $dialog.Text = $Title
        $dialog.ClientSize = [System.Drawing.Size]::new(470, 130)
        $dialog.StartPosition = 'CenterScreen'
        $dialog.FormBorderStyle = 'FixedDialog'
        $dialog.MaximizeBox = $false
        $dialog.MinimizeBox = $false
        $dialog.TopMost = $true
        $label = [System.Windows.Forms.Label]::new()
        $label.SetBounds(16, 12, 438, 56)
        $label.Text = "$Prompt The previous screen returns after 25 seconds."
        $dialog.Controls.Add($label)
        $x = 16
        foreach ($choice in 'Moving picture', 'Still picture', 'Blank, white or garbled') {
            $button = [System.Windows.Forms.Button]::new()
            $button.SetBounds($x, 80, 140, 32)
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

# Returns the owner's free-text note, or 'No answer' after $TimeoutSeconds.
function Read-LcdNote([string]$Title, [string]$Prompt, [int]$TimeoutSeconds = 120) {
    $dialog = [System.Windows.Forms.Form]::new()
    $timer = [System.Windows.Forms.Timer]::new()
    try {
        $dialog.Text = $Title
        $dialog.ClientSize = [System.Drawing.Size]::new(500, 190)
        $dialog.StartPosition = 'CenterScreen'
        $dialog.FormBorderStyle = 'FixedDialog'
        $dialog.MaximizeBox = $false
        $dialog.MinimizeBox = $false
        $dialog.TopMost = $true
        $label = [System.Windows.Forms.Label]::new()
        $label.SetBounds(16, 12, 468, 48)
        $label.Text = $Prompt
        $box = [System.Windows.Forms.TextBox]::new()
        $box.SetBounds(16, 66, 468, 66)
        $box.Multiline = $true
        $ok = [System.Windows.Forms.Button]::new()
        $ok.SetBounds(384, 144, 100, 32)
        $ok.Text = 'Done'
        $ok.DialogResult = 'OK'
        $dialog.AcceptButton = $null
        $dialog.Controls.AddRange(@($label, $box, $ok))
        $dialog.Tag = 'No answer'
        $ok.Add_Click({ $dialog.Tag = if ($box.Text.Trim()) { $box.Text.Trim() } else { 'Done, no note' } })
        $timer.Interval = $TimeoutSeconds * 1000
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

# Holds the desktop app's panel mutex for the duration of $Action.
function Invoke-WithLcdMutex([scriptblock]$Action) {
    $bus = [Threading.Mutex]::new($false, 'Local\AorusLcdManager.ModeControl')
    $held = $false
    try {
        try { $held = $bus.WaitOne(0) }
        catch [Threading.AbandonedMutexException] {
            $held = $true
            throw 'A previous LCD operation ended unexpectedly. Inspect the screen before any further panel access.'
        }
        if (!$held) { throw 'Another AORUS LCD Manager operation is in progress.' }
        & $Action
    }
    finally {
        if ($held) { $bus.ReleaseMutex() }
        $bus.Dispose()
    }
}

function Write-LcdExchange($Stage, $Result) {
    $reply = if ($Result.Reply) { [BitConverter]::ToString($Result.Reply) }
    Write-Host ('{0:o} {1} write={2} read={3} reply={4}' -f [DateTime]::UtcNow, $Stage,
        $Result.WriteStatus, $Result.ReadStatus, $reply)
}

Export-ModuleMember -Function Assert-LcdBusAvailable, Assert-LcdInteractiveSession, Read-LcdObservation,
    Read-LcdNote, Invoke-WithLcdMutex, Write-LcdExchange
