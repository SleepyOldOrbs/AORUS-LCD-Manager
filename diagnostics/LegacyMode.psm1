# Operates on supplied bytes only. The request can be inspected without NVAPI.
function New-LegacyModeRequest {
    $frame = [byte[]]::new(256)
    ([byte[]](0xDE, 0xCB, 0x55, 0xAC, 0x38)).CopyTo($frame, 0)
    return ,$frame
}

function Read-LegacyModeExchange {
    param(
        [Parameter(Mandatory)][int]$WriteStatus,
        [Nullable[int]]$ReadStatus,
        [byte[]]$Reply
    )
    $result = [pscustomobject]@{
        Status = 'Decoded'
        Mode = $null
        Power = $null
        RawReply = if ($null -ne $Reply) { [BitConverter]::ToString($Reply) }
    }
    if ($WriteStatus -ne 0) { $result.Status = 'WriteFailed' }
    elseif ($null -eq $ReadStatus) { $result.Status = 'ReadMissing' }
    elseif ($ReadStatus -ne 0) { $result.Status = 'ReadFailed' }
    elseif ($Reply.Length -ne 4) { $result.Status = 'UnexpectedLength' }
    elseif ($Reply[0] -ne 0xDE) { $result.Status = 'UnexpectedOpcode' }
    else {
        $modes = @{1='BuiltIn1'; 2='BuiltIn2'; 3='BuiltIn3'; 4='Image'; 5='Text'; 6='Gif'; 7='Chibi'; 10='Carousel'}
        $mode = $modes[[int]$Reply[1]]
        if ($null -eq $mode) { $result.Status = 'UnknownMode' }
        elseif ($Reply[2] -notin 1, 2) { $result.Status = 'UnknownPower' }
        else {
            $result.Mode = $mode
            $result.Power = if ($Reply[2] -eq 1) { 'On' } else { 'Off' }
        }
    }
    return $result
}
Export-ModuleMember -Function New-LegacyModeRequest, Read-LegacyModeExchange
