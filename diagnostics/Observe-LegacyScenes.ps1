#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Capture)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot LegacyMode.psm1) -Force
Add-Type -Path (Join-Path $PSScriptRoot ModeQuery.cs)
if (!$Capture) {
    Write-Output 'Transport compiled. Use -Capture to open the interactive three-scene test.'
    return
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$session = (Get-Process -Id $PID).SessionId
$frame = New-LegacyModeRequest
$state = @{ Started = $false; Count = 0; RestoreClient = $false; Helper = $null; Signal = $null }
$form = [Windows.Forms.Form]::new()
$form.Text = 'AORUS LCD scene capture'
$form.ClientSize = [Drawing.Size]::new(510, 207)
$form.StartPosition = 'CenterScreen'
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.TopMost = $true
$label = [Windows.Forms.Label]::new()
$label.SetBounds(15,14,480,72)
$label.Text = "Start when you can see the GPU screen. Allow the Windows prompt to pause OpenRGB. Then click each scene once while it is visible."
$form.Controls.Add($label)
$start = [Windows.Forms.Button]::new()
$start.Text = 'Start capture'
$start.SetBounds(15,142,145,36)
$form.Controls.Add($start)
$buttons = @()
foreach ($scene in 'Skateboard / music','Hi Aorus','Static logo') {
    $button = [Windows.Forms.Button]::new()
    $button.Text = $scene
    $button.SetBounds((15 + 164 * $buttons.Count),88,152,39)
    $button.Enabled = $false
    $form.Controls.Add($button)
    $buttons += $button
}

function Assert-BusAvailable {
    if ((Get-Service OpenRGB).Status -ne 'Stopped' -or
        (Get-Process | Where-Object ProcessName -match 'OpenRGB|AorusLcd|RGBFusion|rgbctrl')) {
        throw 'An RGB or LCD client is active.'
    }
}

function Suspend-Clients {
    $clients = @(Get-CimInstance Win32_Process -Filter "Name='OpenRGB.exe'" | Where-Object SessionId -ne 0)
    if ($clients.Count -gt 1) { throw 'More than one desktop client is active.' }
    if ($clients.Count) {
        $client = $clients[0]
        $state.Exe = Join-Path $env:ProgramFiles 'OpenRGB\OpenRGB.exe'
        $command = $client.CommandLine.Trim()
        if ($client.SessionId -ne $session -or $client.ExecutablePath -ne $state.Exe -or
            $command -notin @(('"' + $state.Exe + '"'), ('"' + $state.Exe + '" --startminimized'))) {
            throw 'Cannot reproduce the current OpenRGB launch configuration.'
        }
        $state.Minimized = $command.EndsWith('--startminimized')
        $state.ClientProcess = Get-Process -Id $client.ProcessId
    }
    $status = (Get-Service OpenRGB).Status
    if ($status -notin 'Running','Stopped') { throw "OpenRGB service is $status." }
    if ($status -eq 'Running') {
        $name = 'Local\AorusMode' + [guid]::NewGuid().ToString('N')
        $state.Signal = [Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::ManualReset,$name)
        # Only fixed service operations run elevated. The watchdog also restores the service if the UI exits.
        $body = @"
`$ErrorActionPreference = 'Stop'
`$signal = [Threading.EventWaitHandle]::OpenExisting('$name')
try {
    if ((Get-Service OpenRGB).Status -ne 'Running') { exit 2 }
    try {
        Stop-Service OpenRGB
        (Get-Service OpenRGB).WaitForStatus('Stopped',[TimeSpan]::FromSeconds(20))
        [void]`$signal.WaitOne(180000)
    } finally { Start-Service OpenRGB }
} finally { `$signal.Dispose() }
"@
        $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($body))
        $state.Helper = Start-Process "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Verb RunAs -WindowStyle Hidden -WorkingDirectory "$env:SystemRoot\System32" -ArgumentList @('-NoProfile','-NonInteractive','-EncodedCommand',$encoded) -PassThru
        (Get-Service OpenRGB).WaitForStatus('Stopped',[TimeSpan]::FromSeconds(30))
    }
    if ($state.ClientProcess -and !$state.ClientProcess.HasExited) {
        $state.RestoreClient = $true
        if (!$state.ClientProcess.CloseMainWindow() -or !$state.ClientProcess.WaitForExit(3000)) {
            Stop-Process -InputObject $state.ClientProcess
            $state.ClientProcess.WaitForExit()
        }
    }
    Assert-BusAvailable
}

$timer = [Windows.Forms.Timer]::new()
$timer.Interval = 500
$timer.Add_Tick({
    if ($state.Started -and $state.Clock.Elapsed.TotalSeconds -ge 120) {
        Write-Host 'Scene capture expired.'
        $form.Close()
    }
})
$start.Add_Click({
    $start.Enabled = $false
    try {
        Suspend-Clients
        $state.Started = $true
        $state.Clock = [Diagnostics.Stopwatch]::StartNew()
        foreach ($b in $buttons) { $b.Enabled = $true }
        $label.Text = 'Click each scene as you see it on the GPU. Each button reads the mode once. Capture closes after three observations or two minutes.'
        $timer.Start()
    } catch { Write-Host "Capture stopped: $_"; $form.Close() }
})
foreach ($button in $buttons) {
    $button.Add_Click({
        param($sender,$eventArgs)
        $sender.Enabled = $false
        try {
            if (!$state.Started -or $state.Clock.Elapsed.TotalSeconds -ge 120) { throw 'Capture expired.' }
            Assert-BusAvailable
            $begin = [DateTimeOffset]::UtcNow
            $result = [AorusLcd.Diagnostics.ModeQuery]::ReadOnce($frame)
            $end = [DateTimeOffset]::UtcNow
            $decoded = Read-LegacyModeExchange -WriteStatus $result.WriteStatus -ReadStatus $result.ReadStatus -Reply $result.Reply
            Write-Host ([pscustomobject]@{scene=$sender.Text; startedUtc=$begin.ToString('o'); endedUtc=$end.ToString('o'); write=$result.WriteStatus; read=$result.ReadStatus; raw=$decoded.RawReply; status=$decoded.Status} | ConvertTo-Json -Compress)
            if ($decoded.Status -ne 'Decoded' -and !($decoded.Status -eq 'UnknownMode' -and $result.Reply[1] -eq 11 -and $result.Reply[2] -eq 1)) { throw 'Unexpected mode response or failed transfer.' }
            $state.Count++
            $label.Text = "Recorded $($sender.Text). Click another scene when it appears."
            if ($state.Count -eq 3) { $form.Close() }
        } catch { Write-Host "Capture stopped: $_"; $form.Close() }
    })
}
try { [void]$form.ShowDialog() }
finally {
    $timer.Dispose()
    try {
        if ($state.Signal) { [void]$state.Signal.Set() }
        if ($state.Helper) { (Get-Service OpenRGB).WaitForStatus('Running',[TimeSpan]::FromSeconds(30)) }
    } finally {
        if ($state.Signal) { $state.Signal.Dispose() }
        if ($state.RestoreClient -and !(Get-Process OpenRGB -ErrorAction SilentlyContinue | Where-Object SessionId -eq $session)) {
            $launch = @{FilePath=$state.Exe; WindowStyle='Hidden'}
            if ($state.Minimized) { $launch.ArgumentList = '--startminimized' }
            Start-Process @launch
        }
        $form.Dispose()
    }
    Write-Host "Capture closed. Observations: $($state.Count). OpenRGB service: $((Get-Service OpenRGB).Status)."
}
