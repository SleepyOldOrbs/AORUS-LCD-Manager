# Offline comparison against recorded legacy firmware replies.
# Importing this module never opens a device.
function New-LegacyFirmwareRequest {
    $frame = [byte[]]::new(256)
    [byte[]]$prefix = 0xD6, 0xCB, 0x55, 0xAC, 0x38
    $prefix.CopyTo($frame, 0)
    return ,$frame
}

function Read-LegacyFirmwareExchange {
    param(
        [Parameter(Mandatory)][int]$WriteStatus,
        [Nullable[int]]$ReadStatus,
        [byte[]]$Reply
    )
    if ($WriteStatus -ne 0) { return 'WriteFailed' }
    if ($null -eq $ReadStatus) { return 'ReadMissing' }
    if ($ReadStatus -ne 0) { return 'ReadFailed' }
    if ($Reply.Length -ne 4) { return 'UnexpectedLength' }

    # A match names the reference signature only. Other versions need evidence.
    switch ([BitConverter]::ToString($Reply)) {
        'D6-12-01-02' { return 'LegacyF1.2' }
        'D6-14-01-02' { return 'LegacyF1.4' }
        default { return 'UnrecognizedReply' }
    }
}
Export-ModuleMember -Function New-LegacyFirmwareRequest, Read-LegacyFirmwareExchange
