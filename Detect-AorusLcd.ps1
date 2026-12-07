#Requires -Version 5.1
[CmdletBinding()]
param()

try {
    $devices = Get-CimInstance -ClassName Win32_VideoController -Property Name, PNPDeviceID, DriverVersion -ErrorAction Stop
    $adapters = @(foreach ($device in $devices) {
        # Omit the per-machine PnP instance suffix from shareable reports.
        $hardwareId = ($device.PNPDeviceID -split '\\', 3 | Select-Object -First 2) -join '\'
        [pscustomobject]@{
            name = $device.Name
            hardwareId = $hardwareId
            driverVersion = $device.DriverVersion
            targetBoard = $hardwareId -match '^PCI\\VEN_10DE&DEV_2C02&SUBSYS_418C1458(?:&|$)'
        }
    })
    [pscustomobject]@{
        source = 'Windows Win32_VideoController'
        adapters = $adapters
        lcdController = $null
        lcdFirmware = $null
        explanation = 'Windows GPU inventory identifies the board. LCD controller and firmware require separate evidence.'
    } | ConvertTo-Json -Depth 4
}
catch {
    Write-Error "Display inventory failed: $_" -ErrorAction Continue
    exit 1
}
